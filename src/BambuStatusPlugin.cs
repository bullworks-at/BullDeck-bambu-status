using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace BambuStatus;

/// <summary>
/// Plugin im Stream-Deck/OpenDeck-Format für BullDeck: zeigt den Status eines Bambu-Lab-Druckers (A1, A1 mini, P1 …)
/// aus dem Heimnetz – Fortschritt mit Restzeit, Temperaturen, Zustand mit Farbe – und das Kamerabild als Vollbild
/// am Tablet (BullDeck-Erweiterung „bulldeck.fullscreen“). Nur lesen, keine Steuerung, keine Cloud.
///
/// Start: BambuStatus.exe -port P -pluginUUID U -registerEvent registerPlugin -info {...}
/// </summary>
public static class BambuStatusPlugin
{
    public const string StatusUuid = "com.github.bullworks-at.bambustatus.status";
    public const string CameraUuid = "com.github.bullworks-at.bambustatus.camera";

    sealed class Ctx { public string Action = StatusUuid; public JsonObject Settings = new(); public string Title = ""; public string? Image; }

    static readonly Dictionary<string, Ctx> Contexts = new();
    static readonly object Lock = new();
    static ClientWebSocket? _ws;
    static string _pluginUuid = "";
    static readonly SemaphoreSlim SendLock = new(1, 1);
    static readonly Printer _printer = new();
    static readonly Camera _camera = new();
    static JsonObject _global = new();
    static string? _fsCtx;          // Kamera-Taste mit offener Vollbild-Anzeige
    static long _lastFrame;
    static Timer? _tick;

    public static int Main(string[] args)
    {
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "bullworks-at", "BambuStatus");
        Log.ToFile(Path.Combine(dataDir, "bambu-status.log"));

        string Arg(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : throw new ArgumentException($"{n} fehlt"); }
        var port = int.Parse(Arg("-port"));
        _pluginUuid = Arg("-pluginUUID");
        var reg = Arg("-registerEvent");

        _printer.GetPin = () => (string?)_global["pin"];
        _printer.SavePin = pin => { lock (Lock) _global["pin"] = pin; SaveGlobal(); };
        _printer.Changed += () => { UpdateAll(); SendStatusToInspectors(); };
        _camera.Frame += OnFrame;
        _camera.Failed += text => { if (_fsCtx is { } c) Send(Fs(c, "text", text)); };

        _ws = new ClientWebSocket();
        _ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), default).GetAwaiter().GetResult();
        Send(new JsonObject { ["event"] = reg, ["uuid"] = _pluginUuid });
        Send(new JsonObject { ["event"] = "getGlobalSettings", ["context"] = _pluginUuid });
        Log.Info("Bambu-Status-Plugin verbunden");

        // Alle 5 s: Tasten auffrischen (Restzeit) und Titel der Vollbild-Anzeige
        _tick = new Timer(_ => { UpdateAll(); if (_fsCtx is { } c) Send(Fs(c, "text", "", View.FullscreenTitle(_printer.State))); }, null, 5000, 5000);

        var buf = new byte[1 << 16];
        while (_ws.State == WebSocketState.Open)
        {
            var ms = new MemoryStream();
            WebSocketReceiveResult r;
            try
            {
                do { r = _ws.ReceiveAsync(buf, default).GetAwaiter().GetResult(); ms.Write(buf, 0, r.Count); }
                while (!r.EndOfMessage && r.MessageType != WebSocketMessageType.Close);
            }
            catch (WebSocketException) { break; }
            if (r.MessageType == WebSocketMessageType.Close) break;
            try { Handle(JsonNode.Parse(Encoding.UTF8.GetString(ms.ToArray()))!.AsObject()); }
            catch (Exception e) { Log.Error("Nachricht: " + e.Message); }
        }
        _camera.Stop();
        return 0;
    }

    static void Send(JsonObject m)
    {
        var ws = _ws;
        if (ws?.State != WebSocketState.Open) return;
        SendLock.Wait();
        try { ws.SendAsync(Encoding.UTF8.GetBytes(m.ToJsonString()), WebSocketMessageType.Text, true, default).GetAwaiter().GetResult(); }
        catch (Exception) { }
        finally { SendLock.Release(); }
    }

    static JsonObject Fs(string ctx, string action, string text = "", string title = "", string? image = null)
    {
        var p = new JsonObject { ["action"] = action, ["text"] = text, ["title"] = title };
        if (image != null) p["image"] = image;
        return new JsonObject { ["event"] = "bulldeck.fullscreen", ["context"] = ctx, ["payload"] = p };
    }

    static void Handle(JsonObject m)
    {
        var ev = (string?)m["event"]; var ctx = (string?)m["context"];
        var settings = m["payload"]?["settings"] as JsonObject;
        switch (ev)
        {
            case "didReceiveGlobalSettings":
                lock (Lock) _global = (JsonObject?)settings?.DeepClone() ?? new JsonObject();
                StartPrinter();
                break;
            case "willAppear":
                var act = (string?)m["action"];
                if (act is not (StatusUuid or CameraUuid)) return;
                lock (Lock) Contexts[ctx!] = new Ctx { Action = act, Settings = (JsonObject?)settings?.DeepClone() ?? new JsonObject() };
                UpdateKey(ctx!);
                if (act == CameraUuid)   // BullDeck fragen, ob das Tablet die Vollbild-Anzeige kann
                    Send(new JsonObject { ["event"] = "bulldeck.fullscreen", ["context"] = ctx, ["payload"] = new JsonObject { ["action"] = "status" } });
                break;
            case "willDisappear":
                lock (Lock) Contexts.Remove(ctx!);
                if (ctx == _fsCtx) CloseFullscreen(true);
                break;
            case "didReceiveSettings":
                lock (Lock) if (Contexts.TryGetValue(ctx!, out var c)) c.Settings = (JsonObject?)settings?.DeepClone() ?? new JsonObject();
                UpdateKey(ctx!);
                break;
            case "titleParametersDidChange":
                lock (Lock) if (Contexts.TryGetValue(ctx!, out var tc)) tc.Title = (string?)m["payload"]?["title"] ?? "";
                UpdateKey(ctx!);
                break;
            case "keyDown":
                KeyDown(ctx!);
                break;
            case "bulldeck.fullscreen":
                var state = (string?)m["payload"]?["state"];
                if (state == "closed" && ctx == _fsCtx) CloseFullscreen(false);
                if (state == "unavailable" && ctx == _fsCtx) CloseFullscreen(false);
                UpdateKey(ctx!);
                break;
            case "sendToPlugin":
                if (m["payload"] is JsonObject p) FromInspector(ctx!, p);
                break;
        }
    }

    // ------------------------------------------------------------ Einstellungen (Drucker), Zugangscode verschlüsselt

    static void StartPrinter()
    {
        string host, serial; string? code;
        lock (Lock) { host = Str(_global, "host"); serial = Str(_global, "serial"); code = Secret.Unprotect(Str(_global, "codeEnc")); }
        _printer.Start(host.Length > 0 && serial.Length > 0 && code != null ? new Printer.Config(host, serial, code) : null);
        if (host.Length > 0) Log.Info($"Drucker {host} ({(serial.Length > 4 ? serial[..4] + "…" : serial)})");
    }

    static void SaveGlobal()
    {
        JsonObject copy; lock (Lock) copy = (JsonObject)_global.DeepClone();
        Send(new JsonObject { ["event"] = "setGlobalSettings", ["context"] = _pluginUuid, ["payload"] = copy });
    }

    static void FromInspector(string ctx, JsonObject p)
    {
        switch ((string?)p["cmd"])
        {
            case "status":
                SendStatus(ctx);
                break;
            case "config":
            {
                var host = Str(p, "host"); var serial = Str(p, "serial").ToUpperInvariant(); var code = Str(p, "code");
                if (host.Length > 253 || serial.Length > 40 || code.Length > 64) return;
                lock (Lock)
                {
                    // anderer Drucker → Zertifikat neu merken
                    if (host != Str(_global, "host") || serial != Str(_global, "serial")) _global.Remove("pin");
                    _global["host"] = host; _global["serial"] = serial;
                    if (code.Length > 0) _global["codeEnc"] = Secret.Protect(code);   // leer = unverändert
                }
                SaveGlobal();
                StartPrinter();
                break;
            }
            case "resetPin":
                lock (Lock) _global.Remove("pin");
                SaveGlobal();
                StartPrinter();
                break;
        }
    }

    static void SendStatus(string ctx)
    {
        string host, serial; bool hasCode;
        lock (Lock) { host = Str(_global, "host"); serial = Str(_global, "serial"); hasCode = Str(_global, "codeEnc").Length > 0; }
        Send(new JsonObject
        {
            ["event"] = "sendToPropertyInspector", ["context"] = ctx,
            ["payload"] = new JsonObject { ["type"] = "status", ["text"] = _printer.Status, ["ok"] = _printer.Connected, ["host"] = host, ["serial"] = serial, ["hasCode"] = hasCode },
        });
    }

    static void SendStatusToInspectors()
    {
        List<string> all; lock (Lock) all = Contexts.Keys.ToList();
        foreach (var c in all) SendStatus(c);
    }

    // ------------------------------------------------------------ Tasten

    static void KeyDown(string ctx)
    {
        string act; lock (Lock) { if (!Contexts.TryGetValue(ctx, out var c)) return; act = c.Action; }
        if (act == CameraUuid)
        {
            if (_fsCtx == ctx) { CloseFullscreen(true); return; }
            OpenFullscreen(ctx);
            return;
        }
        // Status-Taste: zwischen Fortschritt, Temperaturen und Zustand umschalten
        JsonObject copy;
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var c)) return;
            var cur = Str(c.Settings, "show");
            c.Settings["show"] = cur switch { "temps" => "state", "state" => "progress", _ => "temps" };
            copy = (JsonObject)c.Settings.DeepClone();
        }
        Send(new JsonObject { ["event"] = "setSettings", ["context"] = ctx, ["payload"] = copy });
        UpdateKey(ctx);
    }

    static void OpenFullscreen(string ctx)
    {
        if (_fsCtx != null) CloseFullscreen(true);
        _fsCtx = ctx;
        Send(Fs(ctx, "open", "Kamera wird verbunden …", View.FullscreenTitle(_printer.State)));
        string host; string? code;
        lock (Lock) { host = Str(_global, "host"); code = Secret.Unprotect(Str(_global, "codeEnc")); }
        if (host.Length == 0 || code == null) { Send(Fs(ctx, "text", "Drucker noch nicht eingerichtet – in den Einstellungen eintragen.")); }
        else _camera.Start(host, code, _printer.AcceptCert);
        UpdateKey(ctx);
    }

    static void CloseFullscreen(bool tellBullDeck)
    {
        var ctx = _fsCtx;
        _fsCtx = null;
        _camera.Stop();
        if (ctx == null) return;
        if (tellBullDeck) Send(Fs(ctx, "close"));
        UpdateKey(ctx);
    }

    static void OnFrame(byte[] jpeg)
    {
        // höchstens 2 Bilder je Sekunde (BullDeck drosselt zusätzlich)
        var now = Environment.TickCount64;
        if (_fsCtx is not { } ctx || now - Interlocked.Read(ref _lastFrame) < 500) return;
        Interlocked.Exchange(ref _lastFrame, now);
        Send(Fs(ctx, "frame", "", View.FullscreenTitle(_printer.State), Convert.ToBase64String(jpeg)));
    }

    static void UpdateAll()
    {
        List<string> all; lock (Lock) all = Contexts.Keys.ToList();
        foreach (var c in all) UpdateKey(c);
    }

    static void UpdateKey(string ctx)
    {
        string img;
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var k)) return;
            img = k.Action == CameraUuid
                ? KeyImages.DataUrl(KeyImages.CameraSvg(_fsCtx == ctx, k.Title))
                : KeyImages.DataUrl(KeyImages.Svg(View.For(Str(k.Settings, "show"), _printer, k.Title)));
            if (img == k.Image) return;
            k.Image = img;
        }
        Send(new JsonObject { ["event"] = "setImage", ["context"] = ctx, ["payload"] = new JsonObject { ["image"] = img, ["target"] = 0 } });
    }

    static string Str(JsonObject? o, string k) => o?[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : "";
}

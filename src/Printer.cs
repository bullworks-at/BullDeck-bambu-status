using System.Text;

namespace BambuStatus;

/// <summary>
/// Verbindung zum Bambu-Drucker im Heimnetz: MQTT über TLS (Port 8883, Benutzer „bblp“, Passwort = LAN-Zugangscode),
/// Thema „device/&lt;Seriennummer&gt;/report“. Beim Verbinden wird mit „pushall“ der ganze Stand angefordert.
/// Nur lesen – es werden keine Steuerbefehle geschickt. Bei Abbruch neu verbinden (5 s, dann länger bis 60 s).
/// </summary>
public sealed class Printer
{
    public record Config(string Host, string Serial, string AccessCode);

    public PrinterState State { get; private set; } = new();
    /// <summary>Kurzer Zustand für Tasten und Einstellungsseite.</summary>
    public string Status { get; private set; } = "Nicht eingerichtet";
    public bool Connected { get; private set; }
    public event Action? Changed;

    /// <summary>Fingerabdruck des Zertifikats: gemerkt beim ersten Verbinden, danach Pflicht.</summary>
    public Func<string?> GetPin = () => null;
    public Action<string> SavePin = _ => { };

    Config? _cfg;
    CancellationTokenSource? _cts;
    readonly object _lock = new();

    public void Start(Config? cfg)
    {
        lock (_lock)
        {
            _cts?.Cancel();
            _cfg = cfg;
            State = new PrinterState();
            Connected = false;
            if (cfg == null || cfg.Host.Length == 0 || cfg.Serial.Length == 0 || cfg.AccessCode.Length == 0)
            {
                Status = "Nicht eingerichtet – Drucker in den Einstellungen eintragen";
                Changed?.Invoke();
                return;
            }
            var cts = _cts = new CancellationTokenSource();
            new Thread(() => Run(cfg, cts.Token)) { IsBackground = true, Name = "Bambu-MQTT" }.Start();
        }
    }

    /// <summary>Zertifikat prüfen: ohne Pin wird das erste gemerkt, sonst muss es genau dieses sein.</summary>
    public bool AcceptCert(string thumb)
    {
        var pin = GetPin();
        if (string.IsNullOrEmpty(pin)) { SavePin(thumb); Log.Info("Zertifikat des Druckers gemerkt"); return true; }
        if (string.Equals(pin, thumb, StringComparison.OrdinalIgnoreCase)) return true;
        Log.Error("Zertifikat des Druckers hat sich geändert – Verbindung abgelehnt. In den Einstellungen „Zertifikat neu merken“ wählen, falls der Drucker getauscht wurde.");
        return false;
    }

    void Run(Config cfg, CancellationToken ct)
    {
        int wait = 5;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                Set("Verbinde …", false);
                using var ssl = PrinterTls.Open(cfg.Host, 8883, AcceptCert);
                using var mqtt = new MqttClient(ssl);
                mqtt.Connect("bulldeck-" + Guid.NewGuid().ToString("N")[..8], "bblp", cfg.AccessCode);
                mqtt.Subscribe($"device/{cfg.Serial}/report");
                mqtt.Publish($"device/{cfg.Serial}/request", "{\"pushing\":{\"sequence_id\":\"0\",\"command\":\"pushall\"}}");
                Set("Verbunden, warte auf Daten …", false);
                using var reg = ct.Register(() => mqtt.Dispose());
                using var ping = new Timer(_ => { try { mqtt.Ping(); } catch { } }, null, 30_000, 30_000);
                wait = 5;
                var got = false;
                var since = DateTime.UtcNow;
                while (!ct.IsCancellationRequested)
                {
                    var msg = mqtt.ReadPublish();
                    if (msg is not { } m) continue;
                    if (State.Merge(Encoding.UTF8.GetString(m.payload), DateTimeOffset.Now))
                    {
                        if (!got) { got = true; Log.Info("Erste Statusmeldung vom Drucker erhalten"); }
                        Set("Verbunden", true);
                    }
                }
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                var text = e.Message.Contains("Zugangscode") ? e.Message : "Keine Verbindung: " + e.Message;
                Set(text, false);
                Log.Error("Drucker: " + e.Message);
                if (ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(wait))) return;
                wait = Math.Min(wait * 2, 60);
            }
            catch (Exception) { return; }
        }
    }

    void Set(string status, bool connected)
    {
        Status = status; Connected = connected;
        Changed?.Invoke();
    }
}

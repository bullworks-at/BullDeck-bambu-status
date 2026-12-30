using System.Buffers.Binary;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;

namespace BambuStatus;

/// <summary>
/// Kleiner MQTT-3.1.1-Client (nur was der Drucker braucht): CONNECT mit Benutzer/Passwort, SUBSCRIBE, PUBLISH (QoS 0),
/// PINGREQ. Ohne Fremdbibliothek. Läuft über TLS (Port 8883, selbstsigniertes Zertifikat des Druckers).
/// </summary>
public sealed class MqttClient : IDisposable
{
    readonly Stream _s;
    readonly object _write = new();
    ushort _packetId = 1;

    public MqttClient(Stream s) { _s = s; }

    public void Dispose() { try { _s.Dispose(); } catch { } }

    public void Connect(string clientId, string user, string password, ushort keepAliveSec = 60)
    {
        var body = new MemoryStream();
        WriteString(body, "MQTT");
        body.WriteByte(4);                       // Protokoll 3.1.1
        body.WriteByte(0b1100_0010);             // Benutzer, Passwort, Clean Session
        body.WriteByte((byte)(keepAliveSec >> 8)); body.WriteByte((byte)keepAliveSec);
        WriteString(body, clientId);
        WriteString(body, user);
        WriteString(body, password);
        Send(0x10, body.ToArray());
        var (type, payload) = Read();
        if (type != 0x20 || payload.Length < 2) throw new IOException("Keine Antwort auf die Anmeldung");
        if (payload[1] != 0) throw new IOException(payload[1] switch
        {
            4 or 5 => "Zugangscode falsch (Anmeldung abgelehnt)",
            _ => $"Anmeldung abgelehnt (Code {payload[1]})",
        });
    }

    public void Subscribe(string topic)
    {
        var body = new MemoryStream();
        var id = _packetId++;
        body.WriteByte((byte)(id >> 8)); body.WriteByte((byte)id);
        WriteString(body, topic);
        body.WriteByte(0);                       // QoS 0
        Send(0x82, body.ToArray());
    }

    public void Publish(string topic, string payload)
    {
        var body = new MemoryStream();
        WriteString(body, topic);
        var p = Encoding.UTF8.GetBytes(payload);
        body.Write(p);
        Send(0x30, body.ToArray());
    }

    public void Ping() => Send(0xC0, []);

    /// <summary>Nächstes Paket: PUBLISH → (Thema, Inhalt); andere Pakete (SUBACK, PINGRESP) → null.</summary>
    public (string topic, byte[] payload)? ReadPublish()
    {
        var (type, data) = Read();
        if ((type & 0xF0) != 0x30) return null;
        int len = (data[0] << 8) | data[1];
        if (2 + len > data.Length) throw new IOException("Ungültiges Paket");
        var topic = Encoding.UTF8.GetString(data, 2, len);
        int off = 2 + len;
        if ((type & 0x06) != 0) off += 2;        // QoS > 0: Paket-ID überspringen
        return (topic, data[off..]);
    }

    void Send(byte header, byte[] body)
    {
        var buf = new MemoryStream();
        buf.WriteByte(header);
        WriteLength(buf, body.Length);
        buf.Write(body);
        lock (_write) { _s.Write(buf.ToArray()); _s.Flush(); }
    }

    (byte type, byte[] data) Read()
    {
        int type = _s.ReadByte();
        if (type < 0) throw new IOException("Verbindung beendet");
        int len = ReadLength(_s);
        if (len > 4 * 1024 * 1024) throw new IOException("Nachricht zu groß");
        var data = new byte[len];
        _s.ReadExactly(data);
        return ((byte)type, data);
    }

    // ------------------------------------------------------------ Kodierung (für Tests öffentlich)

    public static void WriteLength(Stream s, int len)
    {
        do
        {
            byte b = (byte)(len % 128);
            len /= 128;
            if (len > 0) b |= 0x80;
            s.WriteByte(b);
        } while (len > 0);
    }

    public static int ReadLength(Stream s)
    {
        int mult = 1, value = 0;
        for (int i = 0; i < 4; i++)
        {
            int b = s.ReadByte();
            if (b < 0) throw new IOException("Verbindung beendet");
            value += (b & 0x7F) * mult;
            if ((b & 0x80) == 0) return value;
            mult *= 128;
        }
        throw new IOException("Ungültige Länge");
    }

    static void WriteString(Stream s, string v)
    {
        var b = Encoding.UTF8.GetBytes(v);
        s.WriteByte((byte)(b.Length >> 8)); s.WriteByte((byte)b.Length);
        s.Write(b);
    }
}

/// <summary>
/// TLS zum Drucker: Bambu-Drucker haben ein selbst ausgestelltes Zertifikat. Beim ersten Verbinden wird sein
/// Fingerabdruck gemerkt (Pin); danach wird nur noch genau dieses Zertifikat angenommen.
/// </summary>
public static class PrinterTls
{
    public static SslStream Open(string host, int port, Func<string, bool> acceptThumbprint, int timeoutMs = 8000)
    {
        var tcp = new TcpClient { NoDelay = true, ReceiveTimeout = 0, SendTimeout = timeoutMs };
        var connect = tcp.ConnectAsync(host, port);
        if (!connect.Wait(timeoutMs)) { tcp.Dispose(); throw new IOException($"Drucker {host} antwortet nicht (Port {port})"); }
        if (connect.IsFaulted) { tcp.Dispose(); throw new IOException($"Drucker {host} nicht erreichbar: {connect.Exception?.InnerException?.Message}"); }
        var ssl = new SslStream(tcp.GetStream(), false, (_, cert, _, _) =>
            cert != null && acceptThumbprint(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(cert.GetRawCertData()))));
        try { ssl.AuthenticateAsClient(new SslClientAuthenticationOptions { TargetHost = host }); }
        catch (Exception e) { ssl.Dispose(); tcp.Dispose(); throw new IOException("TLS: " + e.Message, e); }
        return ssl;
    }
}

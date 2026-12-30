using System.Buffers.Binary;
using System.Text;

namespace BambuStatus;

/// <summary>
/// Kamera der Bambu A1 / A1 mini / P1 im Heimnetz: TLS auf Port 6000, Anmeldung mit 80-Byte-Paket
/// (Benutzer „bblp“, LAN-Zugangscode), danach Einzelbilder als JPEG mit 16-Byte-Kopf (Länge in den ersten 4 Bytes).
/// Mit aktueller Firmware nur im LAN-Modus mit Developer Mode offen – sonst schlägt die Verbindung fehl.
/// Läuft nur, solange die Vollbild-Anzeige offen ist.
/// </summary>
public sealed class Camera
{
    public event Action<byte[]>? Frame;
    public event Action<string>? Failed;
    CancellationTokenSource? _cts;

    public bool Running => _cts != null;

    public void Start(string host, string accessCode, Func<string, bool> acceptCert)
    {
        Stop();
        var cts = _cts = new CancellationTokenSource();
        new Thread(() => Run(host, accessCode, acceptCert, cts.Token)) { IsBackground = true, Name = "Bambu-Kamera" }.Start();
    }

    public void Stop() { _cts?.Cancel(); _cts = null; }

    /// <summary>Anmeldepaket (für Tests öffentlich).</summary>
    public static byte[] AuthPacket(string user, string code)
    {
        var p = new byte[80];
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(0), 0x40);
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(4), 0x3000);
        Encoding.ASCII.GetBytes(user).AsSpan(0, Math.Min(32, user.Length)).CopyTo(p.AsSpan(16));
        Encoding.ASCII.GetBytes(code).AsSpan(0, Math.Min(32, code.Length)).CopyTo(p.AsSpan(48));
        return p;
    }

    void Run(string host, string code, Func<string, bool> acceptCert, CancellationToken ct)
    {
        int fails = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var ssl = PrinterTls.Open(host, 6000, acceptCert, 5000);
                using var reg = ct.Register(() => ssl.Dispose());
                ssl.Write(AuthPacket("bblp", code));
                ssl.Flush();
                var head = new byte[16];
                while (!ct.IsCancellationRequested)
                {
                    ssl.ReadExactly(head);
                    int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(head);
                    if (len <= 0 || len > 4 * 1024 * 1024) throw new IOException("Ungültiges Kamerabild");
                    var img = new byte[len];
                    ssl.ReadExactly(img);
                    if (img.Length > 2 && img[0] == 0xFF && img[1] == 0xD8) { fails = 0; Frame?.Invoke(img); }
                }
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                fails++;
                Log.Error("Kamera: " + e.Message);
                if (fails >= 2) Failed?.Invoke("Kamera nicht verfügbar. Im Cloud-Modus liefert der Drucker mit aktueller Firmware kein Bild – dafür LAN-Modus mit Developer Mode einschalten.");
                if (ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(Math.Min(5 * fails, 30)))) return;
            }
            catch (Exception) { return; }
        }
    }
}

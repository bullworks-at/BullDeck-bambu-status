using System.Runtime.InteropServices;
using System.Text;

namespace BambuStatus;

/// <summary>Zugangscode des Druckers mit Windows-DPAPI verschlüsseln (nur dieser Windows-Benutzer kann ihn lesen).</summary>
public static class Secret
{
    [StructLayout(LayoutKind.Sequential)]
    struct Blob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptProtectData(ref Blob input, string? desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptUnprotectData(ref Blob input, IntPtr desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    const int UiForbidden = 1;

    public static string Protect(string plain) => Convert.ToBase64String(Run(Encoding.UTF8.GetBytes(plain), true));

    public static string? Unprotect(string? b64)
    {
        if (string.IsNullOrEmpty(b64)) return null;
        try { return Encoding.UTF8.GetString(Run(Convert.FromBase64String(b64), false)); }
        catch (Exception e) when (e is FormatException or InvalidOperationException) { return null; }
    }

    static byte[] Run(byte[] data, bool protect)
    {
        var h = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var inp = new Blob { Size = data.Length, Data = h.AddrOfPinnedObject() };
            var outp = new Blob();
            bool ok = protect ? CryptProtectData(ref inp, "BullDeck Bambu Status", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref outp)
                              : CryptUnprotectData(ref inp, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref outp);
            if (!ok) throw new InvalidOperationException("DPAPI-Fehler " + Marshal.GetLastWin32Error());
            var r = new byte[outp.Size];
            Marshal.Copy(outp.Data, r, 0, outp.Size);
            LocalFree(outp.Data);
            return r;
        }
        finally { h.Free(); }
    }
}

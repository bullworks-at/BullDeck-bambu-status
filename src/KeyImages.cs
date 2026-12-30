using System.Globalization;
using System.Security;
using System.Text;

namespace BambuStatus;

/// <summary>Tastenbilder als SVG (144 × 144), ohne Markenlogos.</summary>
public static class KeyImages
{
    const string Fg = "#FFFFFF", Muted = "#9AA0A8", Track = "#34373D";

    public static string Svg(KeyView v)
    {
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>");
        if (v.Bg != null) sb.Append("<rect width='144' height='144' fill='").Append(v.Bg).Append("'/>");
        sb.Append(Text(Fit(v.Caption, 12), 72, 34, 20, v.Dim ? Muted : Fg, "600"));
        if (v.Value.Length > 0)
        {
            var val = Fit(v.Value, 11);
            float size = val.Length <= 5 ? 36 : val.Length <= 8 ? 28 : 22;
            sb.Append(Text(val, 72, 84, size, v.Dim ? Muted : Fg, "700"));
        }
        if (v.Sub.Length > 0)
        {
            // Langer Zusatz (z. B. Fehlermeldung) auf zwei Zeilen
            var words = v.Sub.Split(' ');
            if (v.Sub.Length > 16 && words.Length > 1)
            {
                var half = words.Length / 2;
                sb.Append(Text(Fit(string.Join(' ', words[..half]), 16), 72, 100, 15, Muted, "600"));
                sb.Append(Text(Fit(string.Join(' ', words[half..]), 16), 72, 118, 15, Muted, "600"));
            }
            else sb.Append(Text(Fit(v.Sub, 16), 72, v.Level != null ? 112 : 114, 16, v.Bg != null ? Fg : Muted, "600"));
        }
        if (v.Level is { } lv)
        {
            float w = 112 * (float)Math.Clamp(lv, 0, 1);
            sb.Append("<rect x='16' y='124' width='112' height='7' rx='3.5' fill='").Append(Track).Append("'/>");
            if (w > 0.5f) sb.Append("<rect x='16' y='124' width='").Append(F(Math.Max(w, 7))).Append("' height='7' rx='3.5' fill='").Append(View.Green).Append("'/>");
        }
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Kamera-Taste: Kamera-Symbol; offen = blauer Hintergrund.</summary>
    public static string CameraSvg(bool open, string caption)
    {
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>");
        if (open) sb.Append("<rect width='144' height='144' fill='").Append(View.Blue).Append("'/>");
        sb.Append("<g transform='translate(40 24) scale(2.6)' fill='none' stroke='").Append(Fg).Append("' stroke-width='1.7' stroke-linejoin='round'>")
          .Append("<rect x='2' y='6' width='15' height='12' rx='2'/><path d='M17 10l5-3v10l-5-3z'/></g>");
        sb.Append(Text(Fit(caption.Length > 0 ? caption : open ? "schließen" : "Kamera", 12), 72, 126, 20, open ? Fg : Muted, "600"));
        return sb.Append("</svg>").ToString();
    }

    public static string DataUrl(string svg) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));

    static string Text(string s, float x, float y, float size, string color, string weight) =>
        $"<text x='{F(x)}' y='{F(y)}' font-family='Segoe UI, Arial, sans-serif' font-size='{F(size)}' font-weight='{weight}' fill='{color}' text-anchor='middle'>{SecurityElement.Escape(s)}</text>";

    static string Fit(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
    static string F(float f) => f.ToString("0.##", CultureInfo.InvariantCulture);
}

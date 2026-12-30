using System.Globalization;

namespace BambuStatus;

/// <summary>Was eine Taste zeigt: oben Überschrift, Mitte Wert, unten Zusatz, optional Balken und Hintergrundfarbe.</summary>
public sealed record KeyView(string Caption, string Value, string Sub, double? Level = null, string? Bg = null, bool Dim = false);

/// <summary>Anzeige aus dem Druckerzustand (testbar ohne Drucker).</summary>
public static class View
{
    public const string Green = "#2E7D32", Orange = "#E65100", Blue = "#1565C0", Red = "#C62828";

    public static string StateName(string s) => s switch
    {
        "IDLE" => "bereit",
        "PREPARE" or "SLICING" => "bereitet vor",
        "RUNNING" => "druckt",
        "PAUSE" => "pausiert",
        "FINISH" => "fertig",
        "FAILED" => "Fehler",
        "" => "unbekannt",
        _ => s.ToLowerInvariant(),
    };

    /// <summary>Farbe je Zustand: grün druckt, orange pausiert, blau fertig, rot Fehler, sonst keine.</summary>
    public static string? StateColor(PrinterState st) =>
        st.ErrorCode != 0 || st.GcodeState == "FAILED" ? Red
        : st.GcodeState switch { "RUNNING" or "PREPARE" => Green, "PAUSE" => Orange, "FINISH" => Blue, _ => null };

    /// <summary>„1:12 h“ bzw. „45 min“.</summary>
    public static string Remaining(int min) => min >= 60 ? $"{min / 60}:{min % 60:00} h" : $"{min} min";

    static string T(double? v) => v is { } d ? d.ToString("0", CultureInfo.InvariantCulture) + "°" : "–";

    public static KeyView For(string show, Printer p, string title)
    {
        var st = p.State;
        if (st.LastReport == null) return new KeyView(Cap(title, "Drucker"), "", Short(p.Status), Dim: true);
        bool active = st.GcodeState is "RUNNING" or "PAUSE" or "PREPARE";
        switch (show)
        {
            case "temps":
                return new KeyView(Cap(title, "Temperatur"), $"{T(st.Nozzle)} / {T(st.Bed)}",
                    $"Ziel {T(st.NozzleTarget)} / {T(st.BedTarget)}");
            case "state":
                var extra = st.ErrorCode != 0 ? "Fehler am Drucker" : st.HmsCount > 0 ? $"{st.HmsCount} Hinweis(e)" : active && st.Layer is { } l && st.TotalLayers is { } t ? $"Schicht {l}/{t}" : "";
                return new KeyView(Cap(title, "Drucker"), StateName(st.GcodeState), extra, Bg: StateColor(st));
            default: // progress
                if (!active && st.GcodeState != "FINISH")
                    return new KeyView(Cap(title, "Druck"), StateName(st.GcodeState), "", Bg: StateColor(st));
                var pct = st.Percent ?? 0;
                var sub = st.GcodeState == "FINISH" ? "fertig" : st.RemainingMin is { } r ? "noch " + Remaining(r) : "";
                return new KeyView(Cap(title, "Druck"), $"{pct} %", sub, pct / 100.0,
                    Bg: st.GcodeState == "PAUSE" || st.ErrorCode != 0 ? StateColor(st) : null);
        }
    }

    /// <summary>Titel für die Vollbild-Anzeige: Auftrag und Fortschritt.</summary>
    public static string FullscreenTitle(PrinterState st)
    {
        if (st.LastReport == null) return "Bambu-Drucker";
        var job = st.JobName.Length > 40 ? st.JobName[..40] + "…" : st.JobName;
        var parts = new List<string>();
        if (job.Length > 0) parts.Add(job);
        parts.Add(StateName(st.GcodeState));
        if (st.GcodeState is "RUNNING" or "PAUSE" && st.Percent is { } p) parts.Add($"{p} %");
        if (st.GcodeState == "RUNNING" && st.RemainingMin is { } r) parts.Add("noch " + Remaining(r));
        return string.Join(" · ", parts);
    }

    static string Cap(string title, string def) => title.Length > 0 ? title : def;
    static string Short(string s) => s.Length > 28 ? s[..28] + "…" : s;
}

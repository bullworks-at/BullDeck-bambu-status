using System.Text.Json.Nodes;

namespace BambuStatus;

/// <summary>
/// Zustand des Druckers aus den MQTT-Meldungen („device/&lt;Seriennummer&gt;/report“, Objekt „print“).
/// Der Drucker schickt oft nur geänderte Felder – sie werden in den bisherigen Stand übernommen.
/// </summary>
public sealed class PrinterState
{
    readonly JsonObject _print = new();
    public DateTimeOffset? LastReport { get; private set; }

    /// <summary>Eine Meldung übernehmen. false, wenn sie kein „print“-Objekt hatte.</summary>
    public bool Merge(string json, DateTimeOffset now)
    {
        JsonNode? n;
        try { n = JsonNode.Parse(json); } catch (System.Text.Json.JsonException) { return false; }
        if (n?["print"] is not JsonObject p) return false;
        lock (_print)
            foreach (var (k, v) in p)
                if (k != "command" && k != "sequence_id") _print[k] = v?.DeepClone();
        LastReport = now;
        return true;
    }

    string? S(string k) { lock (_print) return _print[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : _print[k]?.ToString(); }
    double? D(string k)
    {
        lock (_print)
        {
            if (_print[k] is not JsonValue v) return null;
            if (v.TryGetValue<double>(out var d)) return d;
            if (v.TryGetValue<string>(out var s) && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) return d;
            return null;
        }
    }

    /// <summary>IDLE, PREPARE, RUNNING, PAUSE, FINISH, FAILED, SLICING … (leer = noch unbekannt)</summary>
    public string GcodeState => (S("gcode_state") ?? "").ToUpperInvariant();
    public int? Percent => D("mc_percent") is { } p ? (int)Math.Clamp(p, 0, 100) : null;
    /// <summary>Restzeit in Minuten.</summary>
    public int? RemainingMin => D("mc_remaining_time") is { } r && r >= 0 ? (int)r : null;
    public int? Layer => D("layer_num") is { } l ? (int)l : null;
    public int? TotalLayers => D("total_layer_num") is { } t ? (int)t : null;
    public string JobName => S("subtask_name") ?? "";
    public double? Nozzle => D("nozzle_temper");
    public double? NozzleTarget => D("nozzle_target_temper");
    public double? Bed => D("bed_temper");
    public double? BedTarget => D("bed_target_temper");
    /// <summary>Fehlercode des Druckers (0 = keiner).</summary>
    public long ErrorCode => (long)(D("print_error") ?? 0);
    public int HmsCount { get { lock (_print) return _print["hms"] is JsonArray a ? a.Count : 0; } }
}

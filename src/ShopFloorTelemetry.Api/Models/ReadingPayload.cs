namespace ShopFloorTelemetry.Api.Models;

/* ==========================================================
   READING PAYLOAD
   The raw packet a machine (or the simulator) POSTs to us
   ========================================================== */

/// <summary>
/// Raw incoming telemetry packet. Everything is nullable on purpose so the parser can
/// catch missing fields and say exactly what's wrong instead of the JSON binder just guessing.
/// </summary>
public class ReadingPayload
{
    public string? MachineId { get; set; }

    public double? SpindleTemperatureCelsius { get; set; }

    public double? SpindleLoadPercent { get; set; }

    public double? VibrationMillimetersPerSecond { get; set; }

    public int? SpindleSpeedRpm { get; set; }

    public string? Status { get; set; }

    // optional. if the machine doesn't send a time we stamp it when it lands
    public DateTimeOffset? RecordedAtUtc { get; set; }

    // -------- optional extras from the MTConnect adapter --------
    // where the part cycle is (ToolChange, AirCut, Roughing, Finishing) and this shift's counters for OEE
    public string? Phase { get; set; }

    public int? ShiftPartCount { get; set; }

    public int? ShiftScrapCount { get; set; }

    public double? ShiftCuttingSeconds { get; set; }

    public double? ShiftPlannedSeconds { get; set; }
}

namespace ShopFloorTelemetry.Api.Models;

/* ==========================================================
   MACHINE READING
   One clean, validated packet. This is what we store and show
   ========================================================== */

/// <summary>
/// A validated telemetry reading for one machine at one moment in time.
/// ReadingId is the Table Storage RowKey, so newest readings sort to the top.
/// </summary>
public class MachineReading
{
    public string MachineId { get; set; } = string.Empty;
    public string ReadingId { get; set; } = string.Empty;
    public double SpindleTemperatureCelsius { get; set; }
    public double SpindleLoadPercent { get; set; }
    public double VibrationMillimetersPerSecond { get; set; }
    public int SpindleSpeedRpm { get; set; }
    public MachineStatus Status { get; set; }
    public AlertLevel AlertLevel { get; set; }
    public List<string> AlertReasons { get; set; } = new List<string>();
    public DateTimeOffset RecordedAtUtc { get; set; }

    // -------- optional, only filled when the reading came through the MTConnect adapter --------
    public CuttingPhase? Phase { get; set; }
    public int? ShiftPartCount { get; set; }
    public int? ShiftScrapCount { get; set; }
    public double? ShiftCuttingSeconds { get; set; }
    public double? ShiftPlannedSeconds { get; set; }
}

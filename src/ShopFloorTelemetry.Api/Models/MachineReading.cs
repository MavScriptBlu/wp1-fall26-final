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

    /// <summary>
    /// Newest-first key: inverted ticks plus a short guid, so the latest reading always lists first.
    /// </summary>
    public string ReadingId { get; set; } = string.Empty;

    public double SpindleTemperatureCelsius { get; set; }

    public double SpindleLoadPercent { get; set; }

    public double VibrationMillimetersPerSecond { get; set; }

    public int SpindleSpeedRpm { get; set; }

    public MachineStatus Status { get; set; }

    public AlertLevel AlertLevel { get; set; }

    /// <summary>
    /// Plain words on why it's yellow or red, like which line it crossed.
    /// </summary>
    public List<string> AlertReasons { get; set; } = new List<string>();

    public DateTimeOffset RecordedAtUtc { get; set; }

    // -------- optional, only filled when the reading came through the MTConnect adapter --------
    public CuttingPhase? Phase { get; set; }

    public int? ShiftPartCount { get; set; }

    public int? ShiftScrapCount { get; set; }

    public double? ShiftCuttingSeconds { get; set; }

    /// <summary>
    /// Seconds since this shift started (or since the app first saw the machine). Availability is cutting time over this.
    /// </summary>
    public double? ShiftPlannedSeconds { get; set; }
}

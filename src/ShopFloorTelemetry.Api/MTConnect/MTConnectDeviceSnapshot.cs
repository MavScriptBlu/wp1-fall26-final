namespace ShopFloorTelemetry.Api.MTConnect;

/* ==========================================================
   MTCONNECT DEVICE SNAPSHOT
   One machine's current values, the way an MTConnect agent reports them
   ========================================================== */

/// <summary>
/// The middle shape between XML and our readings. The fake agent builds these to write XML,
/// and the adapter's parser builds them back out of XML. Values use MTConnect's own words (ACTIVE, READY...).
/// </summary>
public class MTConnectDeviceSnapshot
{
    public string MachineId { get; set; } = string.Empty;

    // MTConnect Execution: ACTIVE, READY, STOPPED, INTERRUPTED, FEED_HOLD, WAIT...
    public string Execution { get; set; } = "READY";

    // true when the control has an active fault condition
    public bool HasFault { get; set; }

    public string? Phase { get; set; }

    public double? SpindleSpeedRpm { get; set; }

    public double? SpindleLoadPercent { get; set; }

    public double? SpindleTemperatureCelsius { get; set; }

    public double? VibrationMillimetersPerSecond { get; set; }

    // running totals straight off the control
    public int? PartCountAll { get; set; }

    public int? PartCountBad { get; set; }

    public double? CuttingTimeSeconds { get; set; }

    public DateTimeOffset? TimestampUtc { get; set; }
}

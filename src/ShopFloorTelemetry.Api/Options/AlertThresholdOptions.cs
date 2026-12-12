namespace ShopFloorTelemetry.Api.Options;

/* ==========================================================
   ALERT THRESHOLD OPTIONS
   The red lines. Lives in appsettings so we can tune without a redeploy
   ========================================================== */

/// <summary>
/// Warning and critical limits for each gauge. Hitting the number exactly counts as crossing it.
/// Defaults are sane CNC shop numbers, vibration ones loosely follow the ISO 10816 zones.
/// </summary>
public class AlertThresholdOptions
{
    public const string SectionName = "AlertThresholds";

    public double SpindleTemperatureWarningCelsius { get; set; } = 70.0;

    public double SpindleTemperatureCriticalCelsius { get; set; } = 85.0;

    public double SpindleLoadWarningPercent { get; set; } = 85.0;

    public double SpindleLoadCriticalPercent { get; set; } = 100.0;

    public double VibrationWarningMillimetersPerSecond { get; set; } = 4.5;

    public double VibrationCriticalMillimetersPerSecond { get; set; } = 7.1;

    // if a machine hasn't checked in for this long, the dashboard grays it out
    public int StaleAfterSeconds { get; set; } = 120;
}

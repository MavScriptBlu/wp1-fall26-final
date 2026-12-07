using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   ALERT EVALUATOR
   The stack light logic. Worst gauge wins
   ========================================================== */

/// <summary>
/// Compares each gauge to its warning and critical lines from appsettings.
/// Landing exactly ON a line counts as crossing it, because a part doesn't care about rounding.
/// </summary>
public class AlertEvaluator : IAlertEvaluator
{
    private readonly AlertThresholdOptions _thresholds;

    public AlertEvaluator(IOptions<AlertThresholdOptions> thresholds)
    {
        _thresholds = thresholds.Value;
    }

    /// <summary>
    /// Runs every check and returns the highest level any of them hit.
    /// </summary>
    public AlertEvaluation Evaluate(MachineReading reading)
    {
        List<string> reasons = new List<string>();
        AlertLevel worstLevel = AlertLevel.Normal;

        // a machine that says it's down is a red light no matter what the gauges read
        if (reading.Status == MachineStatus.Down)
        {
            worstLevel = AlertLevel.Critical;
            reasons.Add("Machine reported Down");
        }

        worstLevel = Worst(worstLevel, CheckGauge(reading.SpindleTemperatureCelsius, _thresholds.SpindleTemperatureWarningCelsius,
            _thresholds.SpindleTemperatureCriticalCelsius, "Spindle temperature", "C", reasons));

        worstLevel = Worst(worstLevel, CheckGauge(reading.SpindleLoadPercent, _thresholds.SpindleLoadWarningPercent,
            _thresholds.SpindleLoadCriticalPercent, "Spindle load", "%", reasons));

        worstLevel = Worst(worstLevel, CheckGauge(reading.VibrationMillimetersPerSecond, _thresholds.VibrationWarningMillimetersPerSecond,
            _thresholds.VibrationCriticalMillimetersPerSecond, "Vibration", "mm/s", reasons));

        return new AlertEvaluation { Level = worstLevel, Reasons = reasons };
    }

    /// <summary>
    /// One gauge versus its two lines. Adds a reason when it trips so the dashboard can say WHY it's red.
    /// </summary>
    private static AlertLevel CheckGauge(double value, double warningLine, double criticalLine, string gaugeName, string unit, List<string> reasons)
    {
        if (value >= criticalLine)
        {
            reasons.Add($"{gaugeName} {value} {unit} is at or over critical ({criticalLine} {unit})");
            return AlertLevel.Critical;
        }

        if (value >= warningLine)
        {
            reasons.Add($"{gaugeName} {value} {unit} is at or over warning ({warningLine} {unit})");
            return AlertLevel.Warning;
        }

        return AlertLevel.Normal;
    }

    private static AlertLevel Worst(AlertLevel first, AlertLevel second) => first >= second ? first : second;
}

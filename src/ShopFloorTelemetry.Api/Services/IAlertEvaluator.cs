using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   ALERT EVALUATOR CONTRACT
   ========================================================== */

/// <summary>
/// Looks at a reading and decides Normal, Warning, or Critical, plus the reasons why.
/// </summary>
public interface IAlertEvaluator
{
    AlertEvaluation Evaluate(MachineReading reading);
}

/// <summary>
/// The verdict. Level is the worst thing found, Reasons lists every gauge that tripped.
/// </summary>
public class AlertEvaluation
{
    public AlertLevel Level { get; init; } = AlertLevel.Normal;

    public List<string> Reasons { get; init; } = new List<string>();
}

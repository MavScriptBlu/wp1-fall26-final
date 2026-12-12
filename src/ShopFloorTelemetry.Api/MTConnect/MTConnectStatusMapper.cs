using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.MTConnect;

/* ==========================================================
   MTCONNECT STATUS MAPPER
   MTConnect's words to our three stack light states
   ========================================================== */

/// <summary>
/// An active fault, STOPPED or INTERRUPTED = Down. ACTIVE = Running. Everything else
/// (READY, WAIT, FEED_HOLD, PROGRAM_COMPLETED...) = Idle, since the spindle isn't making parts.
/// </summary>
public static class MTConnectStatusMapper
{
    /// <summary>
    /// A fault beats whatever Execution says. A machine with an active alarm is down, period.
    /// </summary>
    public static MachineStatus ToStatus(string? execution, bool hasFault)
    {
        string value = (execution ?? string.Empty).Trim().ToUpperInvariant();
        if (hasFault || value == "STOPPED" || value == "INTERRUPTED")
        {
            return MachineStatus.Down;
        }

        return value == "ACTIVE" ? MachineStatus.Running : MachineStatus.Idle;
    }

    public static string ToExecution(MachineStatus status) => status switch
    {
        MachineStatus.Running => "ACTIVE",
        MachineStatus.Down => "STOPPED",
        _ => "READY"
    };
}

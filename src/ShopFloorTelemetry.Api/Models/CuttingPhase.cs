namespace ShopFloorTelemetry.Api.Models;

/* ==========================================================
   CUTTING PHASE
   Where the machine is in its part cycle right now
   ========================================================== */

/// <summary>
/// The four steps of one part cycle, in order. None means the machine isn't cutting (idle or down).
/// </summary>
public enum CuttingPhase
{
    None,
    ToolChange,
    AirCut,
    Roughing,
    Finishing
}

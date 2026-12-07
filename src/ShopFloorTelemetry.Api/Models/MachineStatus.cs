namespace ShopFloorTelemetry.Api.Models;

/* ==========================================================
   MACHINE STATUS
   What the machine says it's doing when the packet was sent
   ========================================================== */

/// <summary>
/// The run state a CNC machine reports with every packet. Running, sitting there, or down hard.
/// </summary>
public enum MachineStatus
{
    Running,
    Idle,
    Down
}

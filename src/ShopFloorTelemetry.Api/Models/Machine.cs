namespace ShopFloorTelemetry.Api.Models;

/* ==========================================================
   MACHINE
   A piece of equipment on the floor that sends us packets
   ========================================================== */

/// <summary>
/// One registered machine. MachineId is the key everything else hangs off of.
/// </summary>
public class Machine
{
    public string MachineId { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string MachineType { get; set; } = string.Empty;

    public string Location { get; set; } = string.Empty;
}

/// <summary>
/// What the API takes in on a machine create or update.
/// </summary>
public class MachineRequest
{
    public string? MachineId { get; set; }

    public string? DisplayName { get; set; }

    public string? MachineType { get; set; }

    public string? Location { get; set; }
}

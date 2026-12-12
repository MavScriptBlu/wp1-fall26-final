namespace ShopFloorTelemetry.Api.Models;

/* ==========================================================
   DASHBOARD TILE
   One card on the live board: the machine plus its newest reading
   ========================================================== */

/// <summary>
/// Everything the dashboard needs for one machine card in a single object.
/// LatestReading is null when a machine hasn't checked in yet.
/// </summary>
public class DashboardTile
{
    public Machine Machine { get; set; } = new Machine();

    public MachineReading? LatestReading { get; set; }

    public bool IsStale { get; set; }

    // null until the machine has finished its first part this shift
    public OeeResult? Oee { get; set; }

    // when the machine's current status (running, idle, down) started, if the app has seen the switch
    public DateTimeOffset? StatusSinceUtc { get; set; }
}

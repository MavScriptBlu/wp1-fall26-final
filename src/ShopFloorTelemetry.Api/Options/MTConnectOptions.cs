namespace ShopFloorTelemetry.Api.Options;

/* ==========================================================
   MTCONNECT OPTIONS
   Where the adapter reads machine data from and how often
   ========================================================== */

/// <summary>
/// AgentUrl empty = read this app's own fake agent at /mtconnect/current.
/// Point it at a real MTConnect agent's /current and the rest of the app doesn't change.
/// </summary>
public class MTConnectOptions
{
    public const string SectionName = "MTConnect";

    public bool AdapterEnabled { get; set; } = true;

    public string AgentUrl { get; set; } = string.Empty;

    public int PollSeconds { get; set; } = 10;
}

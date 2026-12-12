using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   TELEMETRY SERVICE CONTRACT
   ========================================================== */

/// <summary>
/// The middle man between the endpoints and storage: parse, judge, log, save.
/// </summary>
public interface ITelemetryService
{
    Task<IngestResult> IngestAsync(ReadingPayload? payload, CancellationToken cancellationToken);
    Task<IngestResult> ReplaceReadingAsync(string machineId, string readingId, ReadingPayload? payload, CancellationToken cancellationToken);
    Task<List<DashboardTile>> GetDashboardAsync(CancellationToken cancellationToken);
}

/// <summary>
/// How an ingest or update went. Endpoints turn Outcome into the right HTTP status code.
/// </summary>
public class IngestResult
{
    public IngestOutcome Outcome { get; init; }

    public MachineReading? Reading { get; init; }

    public List<string> Errors { get; init; } = new List<string>();
}

/// <summary>
/// How an ingest went, so the endpoint knows which status code to send back.
/// </summary>
public enum IngestOutcome
{
    Accepted,
    Invalid,
    UnknownMachine,
    NotFound,
    StorageFailed
}

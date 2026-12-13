using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Api.Endpoints;

/* ==========================================================
   READING ENDPOINTS
   Ingest plus full CRUD on readings
   ========================================================== */

/// <summary>
/// POST /api/readings takes packets in. The rest live under a machine since a reading belongs to one.
/// </summary>
public static class ReadingEndpoints
{
    public const int DefaultTake = 20;

    public const int MaximumTake = 200;

    /// <summary>
    /// Ingest plus reading CRUD. A PUT re-grades the alert, since the numbers it was graded on just changed.
    /// </summary>
    public static IEndpointRouteBuilder MapReadingEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/api/readings", IngestAsync).WithTags("Readings").WithSummary("Send in one telemetry packet");

        RouteGroupBuilder group = routes.MapGroup("/api/machines/{machineId}/readings").WithTags("Readings");
        group.MapGet("/", GetRecentAsync).WithSummary("Newest readings for a machine, newest first");
        group.MapGet("/{readingId}", GetOneAsync).WithSummary("One reading");
        group.MapPut("/{readingId}", ReplaceAsync).WithSummary("Fix a reading (the alert gets re-graded)");
        group.MapDelete("/{readingId}", DeleteAsync).WithSummary("Delete a reading");

        return routes;
    }

    /// <summary>
    /// The front door for telemetry. 201 when saved, 400 bad packet, 404 unknown machine, 503 storage down.
    /// </summary>
    private static async Task<IResult> IngestAsync(ReadingPayload? payload, ITelemetryService telemetryService, CancellationToken cancellationToken)
    {
        IngestResult result = await telemetryService.IngestAsync(payload, cancellationToken);
        return ToHttpResult(result, created: true);
    }

    private static async Task<IResult> GetRecentAsync(string machineId, int? take, ITelemetryRepository repository, CancellationToken cancellationToken)
    {
        // clamp take so nobody asks for a million rows and melts the free tier
        int safeTake = Math.Clamp(take ?? DefaultTake, 1, MaximumTake);
        List<MachineReading> readings = await repository.GetRecentReadingsAsync(IdentifierRules.Normalize(machineId), safeTake, cancellationToken);
        return Results.Ok(readings);
    }

    private static async Task<IResult> GetOneAsync(string machineId, string readingId, ITelemetryRepository repository, CancellationToken cancellationToken)
    {
        MachineReading? reading = await repository.GetReadingAsync(IdentifierRules.Normalize(machineId), readingId, cancellationToken);
        return reading == null ? Results.NotFound() : Results.Ok(reading);
    }

    private static async Task<IResult> ReplaceAsync(string machineId, string readingId, ReadingPayload? payload, ITelemetryService telemetryService, CancellationToken cancellationToken)
    {
        IngestResult result = await telemetryService.ReplaceReadingAsync(IdentifierRules.Normalize(machineId), readingId, payload, cancellationToken);
        return ToHttpResult(result, created: false);
    }

    private static async Task<IResult> DeleteAsync(string machineId, string readingId, ITelemetryRepository repository, ILogger<MachineReading> logger, CancellationToken cancellationToken)
    {
        string normalizedId = IdentifierRules.Normalize(machineId);
        bool deleted = await repository.DeleteReadingAsync(normalizedId, readingId, cancellationToken);
        if (!deleted)
        {
            return Results.NotFound();
        }

        logger.LogInformation("Deleted reading {ReadingId} from {MachineId}", readingId, normalizedId);
        return Results.NoContent();
    }

    /// <summary>
    /// Turns what the service decided into a status code. One mapping, used by POST and PUT.
    /// </summary>
    public static IResult ToHttpResult(IngestResult result, bool created)
    {
        return result.Outcome switch
        {
            IngestOutcome.Accepted when created => Results.Created(
                $"/api/machines/{result.Reading!.MachineId}/readings/{result.Reading.ReadingId}", result.Reading),
            IngestOutcome.Accepted => Results.Ok(result.Reading),
            IngestOutcome.Invalid => Results.ValidationProblem(new Dictionary<string, string[]> { ["payload"] = result.Errors.ToArray() }),
            IngestOutcome.UnknownMachine => Results.NotFound(new { errors = result.Errors }),
            IngestOutcome.NotFound => Results.NotFound(),
            _ => Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, detail: string.Join(" ", result.Errors))
        };
    }
}

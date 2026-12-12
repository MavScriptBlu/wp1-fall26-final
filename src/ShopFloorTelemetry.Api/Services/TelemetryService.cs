using System.Diagnostics;
using Azure;
using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   TELEMETRY SERVICE
   Where a packet goes from "some JSON" to "a row with a stack light color"
   ========================================================== */

/// <summary>
/// Runs every packet through the same line: parse it, make sure the machine is real, grade it,
/// log what happened at the right level, then hand it to the repository.
/// </summary>
public class TelemetryService : ITelemetryService
{
    private readonly ITelemetryRepository _repository;

    private readonly IPayloadParser _parser;

    private readonly IAlertEvaluator _alertEvaluator;

    private readonly AlertThresholdOptions _thresholds;

    private readonly OeeOptions _oeeOptions;

    private readonly StorageRetryPolicy _retryPolicy;

    private readonly StatusChangeTracker _statusChangeTracker;

    private readonly TimeProvider _timeProvider;

    private readonly ILogger<TelemetryService> _logger;

    public TelemetryService(
        ITelemetryRepository repository,
        IPayloadParser parser,
        IAlertEvaluator alertEvaluator,
        IOptions<AlertThresholdOptions> thresholds,
        IOptions<OeeOptions> oeeOptions,
        StorageRetryPolicy retryPolicy,
        StatusChangeTracker statusChangeTracker,
        TimeProvider timeProvider,
        ILogger<TelemetryService> logger)
    {
        _repository = repository;
        _parser = parser;
        _alertEvaluator = alertEvaluator;
        _thresholds = thresholds.Value;
        _oeeOptions = oeeOptions.Value;
        _retryPolicy = retryPolicy;
        _statusChangeTracker = statusChangeTracker;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /* -------------------- ingest -------------------- */

    /// <summary>
    /// Takes one raw packet all the way to storage, or explains why it got bounced.
    /// </summary>
    public async Task<IngestResult> IngestAsync(ReadingPayload? payload, CancellationToken cancellationToken)
    {
        // every log line about this packet carries the same TraceId and MachineId (Week 11 style scoped logging)
        // a message-template scope reads clean in the console and still lands as separate TraceId/MachineId fields in JSON logs
        using IDisposable? logScope = _logger.BeginScope("TraceId {TraceId} MachineId {MachineId}",
            Activity.Current?.TraceId.ToString() ?? ActivityTraceId.CreateRandom().ToString(),
            payload?.MachineId ?? "(none)");
        Stopwatch stopwatch = Stopwatch.StartNew();
        _logger.LogDebug("Ingest started for {MachineId}", payload?.MachineId ?? "(none)");

        ParseResult parseResult = _parser.Parse(payload);
        if (!parseResult.IsValid)
        {
            // bad packets are a Warning, not an Error: the app is fine, the sender isn't
            _logger.LogWarning("Rejected telemetry packet from {MachineId}: {ErrorCount} problem(s): {Errors}",
                payload?.MachineId ?? "(none)", parseResult.Errors.Count, string.Join("; ", parseResult.Errors));
            return new IngestResult { Outcome = IngestOutcome.Invalid, Errors = parseResult.Errors };
        }

        MachineReading reading = parseResult.Reading!;
        Machine? machine = await _repository.GetMachineAsync(reading.MachineId, cancellationToken);
        if (machine == null)
        {
            _logger.LogWarning("Packet anomaly: machine {MachineId} isn't registered, packet dropped", reading.MachineId);
            return new IngestResult
            {
                Outcome = IngestOutcome.UnknownMachine,
                Errors = new List<string> { $"Machine '{reading.MachineId}' isn't registered. Add it with POST /api/machines first." }
            };
        }

        ApplyAlert(reading);

        try
        {
            // transient storage hiccups get jittered retries before this counts as a failure
            await _retryPolicy.ExecuteAsync(token => _repository.AddReadingAsync(reading, token), "AddReading", cancellationToken);
        }
        catch (RequestFailedException exception)
        {
            _logger.LogError(exception, "Failed to save reading {ReadingId} for {MachineId}, storage said {StatusCode}",
                reading.ReadingId, reading.MachineId, exception.Status);
            return new IngestResult { Outcome = IngestOutcome.StorageFailed, Errors = new List<string> { "Storage is having a moment. Try again." } };
        }

        _statusChangeTracker.Track(reading.MachineId, reading.Status, reading.RecordedAtUtc);

        _logger.LogInformation("Ingested reading {ReadingId} from {MachineId}: {Temperature} C, {Load}% load, {Vibration} mm/s, {Status}, phase {Phase}, alert {AlertLevel} in {ElapsedMilliseconds} ms",
            reading.ReadingId, reading.MachineId, reading.SpindleTemperatureCelsius, reading.SpindleLoadPercent,
            reading.VibrationMillimetersPerSecond, reading.Status, reading.Phase?.ToString() ?? "none", reading.AlertLevel, stopwatch.ElapsedMilliseconds);

        // Week 11 rule of thumb: anything slower than half a second is worth a Warning
        if (stopwatch.ElapsedMilliseconds > 500)
        {
            _logger.LogWarning("Slow ingest for {MachineId}: {ElapsedMilliseconds} ms", reading.MachineId, stopwatch.ElapsedMilliseconds);
        }

        return new IngestResult { Outcome = IngestOutcome.Accepted, Reading = reading };
    }

    /* -------------------- update -------------------- */

    /// <summary>
    /// PUT for a reading. Same checks as ingest, but it keeps the original id and timestamp
    /// so the row stays in its spot in the timeline.
    /// </summary>
    public async Task<IngestResult> ReplaceReadingAsync(string machineId, string readingId, ReadingPayload? payload, CancellationToken cancellationToken)
    {
        MachineReading? existing = await _repository.GetReadingAsync(machineId, readingId, cancellationToken);
        if (existing == null)
        {
            return new IngestResult { Outcome = IngestOutcome.NotFound };
        }

        if (payload != null)
        {
            // the route owns the machine id and the clock, the body can't move a reading to another machine
            payload.MachineId = machineId;
            payload.RecordedAtUtc = existing.RecordedAtUtc;
        }

        ParseResult parseResult = _parser.Parse(payload);
        if (!parseResult.IsValid)
        {
            _logger.LogWarning("Rejected update for reading {ReadingId} on {MachineId}: {Errors}",
                readingId, machineId, string.Join("; ", parseResult.Errors));
            return new IngestResult { Outcome = IngestOutcome.Invalid, Errors = parseResult.Errors };
        }

        MachineReading updated = parseResult.Reading!;
        updated.ReadingId = readingId;
        ApplyAlert(updated);

        bool saved = await _repository.UpdateReadingAsync(updated, cancellationToken);
        if (!saved)
        {
            return new IngestResult { Outcome = IngestOutcome.NotFound };
        }

        _logger.LogInformation("Updated reading {ReadingId} on {MachineId}, alert is now {AlertLevel}", readingId, machineId, updated.AlertLevel);
        return new IngestResult { Outcome = IngestOutcome.Accepted, Reading = updated };
    }

    /* -------------------- dashboard -------------------- */

    /// <summary>
    /// One tile per machine with its newest reading. Each lookup is a single partition, top 1 query.
    /// </summary>
    public async Task<List<DashboardTile>> GetDashboardAsync(CancellationToken cancellationToken)
    {
        List<Machine> machines = await _repository.GetMachinesAsync(cancellationToken);
        DateTimeOffset now = _timeProvider.GetUtcNow();
        List<DashboardTile> tiles = new List<DashboardTile>();

        foreach (Machine machine in machines)
        {
            List<MachineReading> latest = await _repository.GetRecentReadingsAsync(machine.MachineId, 1, cancellationToken);
            MachineReading? latestReading = latest.FirstOrDefault();
            bool isStale = latestReading == null
                || (now - latestReading.RecordedAtUtc).TotalSeconds > _thresholds.StaleAfterSeconds;

            OeeResult? oee = latestReading == null ? null : OeeCalculator.Calculate(latestReading, _oeeOptions.IdealCuttingSecondsPerPart);

            DateTimeOffset? statusSince = latestReading == null ? null : _statusChangeTracker.GetStatusSince(machine.MachineId, latestReading.Status);

            tiles.Add(new DashboardTile { Machine = machine, LatestReading = latestReading, IsStale = isStale, Oee = oee, StatusSinceUtc = statusSince });
        }

        return tiles;
    }

    /// <summary>
    /// Grades the reading and logs a Warning when a machine crosses a line, so it pops in Log Stream.
    /// </summary>
    private void ApplyAlert(MachineReading reading)
    {
        AlertEvaluation evaluation = _alertEvaluator.Evaluate(reading);
        reading.AlertLevel = evaluation.Level;
        reading.AlertReasons = evaluation.Reasons;

        if (evaluation.Level != AlertLevel.Normal)
        {
            _logger.LogWarning("Threshold alert {AlertLevel} on {MachineId}: {Reasons}",
                evaluation.Level, reading.MachineId, string.Join("; ", evaluation.Reasons));
        }
    }
}

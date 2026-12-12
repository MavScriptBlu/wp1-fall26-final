using System.Diagnostics;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Api.MTConnect;

/* ==========================================================
   MTCONNECT ADAPTER SERVICE
   Polls an MTConnect agent and feeds every machine into the ingest line
   ========================================================== */

/// <summary>
/// The piece that would sit on a shop floor PC. Every PollSeconds it reads the agent's /current,
/// parses each machine, works out this shift's counters, and ingests a reading per machine.
/// Today the agent is this app's own fake one; swap MTConnect__AgentUrl for a real agent and nothing else changes.
/// </summary>
public class MTConnectAdapterService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly MTConnectAgentClient _agentClient;

    private readonly ShiftCounterTracker _shiftCounterTracker;

    private readonly MTConnectOptions _options;

    private readonly IServer _server;

    private readonly IHostApplicationLifetime _lifetime;

    private readonly TimeProvider _timeProvider;

    private readonly ILogger<MTConnectAdapterService> _logger;

    public MTConnectAdapterService(
        IServiceScopeFactory scopeFactory,
        MTConnectAgentClient agentClient,
        ShiftCounterTracker shiftCounterTracker,
        IOptions<MTConnectOptions> options,
        IServer server,
        IHostApplicationLifetime lifetime,
        TimeProvider timeProvider,
        ILogger<MTConnectAdapterService> logger)
    {
        _scopeFactory = scopeFactory;
        _agentClient = agentClient;
        _shiftCounterTracker = shiftCounterTracker;
        _options = options.Value;
        _server = server;
        _lifetime = lifetime;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.AdapterEnabled)
        {
            _logger.LogInformation("MTConnect adapter is turned off");
            return;
        }

        // the fake agent lives in this same app, so wait until the web server is actually listening
        if (!await WaitForStartupAsync(stoppingToken))
        {
            return;
        }

        Uri? agentUrl = ResolveAgentUrl();
        if (agentUrl == null)
        {
            _logger.LogError("MTConnect adapter couldn't work out an agent URL, set MTConnect__AgentUrl");
            return;
        }

        int pollSeconds = Math.Max(2, _options.PollSeconds);
        _logger.LogInformation("MTConnect adapter polling {AgentUrl} every {PollSeconds}s", agentUrl, pollSeconds);

        using PeriodicTimer timer = new PeriodicTimer(TimeSpan.FromSeconds(pollSeconds));
        do
        {
            try
            {
                await PollOnceAsync(agentUrl, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (HttpRequestException exception)
            {
                // agent down or unreachable: log it and try again next round, like a real adapter would
                _logger.LogWarning(exception, "MTConnect agent at {AgentUrl} didn't answer, will retry next poll", agentUrl);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "MTConnect poll failed, will retry next poll");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// One read of the agent, one reading per machine. Each machine gets its own log scope so every line
    /// about it carries the same TraceId and MachineId.
    /// </summary>
    public async Task PollOnceAsync(Uri agentUrl, CancellationToken cancellationToken)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        _logger.LogDebug("Polling MTConnect agent {AgentUrl}", agentUrl);

        string xml = await _agentClient.GetCurrentAsync(agentUrl, cancellationToken);
        MTConnectParseResult parseResult = MTConnectStreamParser.Parse(xml);
        foreach (string error in parseResult.Errors)
        {
            _logger.LogWarning("MTConnect parse problem: {ParseError}", error);
        }

        using IServiceScope scope = _scopeFactory.CreateScope();
        ITelemetryService telemetryService = scope.ServiceProvider.GetRequiredService<ITelemetryService>();
        DateTimeOffset nowUtc = _timeProvider.GetUtcNow();
        int acceptedCount = 0;

        foreach (MTConnectDeviceSnapshot snapshot in parseResult.Devices)
        {
            // a fresh activity per machine gives each reading its own TraceId, same as an HTTP request would get
            using Activity ingestActivity = new Activity("MTConnectIngest").Start();
            using IDisposable? logScope = _logger.BeginScope("Source {Source}", "mtconnect");

            ShiftCounters? shiftCounters = snapshot.PartCountAll != null && snapshot.PartCountBad != null && snapshot.CuttingTimeSeconds != null
                ? _shiftCounterTracker.Track(snapshot.MachineId, nowUtc, snapshot.PartCountAll.Value, snapshot.PartCountBad.Value, snapshot.CuttingTimeSeconds.Value)
                : null;

            ReadingPayload payload = MTConnectReadingMapper.ToPayload(snapshot, shiftCounters);
            IngestResult result = await telemetryService.IngestAsync(payload, cancellationToken);
            if (result.Outcome == IngestOutcome.Accepted)
            {
                acceptedCount++;
            }
        }

        _logger.LogDebug("MTConnect poll done: {AcceptedCount} of {DeviceCount} machines ingested in {ElapsedMilliseconds} ms",
            acceptedCount, parseResult.Devices.Count, stopwatch.ElapsedMilliseconds);
    }

    private async Task<bool> WaitForStartupAsync(CancellationToken stoppingToken)
    {
        TaskCompletionSource started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration startedRegistration = _lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        using CancellationTokenRegistration stoppingRegistration = stoppingToken.Register(() => started.TrySetCanceled());

        try
        {
            await started.Task;
            return true;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Uses MTConnect__AgentUrl when it's set. Otherwise points at this app's own /mtconnect/current
    /// on whatever port the server came up on (8080 in the container).
    /// </summary>
    private Uri? ResolveAgentUrl()
    {
        if (!string.IsNullOrWhiteSpace(_options.AgentUrl))
        {
            return Uri.TryCreate(_options.AgentUrl, UriKind.Absolute, out Uri? configured) ? configured : null;
        }

        string? address = _server.Features.Get<IServerAddressesFeature>()?.Addresses
            .OrderBy(item => item.StartsWith("https", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .FirstOrDefault();
        if (address == null)
        {
            return null;
        }

        // "listen on everything" addresses aren't something you can call, localhost is
        string callable = address.Replace("://+", "://localhost").Replace("://*", "://localhost")
            .Replace("://0.0.0.0", "://localhost").Replace("://[::]", "://localhost");

        return Uri.TryCreate(callable.TrimEnd('/') + "/mtconnect/current", UriKind.Absolute, out Uri? local) ? local : null;
    }
}

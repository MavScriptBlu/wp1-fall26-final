using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   MOCK TELEMETRY SIMULATOR
   Fake machines so the dashboard has a pulse without real hardware
   ========================================================== */

/// <summary>
/// Background worker that sends a packet for every registered machine on a timer.
/// It goes through the SAME TelemetryService as a real POST, so the fake data gets parsed, graded and logged for real.
/// </summary>
public class MockTelemetrySimulator : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SimulatorOptions _options;
    private readonly ILogger<MockTelemetrySimulator> _logger;

    // each machine remembers where its gauges were so numbers drift instead of jumping all over
    private readonly Dictionary<string, SimulatedMachine> _machineStates = new Dictionary<string, SimulatedMachine>();

    public MockTelemetrySimulator(IServiceScopeFactory scopeFactory, IOptions<SimulatorOptions> options, ILogger<MockTelemetrySimulator> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// The loop. One tick every IntervalSeconds until the app shuts down.
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("Mock telemetry simulator is turned off");
            return;
        }

        int intervalSeconds = Math.Max(2, _options.IntervalSeconds);
        _logger.LogInformation("Mock telemetry simulator started, one packet per machine every {IntervalSeconds}s", intervalSeconds);

        using PeriodicTimer timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSeconds));
        do
        {
            try
            {
                await SendTickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // one bad tick shouldn't kill the whole feed, log it and try again next round
                _logger.LogError(exception, "Simulator tick failed, will retry next interval");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Builds and ingests one packet per registered machine.
    /// </summary>
    private async Task SendTickAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        ITelemetryRepository repository = scope.ServiceProvider.GetRequiredService<ITelemetryRepository>();
        ITelemetryService telemetryService = scope.ServiceProvider.GetRequiredService<ITelemetryService>();

        List<Machine> machines = await repository.GetMachinesAsync(cancellationToken);
        foreach (Machine machine in machines)
        {
            ReadingPayload payload = BuildPayload(machine.MachineId);
            await telemetryService.IngestAsync(payload, cancellationToken);
        }
    }

    /// <summary>
    /// Moves this machine's fake gauges one tick and builds the packet for it.
    /// </summary>
    private ReadingPayload BuildPayload(string machineId)
    {
        if (!_machineStates.TryGetValue(machineId, out SimulatedMachine? machine))
        {
            machine = new SimulatedMachine();
            _machineStates[machineId] = machine;
        }

        machine.Advance(Random.Shared, _options.SpikeChance);
        return machine.ToPayload(machineId);
    }
}

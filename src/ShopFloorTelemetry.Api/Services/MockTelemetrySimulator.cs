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
    private readonly Dictionary<string, SimulatedMachineState> _machineStates = new Dictionary<string, SimulatedMachineState>();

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
    /// Random walk for each gauge, with the odd spike or breakdown so the alerts get a workout.
    /// </summary>
    private ReadingPayload BuildPayload(string machineId)
    {
        if (!_machineStates.TryGetValue(machineId, out SimulatedMachineState? state))
        {
            state = new SimulatedMachineState();
            _machineStates[machineId] = state;
        }

        Random random = Random.Shared;

        // machines that were down come back up most of the time, like a real reset
        if (state.Status == MachineStatus.Down && random.NextDouble() < 0.6)
        {
            state.Status = MachineStatus.Running;
        }
        else if (random.NextDouble() < 0.05)
        {
            state.Status = state.Status == MachineStatus.Running ? MachineStatus.Idle : MachineStatus.Running;
        }

        bool isRunning = state.Status == MachineStatus.Running;
        double targetTemperature = isRunning ? 55.0 : 32.0;
        double targetLoad = isRunning ? 60.0 : 3.0;
        double targetVibration = isRunning ? 2.2 : 0.3;

        // drift a little toward the target plus some noise
        state.Temperature += (targetTemperature - state.Temperature) * 0.2 + Noise(random, 2.0);
        state.Load += (targetLoad - state.Load) * 0.3 + Noise(random, 6.0);
        state.Vibration += (targetVibration - state.Vibration) * 0.3 + Noise(random, 0.4);

        if (isRunning && random.NextDouble() < _options.SpikeChance)
        {
            int spikeKind = random.Next(0, 4);
            switch (spikeKind)
            {
                case 0: state.Temperature += random.Next(18, 35); break;
                case 1: state.Load += random.Next(25, 45); break;
                case 2: state.Vibration += 3.0 + random.NextDouble() * 4.0; break;
                default: state.Status = MachineStatus.Down; break;
            }
        }

        int rpm = state.Status == MachineStatus.Running ? random.Next(6000, 12000) : 0;

        return new ReadingPayload
        {
            MachineId = machineId,
            SpindleTemperatureCelsius = Math.Clamp(Math.Round(state.Temperature, 1), 15.0, 120.0),
            SpindleLoadPercent = Math.Clamp(Math.Round(state.Load, 1), 0.0, 140.0),
            VibrationMillimetersPerSecond = Math.Clamp(Math.Round(state.Vibration, 2), 0.0, 20.0),
            SpindleSpeedRpm = rpm,
            Status = state.Status.ToString()
        };
    }

    private static double Noise(Random random, double spread) => (random.NextDouble() - 0.5) * spread;

    /// <summary>
    /// Where one fake machine's gauges currently sit between ticks.
    /// </summary>
    private class SimulatedMachineState
    {
        public MachineStatus Status { get; set; } = MachineStatus.Running;
        public double Temperature { get; set; } = 40.0;
        public double Load { get; set; } = 40.0;
        public double Vibration { get; set; } = 1.5;
    }
}

using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.MTConnect;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   SHOP FLOOR SIMULATOR
   Keeps one fake machine per registered machine, and hands out MTConnect snapshots
   ========================================================== */

/// <summary>
/// The fake shop floor behind the fake agent. Machines get created the first time they're asked about,
/// each starting at its own spot in the cycle so they don't all tool change in lockstep.
/// Machines catch up to the current time whenever they're read, so nothing needs a timer here.
/// </summary>
public class ShopFloorSimulator
{
    private readonly SimulatorOptions _options;

    private readonly TimeProvider _timeProvider;

    private readonly object _lock = new object();

    private readonly Dictionary<string, SimulatedMachine> _machines = new Dictionary<string, SimulatedMachine>();

    public ShopFloorSimulator(IOptions<SimulatorOptions> options, TimeProvider timeProvider)
    {
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    public bool IsEnabled => _options.Enabled;

    /// <summary>
    /// Current values for each machine id asked for, shaped the way an MTConnect agent reports them.
    /// </summary>
    public List<MTConnectDeviceSnapshot> GetSnapshots(IEnumerable<string> machineIds)
    {
        DateTimeOffset nowUtc = _timeProvider.GetUtcNow();
        List<MTConnectDeviceSnapshot> snapshots = new List<MTConnectDeviceSnapshot>();

        lock (_lock)
        {
            foreach (string machineId in machineIds)
            {
                SimulatedMachine machine = GetOrCreate(machineId);
                machine.AdvanceTo(nowUtc);
                snapshots.Add(ToSnapshot(machineId, machine, nowUtc));
            }
        }

        return snapshots;
    }

    private SimulatedMachine GetOrCreate(string machineId)
    {
        if (!_machines.TryGetValue(machineId, out SimulatedMachine? machine))
        {
            int stableNumber = StableNumber(machineId);
            int cycleSeconds = SimulatedMachine.ToolChangeSeconds + SimulatedMachine.IdealCuttingSecondsPerPart;
            machine = new SimulatedMachine(new Random(stableNumber), stableNumber % cycleSeconds,
                _options.BreakdownChancePerPart, _options.IdleChancePerPart);
            _machines[machineId] = machine;
        }

        return machine;
    }

    /// <summary>
    /// What one fake machine looks like to the outside world right now, in MTConnect terms.
    /// </summary>
    public static MTConnectDeviceSnapshot ToSnapshot(string machineId, SimulatedMachine machine, DateTimeOffset nowUtc) => new MTConnectDeviceSnapshot
    {
        MachineId = machineId,
        Execution = MTConnectStatusMapper.ToExecution(machine.Status),
        HasFault = machine.Status == MachineStatus.Down,
        Phase = machine.Phase == CuttingPhase.None ? null : machine.Phase.ToString(),
        SpindleSpeedRpm = machine.SpindleSpeedRpm,
        SpindleLoadPercent = Math.Round(machine.Load, 1),
        SpindleTemperatureCelsius = Math.Round(machine.Temperature, 1),
        VibrationMillimetersPerSecond = Math.Round(machine.Vibration, 2),
        PartCountAll = machine.PartCount,
        PartCountBad = machine.ScrapCount,
        CuttingTimeSeconds = machine.CuttingSeconds,
        TimestampUtc = nowUtc
    };

    // string.GetHashCode changes every run, this one doesn't, so a machine keeps its spot in the cycle
    private static int StableNumber(string text)
    {
        int total = 17;
        foreach (char character in text)
        {
            total = unchecked(total * 31 + character);
        }

        return Math.Abs(total % 100000);
    }
}

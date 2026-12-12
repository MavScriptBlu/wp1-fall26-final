using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   SIMULATED MACHINE
   One fake CNC that runs real part cycles: tool change, air cut, roughing, finishing
   ========================================================== */

/// <summary>
/// A fake machine that moves one second at a time like a real spindle. Rpm, load and vibration step together
/// with the phase, the tool wears out over a few parts (vibration creeps up until the next fresh tool),
/// heat builds slow and sheds slower, and it counts cutting time, parts and scrap the way a control does.
/// </summary>
public class SimulatedMachine
{
    // -------- the part cycle, in seconds --------
    public const int ToolChangeSeconds = 15;

    public const int AirCutSeconds = 20;

    public const int RoughingSeconds = 110;

    public const int FinishingSeconds = 35;

    // ideal spindle-on time for one part with a sharp tool (air cut + roughing + finishing)
    public const int IdealCuttingSecondsPerPart = AirCutSeconds + RoughingSeconds + FinishingSeconds;

    // -------- tool wear --------
    // a fresh tool roughs 4 parts (around 12 minutes), wearing a little every second it's in the cut
    public const int ToolLifeParts = 4;

    public const double WornOutAt = 1.0;

    // once the tool is past this, the operator backs the feed off and roughing runs slower
    public const double SlowdownWearLevel = 0.7;

    public const double SlowdownFactor = 0.15;

    // -------- heat --------
    public const double AmbientTemperatureCelsius = 22.0;

    public const double HeatUpSeconds = 240.0;

    public const double CoolDownSeconds = 600.0;

    // -------- how long the bad stuff lasts --------
    public const int MinimumStopSeconds = 60;

    public const int MaximumStopSeconds = 180;

    // anything longer than this between looks and the machine just jumps ahead instead of replaying every second
    private const int MaximumCatchUpSeconds = 3600;

    private readonly Random _random;

    private readonly double _breakdownChancePerPart;

    private readonly double _idleChancePerPart;

    private DateTimeOffset? _lastUpdatedUtc;

    private int _secondsLeftInStop;

    private long _clockSeconds;

    private int _partsOnTool;

    private readonly double _rippleOffset;

    public MachineStatus Status { get; private set; } = MachineStatus.Running;

    public CuttingPhase Phase { get; private set; } = CuttingPhase.ToolChange;

    public int SecondsIntoCycle { get; private set; }

    public double ToolWear { get; private set; }

    public double Temperature { get; private set; } = 35.0;

    public double Load { get; private set; }

    public double Vibration { get; private set; }

    public int SpindleSpeedRpm { get; private set; }

    // running totals, the same counters a real control keeps
    public long CuttingSeconds { get; private set; }

    public int PartCount { get; private set; }

    public int ScrapCount { get; private set; }

    public int PartsOnTool => _partsOnTool;

    /// <param name="random">Seeded in tests so every run takes the same path.</param>
    /// <param name="startSecondsIntoCycle">Spreads machines out so they don't all tool change at once.</param>
    public SimulatedMachine(Random random, int startSecondsIntoCycle = 0, double breakdownChancePerPart = 0.03, double idleChancePerPart = 0.05)
    {
        _random = random;
        _breakdownChancePerPart = breakdownChancePerPart;
        _idleChancePerPart = idleChancePerPart;
        SecondsIntoCycle = Math.Max(0, startSecondsIntoCycle) % (ToolChangeSeconds + AirCutSeconds + RoughingSeconds + FinishingSeconds);

        // every machine's chip-load wave sits at its own spot so two machines in the same phase don't read identical
        _rippleOffset = random.NextDouble() * Math.PI * 2.0;
        ApplyPhaseOutputs();
    }

    /// <summary>
    /// Total seconds in the current cycle. Roughing stretches out when a worn tool gets its feed backed off.
    /// </summary>
    public int CurrentCycleSeconds => ToolChangeSeconds + AirCutSeconds + CurrentRoughingSeconds + FinishingSeconds;

    private int CurrentRoughingSeconds => ToolWear >= SlowdownWearLevel
        ? (int)Math.Round(RoughingSeconds * (1.0 + SlowdownFactor))
        : RoughingSeconds;

    /// <summary>
    /// Moves the machine forward to "now", one second at a time. First call just starts the clock.
    /// </summary>
    public void AdvanceTo(DateTimeOffset nowUtc)
    {
        if (_lastUpdatedUtc == null)
        {
            _lastUpdatedUtc = nowUtc;
            return;
        }

        long elapsedSeconds = (long)Math.Floor((nowUtc - _lastUpdatedUtc.Value).TotalSeconds);
        if (elapsedSeconds <= 0)
        {
            return;
        }

        long secondsToRun = Math.Min(elapsedSeconds, MaximumCatchUpSeconds);
        for (long second = 0; second < secondsToRun; second++)
        {
            StepOneSecond();
        }

        _lastUpdatedUtc = _lastUpdatedUtc.Value.AddSeconds(elapsedSeconds);
    }

    /// <summary>
    /// Puts the machine straight into a breakdown. Tests use it, and so does the random breakdown check.
    /// </summary>
    public void BreakDown()
    {
        Status = MachineStatus.Down;
        _secondsLeftInStop = _random.Next(MinimumStopSeconds, MaximumStopSeconds + 1);
        ApplyPhaseOutputs();
    }

    /// <summary>
    /// One second of machine time. Everything else is built out of these.
    /// </summary>
    public void StepOneSecond()
    {
        _clockSeconds++;

        if (Status != MachineStatus.Running)
        {
            _secondsLeftInStop--;
            if (_secondsLeftInStop <= 0)
            {
                // back to work: a crash gets a fresh tool, and every restart begins at a tool change
                if (Status == MachineStatus.Down)
                {
                    ToolWear = 0.0;
                    _partsOnTool = 0;
                }

                Status = MachineStatus.Running;
                SecondsIntoCycle = 0;
            }
        }
        else
        {
            SecondsIntoCycle++;
            if (SecondsIntoCycle >= CurrentCycleSeconds)
            {
                FinishPart();
            }
        }

        ApplyPhaseOutputs();
        ApplyHeat();

        if (SpindleSpeedRpm > 0)
        {
            CuttingSeconds++;
        }

        // the tool only wears while it's actually in the material
        if (Phase == CuttingPhase.Roughing)
        {
            ToolWear = Math.Min(WornOutAt, ToolWear + WornOutAt / (ToolLifeParts * (double)RoughingSeconds));
        }
    }

    /* -------------------- the moving parts -------------------- */

    /// <summary>
    /// End of a cycle: count the part, maybe scrap it, wear the tool, then roll for idle time or a breakdown.
    /// </summary>
    private void FinishPart()
    {
        PartCount++;

        // a worn tool makes more bad parts
        double scrapChance = ToolWear >= 0.85 ? 0.08 : 0.02;
        if (_random.NextDouble() < scrapChance)
        {
            ScrapCount++;
        }

        _partsOnTool++;
        SecondsIntoCycle = 0;

        double roll = _random.NextDouble();
        if (roll < _breakdownChancePerPart)
        {
            BreakDown();
        }
        else if (roll < _breakdownChancePerPart + _idleChancePerPart)
        {
            // waiting on material or an inspection, spindle off
            Status = MachineStatus.Idle;
            _secondsLeftInStop = _random.Next(MinimumStopSeconds, MaximumStopSeconds + 1);
        }
    }

    /// <summary>
    /// Sets rpm, load and vibration for wherever the machine is. They always move together, never on their own.
    /// </summary>
    private void ApplyPhaseOutputs()
    {
        if (Status != MachineStatus.Running)
        {
            Phase = CuttingPhase.None;
            StopSpindle();
            return;
        }

        Phase = PhaseAt(SecondsIntoCycle);

        // a fresh tool goes in at the start of the tool change once the old one has done its parts
        if (Phase == CuttingPhase.ToolChange && SecondsIntoCycle == 0 && _partsOnTool >= ToolLifeParts)
        {
            ToolWear = 0.0;
            _partsOnTool = 0;
        }

        // chip-load ripple: a smooth wave, not random jitter
        double ripple = Math.Sin(_clockSeconds * 1.7 + _rippleOffset);

        switch (Phase)
        {
            case CuttingPhase.AirCut:
                SpindleSpeedRpm = 10000;
                Load = 11.0 + ripple * 0.5;
                Vibration = 0.45;
                break;

            case CuttingPhase.Roughing:
                // wear shows up late and fast: barely there on a fresh tool, past the warning line on a worn one
                double wearCurve = Math.Pow(ToolWear, 3);
                SpindleSpeedRpm = 6500;
                Load = 68.0 + wearCurve * 12.0 + ripple * 2.5;
                Vibration = 2.1 + wearCurve * 2.8 + ripple * 0.05;
                break;

            case CuttingPhase.Finishing:
                SpindleSpeedRpm = 12000;
                Load = 24.0 + ripple * 1.0;
                Vibration = 0.85 + ToolWear * 0.4;
                break;

            default:
                // tool change: spindle stopped
                StopSpindle();
                break;
        }
    }

    /// <summary>
    /// Which phase a given second of the cycle falls in.
    /// </summary>
    public CuttingPhase PhaseAt(int secondsIntoCycle)
    {
        int airCutStart = ToolChangeSeconds;
        int roughingStart = airCutStart + AirCutSeconds;
        int finishingStart = roughingStart + CurrentRoughingSeconds;

        if (secondsIntoCycle < airCutStart)
        {
            return CuttingPhase.ToolChange;
        }

        if (secondsIntoCycle < roughingStart)
        {
            return CuttingPhase.AirCut;
        }

        return secondsIntoCycle < finishingStart ? CuttingPhase.Roughing : CuttingPhase.Finishing;
    }

    /// <summary>
    /// Spindle bearings heat up over a few minutes of cutting and take longer than that to cool back down.
    /// </summary>
    private void ApplyHeat()
    {
        double target = Phase switch
        {
            CuttingPhase.AirCut => 31.0,
            CuttingPhase.Roughing => 51.0 + Math.Pow(ToolWear, 3) * 4.0,
            CuttingPhase.Finishing => 44.0,
            _ => AmbientTemperatureCelsius
        };

        double timeConstant = target > Temperature ? HeatUpSeconds : CoolDownSeconds;
        Temperature += (target - Temperature) * (1.0 - Math.Exp(-1.0 / timeConstant));
    }

    private void StopSpindle()
    {
        SpindleSpeedRpm = 0;
        Load = 0.0;
        Vibration = 0.0;
    }
}

using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   SIMULATED MACHINE
   One fake machine that acts like a real one: runs, idles, goes down, cools off
   ========================================================== */

/// <summary>
/// Holds one fake machine's gauges between ticks and moves them the way a real spindle would.
/// Status gets decided FIRST, then the gauges follow it, so a Down packet never shows running numbers.
/// </summary>
public class SimulatedMachine
{
    // -------- how a shop floor actually behaves --------
    public const double AmbientTemperatureCelsius = 24.0;
    public const double RunningTemperatureCelsius = 55.0;
    public const double IdleTemperatureCelsius = 32.0;

    // a stopped spindle sheds heat slow, way slower than it builds it while cutting
    public const double CoolDownRate = 0.06;

    // once it's down it stays down a few ticks, nobody fixes a crash in 10 seconds
    public const int MinimumDownTicks = 4;
    public const int MaximumDownTicks = 10;

    public MachineStatus Status { get; private set; } = MachineStatus.Running;
    public double Temperature { get; private set; } = 40.0;
    public double Load { get; private set; } = 40.0;
    public double Vibration { get; private set; } = 1.5;
    public int SpindleSpeedRpm { get; private set; }
    public int DownTicksLeft { get; private set; }

    /// <summary>
    /// Puts the machine straight into a breakdown. The simulator calls this on a spike, tests call it directly.
    /// </summary>
    public void BreakDown(Random random)
    {
        Status = MachineStatus.Down;
        DownTicksLeft = random.Next(MinimumDownTicks, MaximumDownTicks + 1);
        StopSpindle();
    }

    /// <summary>
    /// Moves the machine one tick forward. spikeChance is the odds of a hot, loaded, shaky or broken tick.
    /// </summary>
    public void Advance(Random random, double spikeChance)
    {
        UpdateStatus(random, spikeChance);

        switch (Status)
        {
            case MachineStatus.Down:
                // spindle's stopped: no load, no vibration, no rpm. temp is the only thing still coming down
                StopSpindle();
                Temperature += (AmbientTemperatureCelsius - Temperature) * CoolDownRate;
                break;

            case MachineStatus.Idle:
                // powered up but not cutting, so load and shake sit near zero
                SpindleSpeedRpm = 0;
                Temperature += (IdleTemperatureCelsius - Temperature) * 0.1 + Noise(random, 1.0);
                Load = Math.Max(0.0, Noise(random, 4.0) + 1.0);
                Vibration = Math.Max(0.0, 0.1 + Noise(random, 0.2));
                break;

            default:
                SpindleSpeedRpm = random.Next(6000, 12000);
                Temperature += (RunningTemperatureCelsius - Temperature) * 0.2 + Noise(random, 2.0);
                Load += (60.0 - Load) * 0.3 + Noise(random, 6.0);
                Vibration += (2.2 - Vibration) * 0.3 + Noise(random, 0.4);
                ApplyRunningSpike(random, spikeChance);
                break;
        }

        Temperature = Math.Clamp(Temperature, 15.0, 120.0);
        Load = Math.Clamp(Load, 0.0, 140.0);
        Vibration = Math.Clamp(Vibration, 0.0, 20.0);
    }

    /// <summary>
    /// Turns the current gauges into the same packet a real machine would POST.
    /// </summary>
    public ReadingPayload ToPayload(string machineId) => new ReadingPayload
    {
        MachineId = machineId,
        SpindleTemperatureCelsius = Math.Round(Temperature, 1),
        SpindleLoadPercent = Math.Round(Load, 1),
        VibrationMillimetersPerSecond = Math.Round(Vibration, 2),
        SpindleSpeedRpm = SpindleSpeedRpm,
        Status = Status.ToString()
    };

    /* -------------------- the moving parts -------------------- */

    private void UpdateStatus(Random random, double spikeChance)
    {
        if (Status == MachineStatus.Down)
        {
            DownTicksLeft--;
            if (DownTicksLeft <= 0)
            {
                // back up after the fix, but it starts out idle, not cutting
                Status = MachineStatus.Idle;
            }
            return;
        }

        // rare breakdown, only out of a running machine
        if (Status == MachineStatus.Running && random.NextDouble() < spikeChance / 4.0)
        {
            BreakDown(random);
            return;
        }

        // every so often an operator starts or finishes a job
        if (random.NextDouble() < 0.05)
        {
            Status = Status == MachineStatus.Running ? MachineStatus.Idle : MachineStatus.Running;
        }
    }

    private void ApplyRunningSpike(Random random, double spikeChance)
    {
        if (random.NextDouble() >= spikeChance)
        {
            return;
        }

        int spikeKind = random.Next(0, 3);
        switch (spikeKind)
        {
            case 0: Temperature += random.Next(18, 35); break;
            case 1: Load += random.Next(25, 45); break;
            default: Vibration += 3.0 + random.NextDouble() * 4.0; break;
        }
    }

    private void StopSpindle()
    {
        Load = 0.0;
        Vibration = 0.0;
        SpindleSpeedRpm = 0;
    }

    private static double Noise(Random random, double spread) => (random.NextDouble() - 0.5) * spread;
}

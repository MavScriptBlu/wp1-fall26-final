using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Services;
using ShopFloorTelemetry.Tests.Fakes;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   SIMULATED MACHINE TESTS
   Proves the fake machines act like real spindles in a real cycle
   ========================================================== */

/// <summary>
/// Breakdowns and idle time are switched off unless a test wants them, and Random is seeded,
/// so every run walks the exact same path.
/// </summary>
public class SimulatedMachineTests
{
    private static SimulatedMachine SteadyMachine(int seed = 1) =>
        new SimulatedMachine(new Random(seed), startSecondsIntoCycle: 0, breakdownChancePerPart: 0.0, idleChancePerPart: 0.0);

    private static int FullCycleSeconds => SimulatedMachine.ToolChangeSeconds + SimulatedMachine.IdealCuttingSecondsPerPart;

    [Fact]
    public void Phases_RunInOrder_WithRpmLoadAndVibrationSteppingTogether()
    {
        SimulatedMachine machine = SteadyMachine();
        List<CuttingPhase> phasesSeen = new List<CuttingPhase> { machine.Phase };

        for (int second = 0; second < FullCycleSeconds - 1; second++)
        {
            machine.StepOneSecond();
            if (phasesSeen.Last() != machine.Phase)
            {
                phasesSeen.Add(machine.Phase);
            }

            switch (machine.Phase)
            {
                case CuttingPhase.ToolChange:
                    Assert.Equal(0, machine.SpindleSpeedRpm);
                    Assert.Equal(0.0, machine.Load);
                    Assert.Equal(0.0, machine.Vibration);
                    break;
                case CuttingPhase.AirCut:
                    Assert.Equal(10000, machine.SpindleSpeedRpm);
                    Assert.InRange(machine.Load, 9.0, 13.0);
                    break;
                case CuttingPhase.Roughing:
                    Assert.Equal(6500, machine.SpindleSpeedRpm);
                    Assert.InRange(machine.Load, 60.0, 85.0);
                    Assert.InRange(machine.Vibration, 1.9, 4.5);
                    break;
                case CuttingPhase.Finishing:
                    Assert.Equal(12000, machine.SpindleSpeedRpm);
                    Assert.InRange(machine.Load, 20.0, 28.0);
                    break;
            }
        }

        Assert.Equal(new List<CuttingPhase> { CuttingPhase.ToolChange, CuttingPhase.AirCut, CuttingPhase.Roughing, CuttingPhase.Finishing }, phasesSeen);
    }

    [Fact]
    public void OneFullCycle_CountsOnePartAndOnlyCountsSpindleOnTime()
    {
        SimulatedMachine machine = SteadyMachine();

        for (int second = 0; second < FullCycleSeconds; second++)
        {
            machine.StepOneSecond();
        }

        Assert.Equal(1, machine.PartCount);
        // tool change has the spindle off, so cutting time is the cycle minus the tool change
        Assert.InRange(machine.CuttingSeconds, SimulatedMachine.IdealCuttingSecondsPerPart - 2, SimulatedMachine.IdealCuttingSecondsPerPart + 1);
    }

    [Fact]
    public void ToolWear_PushesRoughingVibrationPastTheWarningLineBeforeTheToolGetsSwapped()
    {
        SimulatedMachine machine = SteadyMachine();
        double highestVibration = 0.0;

        // run through one whole tool life (a little extra for the slowed-down roughing at the end)
        int secondsToRun = (int)(FullCycleSeconds * SimulatedMachine.ToolLifeParts * 1.2);
        for (int second = 0; second < secondsToRun; second++)
        {
            machine.StepOneSecond();
            highestVibration = Math.Max(highestVibration, machine.Vibration);
        }

        Assert.True(highestVibration >= 4.5, $"vibration topped out at {highestVibration}");
        Assert.True(highestVibration < 7.1, "a worn tool should warn, not go critical on its own");
    }

    [Fact]
    public void FreshTool_GoesInAfterToolLifeParts_AndVibrationDropsBack()
    {
        SimulatedMachine machine = SteadyMachine();
        double wearJustBeforeSwap = 0.0;

        // the part finishing and the next tool change starting land on the same second, so the swap shows right away
        while (machine.PartCount < SimulatedMachine.ToolLifeParts)
        {
            wearJustBeforeSwap = machine.ToolWear;
            machine.StepOneSecond();
        }

        Assert.True(wearJustBeforeSwap > 0.9, $"wear only got to {wearJustBeforeSwap}");
        Assert.True(machine.ToolWear < 0.01);
        Assert.Equal(0, machine.PartsOnTool);
        Assert.Equal(CuttingPhase.ToolChange, machine.Phase);
    }

    [Fact]
    public void WornTool_RoughsSlower()
    {
        SimulatedMachine machine = SteadyMachine();
        int freshCycle = machine.CurrentCycleSeconds;

        while (machine.ToolWear < SimulatedMachine.SlowdownWearLevel)
        {
            machine.StepOneSecond();
        }

        Assert.True(machine.CurrentCycleSeconds > freshCycle);
    }

    [Fact]
    public void Temperature_NeverJumpsMoreThanAFewTenthsASecond()
    {
        SimulatedMachine machine = new SimulatedMachine(new Random(9), 0, breakdownChancePerPart: 0.2, idleChancePerPart: 0.2);
        double previous = machine.Temperature;

        for (int second = 0; second < 7200; second++)
        {
            machine.StepOneSecond();
            Assert.True(Math.Abs(machine.Temperature - previous) < 0.3, $"temp jumped {previous} to {machine.Temperature}");
            Assert.InRange(machine.Temperature, SimulatedMachine.AmbientTemperatureCelsius - 0.01, 60.0);
            previous = machine.Temperature;
        }
    }

    [Fact]
    public void Down_SpindleStopsCoolsSlowAndComesBackAtAToolChangeWithAFreshTool()
    {
        SimulatedMachine machine = SteadyMachine();
        for (int second = 0; second < 300; second++)
        {
            machine.StepOneSecond();
        }

        machine.BreakDown();
        double previousTemperature = machine.Temperature;
        int downSeconds = 0;

        while (machine.Status == MachineStatus.Down)
        {
            Assert.Equal(0, machine.SpindleSpeedRpm);
            Assert.Equal(0.0, machine.Load);
            Assert.Equal(0.0, machine.Vibration);
            Assert.Equal(CuttingPhase.None, machine.Phase);
            machine.StepOneSecond();
            Assert.True(machine.Temperature <= previousTemperature);
            previousTemperature = machine.Temperature;
            downSeconds++;
        }

        Assert.InRange(downSeconds, SimulatedMachine.MinimumStopSeconds, SimulatedMachine.MaximumStopSeconds);
        Assert.Equal(MachineStatus.Running, machine.Status);
        Assert.Equal(CuttingPhase.ToolChange, machine.Phase);
        Assert.Equal(0.0, machine.ToolWear);
    }

    [Fact]
    public void IdleAndDown_NeverCountCuttingTime()
    {
        SimulatedMachine machine = new SimulatedMachine(new Random(4), 0, breakdownChancePerPart: 0.3, idleChancePerPart: 0.3);

        for (int second = 0; second < 5000; second++)
        {
            long cuttingBefore = machine.CuttingSeconds;
            machine.StepOneSecond();
            if (machine.Status != MachineStatus.Running)
            {
                Assert.Equal(cuttingBefore, machine.CuttingSeconds);
                Assert.Equal(0, machine.SpindleSpeedRpm);
            }
        }
    }

    [Fact]
    public void AdvanceTo_FirstCallStartsTheClock_ThenCatchesUpByElapsedSeconds()
    {
        SimulatedMachine machine = SteadyMachine();
        FixedTimeProvider clock = new FixedTimeProvider(TestData.FrozenNow);

        machine.AdvanceTo(clock.GetUtcNow());
        Assert.Equal(0, machine.SecondsIntoCycle);

        clock.Advance(TimeSpan.FromSeconds(20));
        machine.AdvanceTo(clock.GetUtcNow());
        Assert.Equal(20, machine.SecondsIntoCycle);
        Assert.Equal(CuttingPhase.AirCut, machine.Phase);
    }

    [Fact]
    public void Scrap_NeverOutnumbersParts()
    {
        SimulatedMachine machine = new SimulatedMachine(new Random(12), 0, 0.05, 0.05);

        for (int second = 0; second < 20000; second++)
        {
            machine.StepOneSecond();
            Assert.True(machine.ScrapCount <= machine.PartCount);
        }
    }
}

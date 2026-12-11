using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   SIMULATED MACHINE TESTS
   Makes sure the fake data acts like a real spindle
   ========================================================== */

/// <summary>
/// A down machine reads zero load, zero vibration and zero rpm, and its spindle cools off slow.
/// Seeded Random so every run takes the same path.
/// </summary>
public class SimulatedMachineTests
{
    [Fact]
    public void Down_EveryTick_ZeroLoadVibrationAndRpm()
    {
        Random random = new Random(42);
        SimulatedMachine machine = new SimulatedMachine();
        machine.BreakDown(random);

        while (machine.Status == MachineStatus.Down)
        {
            ReadingPayload payload = machine.ToPayload("haas-vf2-01");
            Assert.Equal(0.0, payload.SpindleLoadPercent);
            Assert.Equal(0.0, payload.VibrationMillimetersPerSecond);
            Assert.Equal(0, payload.SpindleSpeedRpm);
            machine.Advance(random, spikeChance: 1.0);
        }
    }

    [Fact]
    public void Down_SpindleTemperatureOnlyCoolsAndStaysAboveAmbient()
    {
        Random random = new Random(7);
        SimulatedMachine machine = new SimulatedMachine();
        for (int tick = 0; tick < 10; tick++)
        {
            machine.Advance(random, spikeChance: 0.0);
        }
        machine.BreakDown(random);
        double previousTemperature = machine.Temperature;

        machine.Advance(random, spikeChance: 1.0);
        while (machine.Status == MachineStatus.Down)
        {
            Assert.True(machine.Temperature < previousTemperature);
            Assert.True(machine.Temperature > SimulatedMachine.AmbientTemperatureCelsius);
            previousTemperature = machine.Temperature;
            machine.Advance(random, spikeChance: 1.0);
        }
    }

    [Fact]
    public void Down_StaysDownAtLeastTheMinimumThenComesBackIdle()
    {
        Random random = new Random(3);
        SimulatedMachine machine = new SimulatedMachine();
        machine.BreakDown(random);
        int downTicks = 0;

        while (machine.Status == MachineStatus.Down)
        {
            machine.Advance(random, spikeChance: 1.0);
            downTicks++;
            Assert.True(downTicks <= SimulatedMachine.MaximumDownTicks);
        }

        Assert.True(downTicks >= SimulatedMachine.MinimumDownTicks);
        Assert.Equal(MachineStatus.Idle, machine.Status);
    }

    [Fact]
    public void Idle_EveryTick_FlatZeroLoadVibrationAndRpm()
    {
        Random random = new Random(5);
        SimulatedMachine machine = new SimulatedMachine();
        int idleTicksChecked = 0;

        for (int tick = 0; tick < 1000; tick++)
        {
            machine.Advance(random, spikeChance: 0.1);
            if (machine.Status != MachineStatus.Idle)
            {
                continue;
            }

            ReadingPayload payload = machine.ToPayload("haas-st20-01");
            Assert.Equal(0.0, payload.SpindleLoadPercent);
            Assert.Equal(0.0, payload.VibrationMillimetersPerSecond);
            Assert.Equal(0, payload.SpindleSpeedRpm);
            idleTicksChecked++;
        }

        // make sure the loop actually hit idle time, otherwise this test proves nothing
        Assert.True(idleTicksChecked > 0);
    }

    [Fact]
    public void BackFromDown_ComesBackIdleWithNothingTurning()
    {
        Random random = new Random(11);
        SimulatedMachine machine = new SimulatedMachine();
        machine.BreakDown(random);
        while (machine.Status == MachineStatus.Down)
        {
            machine.Advance(random, spikeChance: 0.0);
        }

        // first tick back is idle; check it before any job starts
        ReadingPayload payload = machine.ToPayload("haas-vf2-01");
        Assert.Equal("Idle", payload.Status);
        Assert.Equal(0, payload.SpindleSpeedRpm);
        Assert.Equal(0.0, payload.SpindleLoadPercent);
    }

    [Fact]
    public void Running_AlwaysHasRpmAndEveryPacketPassesTheParser()
    {
        Random random = new Random(21);
        SimulatedMachine machine = new SimulatedMachine();
        PayloadParser parser = new PayloadParser(new Fakes.FixedTimeProvider(TestData.FrozenNow));

        for (int tick = 0; tick < 500; tick++)
        {
            machine.Advance(random, spikeChance: 0.3);
            ReadingPayload payload = machine.ToPayload("haas-vf2-01");
            if (payload.Status == "Running")
            {
                Assert.True(payload.SpindleSpeedRpm > 0);
            }
            Assert.True(parser.Parse(payload).IsValid);
        }
    }
}

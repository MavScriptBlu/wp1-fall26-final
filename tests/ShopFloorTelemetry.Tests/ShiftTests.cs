using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Options;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   SHIFT TESTS
   First, second and third shift, plus the counters that reset at each changeover
   ========================================================== */

/// <summary>
/// Shifts start at 6 AM, 2 PM and 10 PM shop time (Central). December is CST, so UTC is shop time plus 6 hours.
/// </summary>
public class ShiftTests
{
    private static readonly ShiftCalendar Calendar = new ShiftCalendar(Options.Create(new ShiftOptions()));

    private static DateTimeOffset ShopTime(int day, int hour, int minute = 0) =>
        new DateTimeOffset(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(-6));

    [Theory]
    [InlineData(7, 6, 0, 7, 6)]
    [InlineData(7, 9, 30, 7, 6)]
    [InlineData(7, 13, 59, 7, 6)]
    [InlineData(7, 14, 0, 7, 14)]
    [InlineData(7, 21, 45, 7, 14)]
    [InlineData(7, 22, 0, 7, 22)]
    [InlineData(8, 3, 0, 7, 22)]
    [InlineData(8, 5, 59, 7, 22)]
    public void GetShiftStart_PicksTheShiftThatIsOnTheClock(int day, int hour, int minute, int expectedDay, int expectedHour)
    {
        DateTimeOffset start = Calendar.GetShiftStart(ShopTime(day, hour, minute).ToUniversalTime());

        Assert.Equal(ShopTime(expectedDay, expectedHour).ToUniversalTime(), start);
    }

    [Fact]
    public void Track_FirstLookMidShift_CountsFromNowNotFromTheShiftStart()
    {
        ShiftCounterTracker tracker = new ShiftCounterTracker(Calendar);
        DateTimeOffset firstLook = ShopTime(7, 9).ToUniversalTime();

        ShiftCounters first = tracker.Track("haas-vf2-01", firstLook, 500, 10, 90000);
        ShiftCounters later = tracker.Track("haas-vf2-01", firstLook.AddMinutes(10), 503, 10, 90500);

        Assert.Equal(0, first.PartCount);
        Assert.Equal(0.0, first.PlannedSeconds);
        Assert.Equal(3, later.PartCount);
        Assert.Equal(0, later.ScrapCount);
        Assert.Equal(500.0, later.CuttingSeconds);
        Assert.Equal(600.0, later.PlannedSeconds);
    }

    [Fact]
    public void Track_ShiftChangeover_ResetsAndCountsFromTheChangeover()
    {
        ShiftCounterTracker tracker = new ShiftCounterTracker(Calendar);
        tracker.Track("haas-vf2-01", ShopTime(7, 13, 50).ToUniversalTime(), 100, 2, 20000);

        // 5 minutes into second shift, 2 more parts since the last look
        ShiftCounters afterChange = tracker.Track("haas-vf2-01", ShopTime(7, 14, 5).ToUniversalTime(), 102, 2, 20400);

        Assert.Equal(0, afterChange.PartCount);
        Assert.Equal(300.0, afterChange.PlannedSeconds);
        Assert.Equal(0.0, afterChange.CuttingSeconds);
    }

    [Fact]
    public void Track_ControlCountersReset_StartsOverInsteadOfGoingNegative()
    {
        ShiftCounterTracker tracker = new ShiftCounterTracker(Calendar);
        DateTimeOffset now = ShopTime(7, 9).ToUniversalTime();
        tracker.Track("haas-vf2-01", now, 500, 10, 90000);

        ShiftCounters afterReset = tracker.Track("haas-vf2-01", now.AddMinutes(5), 2, 0, 300);

        Assert.Equal(0, afterReset.PartCount);
        Assert.Equal(0.0, afterReset.PlannedSeconds);
    }

    [Fact]
    public void Track_CuttingNeverOutrunsPlannedTime()
    {
        ShiftCounterTracker tracker = new ShiftCounterTracker(Calendar);
        DateTimeOffset now = ShopTime(7, 9).ToUniversalTime();
        tracker.Track("haas-vf2-01", now, 0, 0, 0);

        ShiftCounters counters = tracker.Track("haas-vf2-01", now.AddSeconds(60), 0, 0, 75);

        Assert.Equal(60.0, counters.CuttingSeconds);
    }

    [Fact]
    public void Track_EachMachineKeepsItsOwnBaseline()
    {
        ShiftCounterTracker tracker = new ShiftCounterTracker(Calendar);
        DateTimeOffset now = ShopTime(7, 9).ToUniversalTime();
        tracker.Track("haas-vf2-01", now, 10, 0, 1000);
        tracker.Track("haas-st20-01", now, 50, 0, 5000);

        ShiftCounters mill = tracker.Track("haas-vf2-01", now.AddMinutes(5), 11, 0, 1150);
        ShiftCounters lathe = tracker.Track("haas-st20-01", now.AddMinutes(5), 54, 1, 5280);

        Assert.Equal(1, mill.PartCount);
        Assert.Equal(4, lathe.PartCount);
        Assert.Equal(1, lathe.ScrapCount);
    }
}

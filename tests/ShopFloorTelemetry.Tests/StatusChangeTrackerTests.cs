using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   STATUS CHANGE TRACKER TESTS
   "Down 14 min" only works if the clock restarts at the right moment
   ========================================================== */

/// <summary>
/// Feeds readings in like the ingest line does and checks when each status started.
/// </summary>
public class StatusChangeTrackerTests
{
    private readonly StatusChangeTracker _tracker = new StatusChangeTracker();

    private static readonly DateTimeOffset Start = TestData.FrozenNow;

    [Fact]
    public void GetStatusSince_NeverSeen_ReturnsNull()
    {
        Assert.Null(_tracker.GetStatusSince("haas-vf2-01", MachineStatus.Down));
    }

    [Fact]
    public void Track_SameStatusOverAndOver_KeepsTheFirstTime()
    {
        _tracker.Track("haas-vf2-01", MachineStatus.Running, Start);
        _tracker.Track("haas-vf2-01", MachineStatus.Running, Start.AddSeconds(10));
        _tracker.Track("haas-vf2-01", MachineStatus.Running, Start.AddSeconds(20));

        Assert.Equal(Start, _tracker.GetStatusSince("haas-vf2-01", MachineStatus.Running));
    }

    [Fact]
    public void Track_StatusChanges_RestartsTheClockAtTheChange()
    {
        _tracker.Track("haas-vf2-01", MachineStatus.Running, Start);
        _tracker.Track("haas-vf2-01", MachineStatus.Down, Start.AddMinutes(5));
        _tracker.Track("haas-vf2-01", MachineStatus.Down, Start.AddMinutes(9));

        Assert.Equal(Start.AddMinutes(5), _tracker.GetStatusSince("haas-vf2-01", MachineStatus.Down));
    }

    [Fact]
    public void GetStatusSince_AskingForADifferentStatus_ReturnsNull()
    {
        _tracker.Track("haas-vf2-01", MachineStatus.Idle, Start);

        Assert.Null(_tracker.GetStatusSince("haas-vf2-01", MachineStatus.Down));
    }

    [Fact]
    public void Track_LatePacket_CannotRewriteHistory()
    {
        _tracker.Track("haas-vf2-01", MachineStatus.Down, Start.AddMinutes(5));
        _tracker.Track("haas-vf2-01", MachineStatus.Running, Start.AddMinutes(2));

        Assert.Equal(Start.AddMinutes(5), _tracker.GetStatusSince("haas-vf2-01", MachineStatus.Down));
    }

    [Fact]
    public void Track_EachMachineKeepsItsOwnClock()
    {
        _tracker.Track("haas-vf2-01", MachineStatus.Down, Start);
        _tracker.Track("haas-st20-01", MachineStatus.Down, Start.AddMinutes(3));

        Assert.Equal(Start, _tracker.GetStatusSince("haas-vf2-01", MachineStatus.Down));
        Assert.Equal(Start.AddMinutes(3), _tracker.GetStatusSince("haas-st20-01", MachineStatus.Down));
    }
}

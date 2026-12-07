using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   TEST DATA
   One happy packet that each test tweaks to break on purpose
   ========================================================== */

/// <summary>
/// Shared builders so every test starts from the same known good packet.
/// </summary>
public static class TestData
{
    public static readonly DateTimeOffset FrozenNow = new DateTimeOffset(2026, 12, 7, 14, 0, 0, TimeSpan.Zero);

    public static ReadingPayload GoodPayload(string machineId = "haas-vf2-01") => new ReadingPayload
    {
        MachineId = machineId,
        SpindleTemperatureCelsius = 50.0,
        SpindleLoadPercent = 40.0,
        VibrationMillimetersPerSecond = 1.5,
        SpindleSpeedRpm = 8000,
        Status = "Running"
    };

    public static Machine TestMachine(string machineId = "haas-vf2-01") => new Machine
    {
        MachineId = machineId,
        DisplayName = "Haas VF-2",
        MachineType = "3-Axis Vertical Mill",
        Location = "Cell A"
    };

    public static MachineReading Reading(double temperature = 50.0, double load = 40.0, double vibration = 1.5, MachineStatus status = MachineStatus.Running) => new MachineReading
    {
        MachineId = "haas-vf2-01",
        ReadingId = "test",
        SpindleTemperatureCelsius = temperature,
        SpindleLoadPercent = load,
        VibrationMillimetersPerSecond = vibration,
        SpindleSpeedRpm = 8000,
        Status = status,
        RecordedAtUtc = FrozenNow
    };
}

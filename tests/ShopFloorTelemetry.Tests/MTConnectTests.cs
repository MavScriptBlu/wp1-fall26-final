using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.MTConnect;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   MTCONNECT TESTS
   The fake agent's XML, the parser that reads it, and the mappers in between
   ========================================================== */

/// <summary>
/// The sample document here is shaped like a real Haas agent's /current response,
/// with the vibration and cycle phase add-ons this app layers on.
/// </summary>
public class MTConnectTests
{
    private const string SampleDocument = """
        <?xml version="1.0" encoding="UTF-8"?>
        <MTConnectStreams xmlns="urn:mtconnect.org:MTConnectStreams:2.0">
          <Header creationTime="2026-12-07T14:00:00Z" sender="test" instanceId="1" version="2.0" />
          <Streams>
            <DeviceStream name="haas-vf2-01" uuid="haas-vf2-01">
              <ComponentStream component="Controller" componentId="ctrl">
                <Events>
                  <Execution dataItemId="exec" timestamp="2026-12-07T14:00:00Z">ACTIVE</Execution>
                  <PartCount dataItemId="pc_all" subType="ALL" timestamp="2026-12-07T14:00:00Z">12</PartCount>
                  <PartCount dataItemId="pc_bad" subType="BAD" timestamp="2026-12-07T14:00:00Z">1</PartCount>
                  <ProcessState dataItemId="phase" name="cycle_phase" timestamp="2026-12-07T14:00:00Z">Roughing</ProcessState>
                </Events>
                <Samples>
                  <AccumulatedTime dataItemId="cut" name="cutting_time" timestamp="2026-12-07T14:00:00Z">1980</AccumulatedTime>
                </Samples>
                <Condition>
                  <Normal dataItemId="system" type="SYSTEM" timestamp="2026-12-07T14:00:00Z" />
                </Condition>
              </ComponentStream>
              <ComponentStream component="Rotary" componentId="spindle">
                <Samples>
                  <RotaryVelocity dataItemId="rpm" timestamp="2026-12-07T14:00:00Z">6500</RotaryVelocity>
                  <Load dataItemId="load" timestamp="2026-12-07T14:00:00Z">71.4</Load>
                  <Temperature dataItemId="temp" name="spindle_temperature" timestamp="2026-12-07T14:00:00Z">48.2</Temperature>
                  <Displacement dataItemId="vib" name="spindle_vibration" timestamp="2026-12-07T14:00:00Z">2.6</Displacement>
                </Samples>
              </ComponentStream>
            </DeviceStream>
            <DeviceStream name="haas-st20-01" uuid="haas-st20-01">
              <ComponentStream component="Controller" componentId="ctrl2">
                <Events>
                  <Execution dataItemId="exec2" timestamp="2026-12-07T14:00:00Z">UNAVAILABLE</Execution>
                </Events>
                <Samples>
                  <RotaryVelocity dataItemId="rpm2" timestamp="2026-12-07T14:00:00Z">UNAVAILABLE</RotaryVelocity>
                </Samples>
              </ComponentStream>
            </DeviceStream>
          </Streams>
        </MTConnectStreams>
        """;

    /* -------------------- parser -------------------- */

    [Fact]
    public void Parse_SampleDocument_ReadsEveryValueOffTheRunningMachine()
    {
        MTConnectParseResult result = MTConnectStreamParser.Parse(SampleDocument);

        Assert.Empty(result.Errors);
        Assert.Equal(2, result.Devices.Count);

        MTConnectDeviceSnapshot mill = result.Devices[0];
        Assert.Equal("haas-vf2-01", mill.MachineId);
        Assert.Equal("ACTIVE", mill.Execution);
        Assert.False(mill.HasFault);
        Assert.Equal("Roughing", mill.Phase);
        Assert.Equal(6500, mill.SpindleSpeedRpm);
        Assert.Equal(71.4, mill.SpindleLoadPercent);
        Assert.Equal(48.2, mill.SpindleTemperatureCelsius);
        Assert.Equal(2.6, mill.VibrationMillimetersPerSecond);
        Assert.Equal(12, mill.PartCountAll);
        Assert.Equal(1, mill.PartCountBad);
        Assert.Equal(1980, mill.CuttingTimeSeconds);
        Assert.Equal(TestData.FrozenNow, mill.TimestampUtc);
    }

    [Fact]
    public void Parse_UnavailableValues_ComeBackAsMissingNotZero()
    {
        MTConnectParseResult result = MTConnectStreamParser.Parse(SampleDocument);

        MTConnectDeviceSnapshot lathe = result.Devices[1];
        Assert.Equal("UNAVAILABLE", lathe.Execution);
        Assert.Null(lathe.SpindleSpeedRpm);
        Assert.Null(lathe.SpindleLoadPercent);
        Assert.Null(lathe.PartCountAll);
    }

    [Fact]
    public void Parse_ActiveFaultCondition_SetsHasFault()
    {
        string withFault = SampleDocument.Replace(
            """<Normal dataItemId="system" type="SYSTEM" timestamp="2026-12-07T14:00:00Z" />""",
            """<Fault dataItemId="system" type="SYSTEM" timestamp="2026-12-07T14:00:00Z">Spindle overload</Fault>""");

        MTConnectParseResult result = MTConnectStreamParser.Parse(withFault);

        Assert.True(result.Devices[0].HasFault);
    }

    [Theory]
    [InlineData(null, "empty")]
    [InlineData("   ", "empty")]
    [InlineData("<not xml", "valid XML")]
    [InlineData("<Something />", "MTConnectStreams")]
    [InlineData("<MTConnectStreams><Streams /></MTConnectStreams>", "no devices")]
    public void Parse_JunkResponses_GiveOneClearErrorAndNoDevices(string? xml, string expectedText)
    {
        MTConnectParseResult result = MTConnectStreamParser.Parse(xml);

        Assert.Empty(result.Devices);
        Assert.Contains(result.Errors, error => error.Contains(expectedText, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Parse_DeviceWithNoName_IsSkippedAndTheRestStillLoad()
    {
        string noName = SampleDocument.Replace("""<DeviceStream name="haas-st20-01" uuid="haas-st20-01">""", """<DeviceStream uuid="mystery">""");

        MTConnectParseResult result = MTConnectStreamParser.Parse(noName);

        Assert.Single(result.Devices);
        Assert.Contains(result.Errors, error => error.Contains("no name"));
    }

    [Fact]
    public void Parse_DocumentWithADtd_IsRefused()
    {
        string withDtd = """<?xml version="1.0"?><!DOCTYPE foo [<!ENTITY boom "boom">]><MTConnectStreams><Streams /></MTConnectStreams>""";

        MTConnectParseResult result = MTConnectStreamParser.Parse(withDtd);

        Assert.Empty(result.Devices);
        Assert.Contains(result.Errors, error => error.Contains("valid XML"));
    }

    /* -------------------- writer and parser together -------------------- */

    [Fact]
    public void WriteThenParse_RoundTripsEveryValue()
    {
        MTConnectDeviceSnapshot original = new MTConnectDeviceSnapshot
        {
            MachineId = "haas-umc750-01",
            Execution = "ACTIVE",
            Phase = "Finishing",
            SpindleSpeedRpm = 12000,
            SpindleLoadPercent = 24.3,
            SpindleTemperatureCelsius = 43.9,
            VibrationMillimetersPerSecond = 0.91,
            PartCountAll = 33,
            PartCountBad = 2,
            CuttingTimeSeconds = 5440,
            TimestampUtc = TestData.FrozenNow
        };

        string xml = MTConnectDocumentWriter.Write(new List<MTConnectDeviceSnapshot> { original }, TestData.FrozenNow);
        MTConnectParseResult result = MTConnectStreamParser.Parse(xml);

        Assert.Empty(result.Errors);
        MTConnectDeviceSnapshot parsed = Assert.Single(result.Devices);
        Assert.Equal(original.MachineId, parsed.MachineId);
        Assert.Equal(original.Execution, parsed.Execution);
        Assert.Equal(original.Phase, parsed.Phase);
        Assert.Equal(original.SpindleSpeedRpm, parsed.SpindleSpeedRpm);
        Assert.Equal(original.SpindleLoadPercent, parsed.SpindleLoadPercent);
        Assert.Equal(original.SpindleTemperatureCelsius, parsed.SpindleTemperatureCelsius);
        Assert.Equal(original.VibrationMillimetersPerSecond, parsed.VibrationMillimetersPerSecond);
        Assert.Equal(original.PartCountAll, parsed.PartCountAll);
        Assert.Equal(original.PartCountBad, parsed.PartCountBad);
        Assert.Equal(original.CuttingTimeSeconds, parsed.CuttingTimeSeconds);
        Assert.False(parsed.HasFault);
    }

    [Fact]
    public void WriteThenParse_DownMachine_ComesBackWithAFault()
    {
        MTConnectDeviceSnapshot down = new MTConnectDeviceSnapshot { MachineId = "haas-vf2-01", Execution = "STOPPED", HasFault = true };

        string xml = MTConnectDocumentWriter.Write(new List<MTConnectDeviceSnapshot> { down }, TestData.FrozenNow);
        MTConnectDeviceSnapshot parsed = Assert.Single(MTConnectStreamParser.Parse(xml).Devices);

        Assert.True(parsed.HasFault);
        Assert.Equal(MachineStatus.Down, MTConnectStatusMapper.ToStatus(parsed.Execution, parsed.HasFault));
    }

    /* -------------------- status mapper -------------------- */

    [Theory]
    [InlineData("ACTIVE", false, MachineStatus.Running)]
    [InlineData("active", false, MachineStatus.Running)]
    [InlineData("READY", false, MachineStatus.Idle)]
    [InlineData("FEED_HOLD", false, MachineStatus.Idle)]
    [InlineData("PROGRAM_COMPLETED", false, MachineStatus.Idle)]
    [InlineData("UNAVAILABLE", false, MachineStatus.Idle)]
    [InlineData(null, false, MachineStatus.Idle)]
    [InlineData("STOPPED", false, MachineStatus.Down)]
    [InlineData("INTERRUPTED", false, MachineStatus.Down)]
    [InlineData("ACTIVE", true, MachineStatus.Down)]
    public void ToStatus_MapsMTConnectWordsToStackLightStates(string? execution, bool hasFault, MachineStatus expected)
    {
        Assert.Equal(expected, MTConnectStatusMapper.ToStatus(execution, hasFault));
    }

    [Theory]
    [InlineData(MachineStatus.Running, "ACTIVE")]
    [InlineData(MachineStatus.Idle, "READY")]
    [InlineData(MachineStatus.Down, "STOPPED")]
    public void ToExecution_IsTheReverseOfToStatus(MachineStatus status, string expected)
    {
        Assert.Equal(expected, MTConnectStatusMapper.ToExecution(status));
    }

    /* -------------------- reading mapper -------------------- */

    [Fact]
    public void ToPayload_RunningMachine_CarriesPhaseAndShiftCounters()
    {
        MTConnectDeviceSnapshot snapshot = MTConnectStreamParser.Parse(SampleDocument).Devices[0];
        ShiftCounters counters = new ShiftCounters(5, 1, 812.46, 900.0);

        ReadingPayload payload = MTConnectReadingMapper.ToPayload(snapshot, counters);

        Assert.Equal("haas-vf2-01", payload.MachineId);
        Assert.Equal("Running", payload.Status);
        Assert.Equal("Roughing", payload.Phase);
        Assert.Equal(6500, payload.SpindleSpeedRpm);
        Assert.Equal(5, payload.ShiftPartCount);
        Assert.Equal(1, payload.ShiftScrapCount);
        Assert.Equal(812.5, payload.ShiftCuttingSeconds);
        Assert.Equal(900.0, payload.ShiftPlannedSeconds);
    }

    [Fact]
    public void ToPayload_IdleMachine_DropsThePhaseEvenIfTheAgentSentOne()
    {
        MTConnectDeviceSnapshot snapshot = new MTConnectDeviceSnapshot { MachineId = "haas-vf2-01", Execution = "READY", Phase = "Roughing" };

        ReadingPayload payload = MTConnectReadingMapper.ToPayload(snapshot, null);

        Assert.Equal("Idle", payload.Status);
        Assert.Null(payload.Phase);
        Assert.Null(payload.ShiftPartCount);
    }
}

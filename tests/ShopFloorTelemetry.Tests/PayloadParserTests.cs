using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Services;
using ShopFloorTelemetry.Tests.Fakes;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   PAYLOAD PARSER TESTS
   Proves the bouncer lets good packets in and keeps junk out
   ========================================================== */

/// <summary>
/// Hits the parser with good packets, missing fields, and every edge of every range.
/// </summary>
public class PayloadParserTests
{
    private readonly PayloadParser _parser = new PayloadParser(new FixedTimeProvider(TestData.FrozenNow));

    [Fact]
    public void Parse_GoodPayload_ReturnsReadingWithEveryFieldCopied()
    {
        ParseResult result = _parser.Parse(TestData.GoodPayload());

        Assert.True(result.IsValid);
        MachineReading reading = result.Reading!;
        Assert.Equal("haas-vf2-01", reading.MachineId);
        Assert.Equal(50.0, reading.SpindleTemperatureCelsius);
        Assert.Equal(40.0, reading.SpindleLoadPercent);
        Assert.Equal(1.5, reading.VibrationMillimetersPerSecond);
        Assert.Equal(8000, reading.SpindleSpeedRpm);
        Assert.Equal(MachineStatus.Running, reading.Status);
        Assert.False(string.IsNullOrEmpty(reading.ReadingId));
    }

    [Fact]
    public void Parse_NullPayload_FailsWithOneClearError()
    {
        ParseResult result = _parser.Parse(null);

        Assert.False(result.IsValid);
        Assert.Single(result.Errors);
    }

    [Fact]
    public void Parse_EmptyPayload_ReportsEveryMissingFieldAtOnce()
    {
        ParseResult result = _parser.Parse(new ReadingPayload());

        // machine id, 3 gauges, rpm, status = 6 problems, all reported in one go
        Assert.False(result.IsValid);
        Assert.Equal(6, result.Errors.Count);
    }

    [Fact]
    public void Parse_MixedCaseIdWithSpaces_GetsNormalized()
    {
        ReadingPayload payload = TestData.GoodPayload("  Haas-VF2-01 ");

        ParseResult result = _parser.Parse(payload);

        Assert.True(result.IsValid);
        Assert.Equal("haas-vf2-01", result.Reading!.MachineId);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("has spaces")]
    [InlineData("slash/id")]
    [InlineData("hash#id")]
    [InlineData("-starts-with-dash")]
    [InlineData("ends-with-dash-")]
    [InlineData("this-machine-id-is-way-too-long-to-be-a-table-key")]
    public void Parse_BadMachineId_IsRejected(string machineId)
    {
        ParseResult result = _parser.Parse(TestData.GoodPayload(machineId));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.StartsWith("MachineId"));
    }

    [Theory]
    [InlineData(-40.0, true)]
    [InlineData(250.0, true)]
    [InlineData(-40.01, false)]
    [InlineData(250.01, false)]
    public void Parse_TemperatureEdges_OnlyInsideRangePasses(double temperature, bool expectedValid)
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.SpindleTemperatureCelsius = temperature;

        Assert.Equal(expectedValid, _parser.Parse(payload).IsValid);
    }

    [Theory]
    [InlineData(0.0, true)]
    [InlineData(150.0, true)]
    [InlineData(-0.1, false)]
    [InlineData(150.1, false)]
    public void Parse_LoadEdges_OnlyInsideRangePasses(double load, bool expectedValid)
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.SpindleLoadPercent = load;

        Assert.Equal(expectedValid, _parser.Parse(payload).IsValid);
    }

    [Theory]
    [InlineData(0.0, true)]
    [InlineData(100.0, true)]
    [InlineData(-0.01, false)]
    [InlineData(100.01, false)]
    public void Parse_VibrationEdges_OnlyInsideRangePasses(double vibration, bool expectedValid)
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.VibrationMillimetersPerSecond = vibration;

        Assert.Equal(expectedValid, _parser.Parse(payload).IsValid);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(60000, true)]
    [InlineData(-1, false)]
    [InlineData(60001, false)]
    public void Parse_RpmEdges_OnlyInsideRangePasses(int rpm, bool expectedValid)
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.SpindleSpeedRpm = rpm;

        Assert.Equal(expectedValid, _parser.Parse(payload).IsValid);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Parse_NotARealNumber_IsRejected(double temperature)
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.SpindleTemperatureCelsius = temperature;

        Assert.False(_parser.Parse(payload).IsValid);
    }

    [Theory]
    [InlineData("running", MachineStatus.Running)]
    [InlineData("IDLE", MachineStatus.Idle)]
    [InlineData(" Down ", MachineStatus.Down)]
    public void Parse_StatusIgnoresCaseAndSpaces(string status, MachineStatus expected)
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.Status = status;

        ParseResult result = _parser.Parse(payload);

        Assert.True(result.IsValid);
        Assert.Equal(expected, result.Reading!.Status);
    }

    [Theory]
    [InlineData("melting")]
    [InlineData("7")]
    [InlineData("")]
    public void Parse_UnknownStatus_IsRejected(string status)
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.Status = status;

        Assert.False(_parser.Parse(payload).IsValid);
    }

    [Fact]
    public void Parse_NoTimestamp_StampsItWithNow()
    {
        ParseResult result = _parser.Parse(TestData.GoodPayload());

        Assert.Equal(TestData.FrozenNow, result.Reading!.RecordedAtUtc);
    }

    [Fact]
    public void Parse_TimestampInsideClockSkew_IsAccepted()
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.RecordedAtUtc = TestData.FrozenNow.Add(PayloadParser.AllowedClockSkew);

        Assert.True(_parser.Parse(payload).IsValid);
    }

    [Fact]
    public void Parse_TimestampPastClockSkew_IsRejected()
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.RecordedAtUtc = TestData.FrozenNow.Add(PayloadParser.AllowedClockSkew).AddSeconds(1);

        ParseResult result = _parser.Parse(payload);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("future"));
    }

    /* -------------------- cycle phase and shift counters -------------------- */

    [Theory]
    [InlineData("Roughing", CuttingPhase.Roughing)]
    [InlineData("finishing", CuttingPhase.Finishing)]
    [InlineData(" AirCut ", CuttingPhase.AirCut)]
    [InlineData("ToolChange", CuttingPhase.ToolChange)]
    public void Parse_GoodPhase_IsCopiedOver(string phaseText, CuttingPhase expected)
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.Phase = phaseText;

        ParseResult result = _parser.Parse(payload);

        Assert.True(result.IsValid);
        Assert.Equal(expected, result.Reading!.Phase);
    }

    [Theory]
    [InlineData("Drilling")]
    [InlineData("2")]
    public void Parse_UnknownPhase_IsRejected(string phaseText)
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.Phase = phaseText;

        ParseResult result = _parser.Parse(payload);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("Phase"));
    }

    [Fact]
    public void Parse_NoPhaseOrCounters_StillValidSinceTheyAreOptional()
    {
        ParseResult result = _parser.Parse(TestData.GoodPayload());

        Assert.True(result.IsValid);
        Assert.Null(result.Reading!.Phase);
        Assert.Null(result.Reading.ShiftPartCount);
    }

    [Fact]
    public void Parse_FullSetOfShiftCounters_IsCopiedOver()
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.ShiftPartCount = 6;
        payload.ShiftScrapCount = 1;
        payload.ShiftCuttingSeconds = 990;
        payload.ShiftPlannedSeconds = 1200;

        ParseResult result = _parser.Parse(payload);

        Assert.True(result.IsValid);
        Assert.Equal(6, result.Reading!.ShiftPartCount);
        Assert.Equal(1, result.Reading.ShiftScrapCount);
        Assert.Equal(990, result.Reading.ShiftCuttingSeconds);
        Assert.Equal(1200, result.Reading.ShiftPlannedSeconds);
    }

    [Theory]
    [InlineData(6, null, 990.0, 1200.0, "come as a set")]
    [InlineData(-1, 0, 990.0, 1200.0, "negative")]
    [InlineData(2, 3, 990.0, 1200.0, "ShiftScrapCount")]
    [InlineData(6, 1, 1500.0, 1200.0, "ShiftCuttingSeconds")]
    public void Parse_BrokenShiftCounters_AreRejected(int? parts, int? scrap, double? cutting, double? planned, string expectedText)
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.ShiftPartCount = parts;
        payload.ShiftScrapCount = scrap;
        payload.ShiftCuttingSeconds = cutting;
        payload.ShiftPlannedSeconds = planned;

        ParseResult result = _parser.Parse(payload);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains(expectedText));
    }
}

using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   OEE CALCULATOR TESTS
   Availability x Performance x Quality, and every way it can go sideways
   ========================================================== */

/// <summary>
/// The ideal cycle in these tests is 100 seconds so the math is easy to check by eye.
/// </summary>
public class OeeCalculatorTests
{
    private const double IdealSeconds = 100.0;

    private static MachineReading WithShift(int? parts, int? scrap, double? cutting, double? planned)
    {
        MachineReading reading = TestData.Reading();
        reading.ShiftPartCount = parts;
        reading.ShiftScrapCount = scrap;
        reading.ShiftCuttingSeconds = cutting;
        reading.ShiftPlannedSeconds = planned;
        return reading;
    }

    [Fact]
    public void Calculate_TextbookShift_MultipliesTheThreeTogether()
    {
        // ran 800 of 1000 seconds, made 7 parts (700 ideal seconds) in those 800, 1 was scrap
        OeeResult? result = OeeCalculator.Calculate(WithShift(7, 1, 800, 1000), IdealSeconds);

        Assert.NotNull(result);
        Assert.Equal(0.8, result!.Availability);
        Assert.Equal(0.875, result.Performance);
        Assert.Equal(0.857, result.Quality);
        Assert.Equal(Math.Round(0.8 * 0.875 * (6.0 / 7.0), 3), result.Overall);
    }

    [Fact]
    public void Calculate_PerfectShift_IsOneHundredPercent()
    {
        OeeResult? result = OeeCalculator.Calculate(WithShift(10, 0, 1000, 1000), IdealSeconds);

        Assert.Equal(1.0, result!.Overall);
    }

    [Fact]
    public void Calculate_FasterThanIdeal_CapsPerformanceAtOneHundred()
    {
        OeeResult? result = OeeCalculator.Calculate(WithShift(20, 0, 1000, 1000), IdealSeconds);

        Assert.Equal(1.0, result!.Performance);
    }

    [Theory]
    [InlineData(null, 0, 100.0, 100.0)]
    [InlineData(1, null, 100.0, 100.0)]
    [InlineData(1, 0, null, 100.0)]
    [InlineData(1, 0, 100.0, null)]
    [InlineData(0, 0, 100.0, 100.0)]
    [InlineData(1, 0, 100.0, 0.0)]
    public void Calculate_MissingCountersOrNoPartsYet_ReturnsNull(int? parts, int? scrap, double? cutting, double? planned)
    {
        Assert.Null(OeeCalculator.Calculate(WithShift(parts, scrap, cutting, planned), IdealSeconds));
    }

    [Fact]
    public void Calculate_NoIdealCycleSet_ReturnsNull()
    {
        Assert.Null(OeeCalculator.Calculate(WithShift(5, 0, 500, 500), 0.0));
    }

    [Fact]
    public void Calculate_AllScrap_QualityIsZero()
    {
        OeeResult? result = OeeCalculator.Calculate(WithShift(3, 3, 300, 300), IdealSeconds);

        Assert.Equal(0.0, result!.Quality);
        Assert.Equal(0.0, result.Overall);
    }
}

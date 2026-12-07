using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   ALERT EVALUATOR TESTS
   The boundary tests: right under, right on, and over every line
   ========================================================== */

/// <summary>
/// Default thresholds: temp 70 / 85 C, load 85 / 100 %, vibration 4.5 / 7.1 mm/s.
/// Landing exactly on a line counts as crossing it.
/// </summary>
public class AlertEvaluatorTests
{
    private readonly AlertEvaluator _evaluator = new AlertEvaluator(Microsoft.Extensions.Options.Options.Create(new AlertThresholdOptions()));

    [Theory]
    [InlineData(69.99, AlertLevel.Normal)]
    [InlineData(70.0, AlertLevel.Warning)]
    [InlineData(84.99, AlertLevel.Warning)]
    [InlineData(85.0, AlertLevel.Critical)]
    [InlineData(120.0, AlertLevel.Critical)]
    public void Evaluate_TemperatureBoundaries(double temperature, AlertLevel expected)
    {
        AlertEvaluation evaluation = _evaluator.Evaluate(TestData.Reading(temperature: temperature));

        Assert.Equal(expected, evaluation.Level);
    }

    [Theory]
    [InlineData(84.99, AlertLevel.Normal)]
    [InlineData(85.0, AlertLevel.Warning)]
    [InlineData(99.99, AlertLevel.Warning)]
    [InlineData(100.0, AlertLevel.Critical)]
    public void Evaluate_LoadBoundaries(double load, AlertLevel expected)
    {
        AlertEvaluation evaluation = _evaluator.Evaluate(TestData.Reading(load: load));

        Assert.Equal(expected, evaluation.Level);
    }

    [Theory]
    [InlineData(4.49, AlertLevel.Normal)]
    [InlineData(4.5, AlertLevel.Warning)]
    [InlineData(7.09, AlertLevel.Warning)]
    [InlineData(7.1, AlertLevel.Critical)]
    public void Evaluate_VibrationBoundaries(double vibration, AlertLevel expected)
    {
        AlertEvaluation evaluation = _evaluator.Evaluate(TestData.Reading(vibration: vibration));

        Assert.Equal(expected, evaluation.Level);
    }

    [Fact]
    public void Evaluate_AllGaugesCalm_IsNormalWithNoReasons()
    {
        AlertEvaluation evaluation = _evaluator.Evaluate(TestData.Reading());

        Assert.Equal(AlertLevel.Normal, evaluation.Level);
        Assert.Empty(evaluation.Reasons);
    }

    [Fact]
    public void Evaluate_MachineDown_IsCriticalEvenWithCalmGauges()
    {
        AlertEvaluation evaluation = _evaluator.Evaluate(TestData.Reading(status: MachineStatus.Down));

        Assert.Equal(AlertLevel.Critical, evaluation.Level);
        Assert.Contains("Machine reported Down", evaluation.Reasons);
    }

    [Fact]
    public void Evaluate_OneWarningOneCritical_WorstWinsAndBothReasonsListed()
    {
        AlertEvaluation evaluation = _evaluator.Evaluate(TestData.Reading(temperature: 75.0, vibration: 8.0));

        Assert.Equal(AlertLevel.Critical, evaluation.Level);
        Assert.Equal(2, evaluation.Reasons.Count);
    }

    [Fact]
    public void Evaluate_CustomThresholdsFromSettings_AreRespected()
    {
        AlertThresholdOptions strict = new AlertThresholdOptions { SpindleTemperatureWarningCelsius = 40.0, SpindleTemperatureCriticalCelsius = 45.0 };
        AlertEvaluator strictEvaluator = new AlertEvaluator(Microsoft.Extensions.Options.Options.Create(strict));

        AlertEvaluation evaluation = strictEvaluator.Evaluate(TestData.Reading(temperature: 50.0));

        Assert.Equal(AlertLevel.Critical, evaluation.Level);
    }
}

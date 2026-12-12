using Microsoft.Extensions.Logging.Abstractions;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;
using ShopFloorTelemetry.Api.Services;
using ShopFloorTelemetry.Tests.Fakes;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   TELEMETRY SERVICE TESTS
   The whole ingest line, start to finish, against the fake repository
   ========================================================== */

/// <summary>
/// Checks that the service saves good packets with the right alert, drops bad ones,
/// and keeps ids and timestamps steady on update.
/// </summary>
public class TelemetryServiceTests
{
    private readonly InMemoryTelemetryRepository _repository = new InMemoryTelemetryRepository();

    private readonly FixedTimeProvider _clock = new FixedTimeProvider(TestData.FrozenNow);

    private readonly TelemetryService _service;

    public TelemetryServiceTests()
    {
        AlertThresholdOptions thresholds = new AlertThresholdOptions();
        _service = new TelemetryService(
            _repository,
            new PayloadParser(_clock),
            new AlertEvaluator(Microsoft.Extensions.Options.Options.Create(thresholds)),
            Microsoft.Extensions.Options.Options.Create(thresholds),
            Microsoft.Extensions.Options.Options.Create(new OeeOptions()),
            new StorageRetryPolicy(NullLogger<StorageRetryPolicy>.Instance, (wait, token) => Task.CompletedTask, new Random(1)),
            new StatusChangeTracker(),
            _clock,
            NullLogger<TelemetryService>.Instance);

        _repository.Machines["haas-vf2-01"] = TestData.TestMachine();
    }

    [Fact]
    public async Task IngestAsync_GoodPacket_SavesItWithAlertGraded()
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.SpindleTemperatureCelsius = 72.0;

        IngestResult result = await _service.IngestAsync(payload, CancellationToken.None);

        Assert.Equal(IngestOutcome.Accepted, result.Outcome);
        MachineReading saved = Assert.Single(_repository.Readings);
        Assert.Equal(AlertLevel.Warning, saved.AlertLevel);
        Assert.Single(saved.AlertReasons);
    }

    [Fact]
    public async Task IngestAsync_BadPacket_SavesNothing()
    {
        ReadingPayload payload = TestData.GoodPayload();
        payload.SpindleLoadPercent = 999.0;

        IngestResult result = await _service.IngestAsync(payload, CancellationToken.None);

        Assert.Equal(IngestOutcome.Invalid, result.Outcome);
        Assert.Empty(_repository.Readings);
    }

    [Fact]
    public async Task IngestAsync_UnknownMachine_IsDroppedNotSaved()
    {
        IngestResult result = await _service.IngestAsync(TestData.GoodPayload("ghost-mill-01"), CancellationToken.None);

        Assert.Equal(IngestOutcome.UnknownMachine, result.Outcome);
        Assert.Empty(_repository.Readings);
    }

    [Fact]
    public async Task ReplaceReadingAsync_KeepsIdAndTimeButRegradesAlert()
    {
        ReadingPayload hotPayload = TestData.GoodPayload();
        hotPayload.SpindleTemperatureCelsius = 90.0;
        IngestResult original = await _service.IngestAsync(hotPayload, CancellationToken.None);
        string readingId = original.Reading!.ReadingId;
        _clock.Advance(TimeSpan.FromMinutes(10));

        IngestResult updated = await _service.ReplaceReadingAsync("haas-vf2-01", readingId, TestData.GoodPayload("some-other-machine"), CancellationToken.None);

        Assert.Equal(IngestOutcome.Accepted, updated.Outcome);
        Assert.Equal(readingId, updated.Reading!.ReadingId);
        Assert.Equal("haas-vf2-01", updated.Reading.MachineId);
        Assert.Equal(TestData.FrozenNow, updated.Reading.RecordedAtUtc);
        Assert.Equal(AlertLevel.Normal, updated.Reading.AlertLevel);
    }

    [Fact]
    public async Task ReplaceReadingAsync_MissingReading_ReturnsNotFound()
    {
        IngestResult result = await _service.ReplaceReadingAsync("haas-vf2-01", "nope", TestData.GoodPayload(), CancellationToken.None);

        Assert.Equal(IngestOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task GetDashboardAsync_ShowsNewestReadingPerMachine()
    {
        await _service.IngestAsync(TestData.GoodPayload(), CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(10));
        ReadingPayload newer = TestData.GoodPayload();
        newer.SpindleTemperatureCelsius = 61.0;
        await _service.IngestAsync(newer, CancellationToken.None);

        List<DashboardTile> tiles = await _service.GetDashboardAsync(CancellationToken.None);

        DashboardTile tile = Assert.Single(tiles);
        Assert.Equal(61.0, tile.LatestReading!.SpindleTemperatureCelsius);
        Assert.False(tile.IsStale);
    }

    [Fact]
    public async Task GetDashboardAsync_QuietMachine_IsMarkedStale()
    {
        await _service.IngestAsync(TestData.GoodPayload(), CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(new AlertThresholdOptions().StaleAfterSeconds + 1));

        List<DashboardTile> tiles = await _service.GetDashboardAsync(CancellationToken.None);

        Assert.True(Assert.Single(tiles).IsStale);
    }

    [Fact]
    public async Task GetDashboardAsync_MachineWithNoReadings_IsStaleWithNullReading()
    {
        List<DashboardTile> tiles = await _service.GetDashboardAsync(CancellationToken.None);

        DashboardTile tile = Assert.Single(tiles);
        Assert.Null(tile.LatestReading);
        Assert.True(tile.IsStale);
    }
}

using Azure.Storage.Blobs;
using Microsoft.Extensions.Logging.Abstractions;
using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   BLOB REPOSITORY INTEGRATION TESTS
   The blob version of the repository against Azurite
   ========================================================== */

/// <summary>
/// Only runs when AZURITE_BLOBS_CONNECTION is set. CI starts Azurite and sets it.
/// </summary>
public class AzuriteBlobFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "AZURITE_BLOBS_CONNECTION";

    public AzuriteBlobFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
        {
            Skip = $"Set {ConnectionVariable} to run against Azurite.";
        }
    }
}

public class BlobRepositoryIntegrationTests
{
    /// <summary>
    /// Fresh container per test so runs never step on each other.
    /// </summary>
    private static async Task<BlobTelemetryRepository> CreateRepositoryAsync()
    {
        string connectionString = Environment.GetEnvironmentVariable(AzuriteBlobFactAttribute.ConnectionVariable)!;
        BlobStorageOptions options = new BlobStorageOptions { ContainerName = "test-" + Guid.NewGuid().ToString("N").Substring(0, 12) };

        BlobTelemetryRepository repository = new BlobTelemetryRepository(
            new BlobServiceClient(connectionString),
            Microsoft.Extensions.Options.Options.Create(options),
            NullLogger<BlobTelemetryRepository>.Instance);

        await repository.EnsureStorageReadyAsync(CancellationToken.None);
        return repository;
    }

    private static MachineReading ReadingAt(DateTimeOffset recordedAtUtc, double temperature) => new MachineReading
    {
        MachineId = "haas-vf2-01",
        ReadingId = ReadingKeyBuilder.BuildRowKey(recordedAtUtc, Guid.NewGuid()),
        SpindleTemperatureCelsius = temperature,
        SpindleLoadPercent = 40.0,
        VibrationMillimetersPerSecond = 1.5,
        SpindleSpeedRpm = 8000,
        Status = MachineStatus.Running,
        AlertLevel = AlertLevel.Warning,
        AlertReasons = new List<string> { "first reason", "second reason" },
        RecordedAtUtc = recordedAtUtc
    };

    [AzuriteBlobFact]
    public async Task Machines_CrudAgainstRealBlobStorage()
    {
        BlobTelemetryRepository repository = await CreateRepositoryAsync();

        Assert.True(await repository.AddMachineAsync(TestData.TestMachine(), CancellationToken.None));
        Assert.False(await repository.AddMachineAsync(TestData.TestMachine(), CancellationToken.None));

        Machine changed = TestData.TestMachine();
        changed.Location = "Cell Z";
        Assert.True(await repository.UpdateMachineAsync(changed, CancellationToken.None));
        Assert.Equal("Cell Z", (await repository.GetMachineAsync("haas-vf2-01", CancellationToken.None))!.Location);
        Assert.Single(await repository.GetMachinesAsync(CancellationToken.None));

        Machine ghost = TestData.TestMachine("ghost-mill-01");
        Assert.False(await repository.UpdateMachineAsync(ghost, CancellationToken.None));

        Assert.True(await repository.DeleteMachineAsync("haas-vf2-01", CancellationToken.None));
        Assert.False(await repository.DeleteMachineAsync("haas-vf2-01", CancellationToken.None));
    }

    [AzuriteBlobFact]
    public async Task Readings_ComeBackNewestFirstWithEverythingIntact()
    {
        BlobTelemetryRepository repository = await CreateRepositoryAsync();
        await repository.AddReadingAsync(ReadingAt(TestData.FrozenNow, 50.0), CancellationToken.None);
        await repository.AddReadingAsync(ReadingAt(TestData.FrozenNow.AddSeconds(10), 60.0), CancellationToken.None);
        await repository.AddReadingAsync(ReadingAt(TestData.FrozenNow.AddSeconds(20), 70.0), CancellationToken.None);

        List<MachineReading> readings = await repository.GetRecentReadingsAsync("haas-vf2-01", 2, CancellationToken.None);

        Assert.Equal(2, readings.Count);
        Assert.Equal(70.0, readings[0].SpindleTemperatureCelsius);
        Assert.Equal(60.0, readings[1].SpindleTemperatureCelsius);
        Assert.Equal(2, readings[0].AlertReasons.Count);
        Assert.Equal(AlertLevel.Warning, readings[0].AlertLevel);
        Assert.Equal(MachineStatus.Running, readings[0].Status);
    }

    [AzuriteBlobFact]
    public async Task Readings_UpdateAndDeleteRoundTrip()
    {
        BlobTelemetryRepository repository = await CreateRepositoryAsync();
        MachineReading reading = ReadingAt(TestData.FrozenNow, 50.0);
        await repository.AddReadingAsync(reading, CancellationToken.None);

        reading.SpindleTemperatureCelsius = 99.0;
        Assert.True(await repository.UpdateReadingAsync(reading, CancellationToken.None));
        Assert.Equal(99.0, (await repository.GetReadingAsync("haas-vf2-01", reading.ReadingId, CancellationToken.None))!.SpindleTemperatureCelsius);

        Assert.True(await repository.DeleteReadingAsync("haas-vf2-01", reading.ReadingId, CancellationToken.None));
        Assert.Null(await repository.GetReadingAsync("haas-vf2-01", reading.ReadingId, CancellationToken.None));
        Assert.False(await repository.UpdateReadingAsync(reading, CancellationToken.None));
    }

    [AzuriteBlobFact]
    public async Task DeleteAllReadings_ClearsOnlyThatMachine()
    {
        BlobTelemetryRepository repository = await CreateRepositoryAsync();
        for (int index = 0; index < 5; index++)
        {
            await repository.AddReadingAsync(ReadingAt(TestData.FrozenNow.AddSeconds(index), 50.0), CancellationToken.None);
        }

        MachineReading otherMachine = ReadingAt(TestData.FrozenNow, 50.0);
        otherMachine.MachineId = "haas-st20-01";
        await repository.AddReadingAsync(otherMachine, CancellationToken.None);

        int deleted = await repository.DeleteAllReadingsAsync("haas-vf2-01", CancellationToken.None);

        Assert.Equal(5, deleted);
        Assert.Single(await repository.GetRecentReadingsAsync("haas-st20-01", 10, CancellationToken.None));
    }

    [AzuriteBlobFact]
    public async Task Ping_WhenAzuriteIsUp_ReturnsTrue()
    {
        BlobTelemetryRepository repository = await CreateRepositoryAsync();

        Assert.True(await repository.PingAsync(CancellationToken.None));
    }
}

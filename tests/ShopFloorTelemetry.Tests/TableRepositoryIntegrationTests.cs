using Azure.Data.Tables;
using Microsoft.Extensions.Logging.Abstractions;
using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   TABLE REPOSITORY INTEGRATION TESTS
   The real repository against Azurite (local Table Storage)
   ========================================================== */

/// <summary>
/// Only runs when AZURITE_TABLES_CONNECTION is set. CI starts Azurite and sets it,
/// so these prove the real SDK code works without touching the live Azure account.
/// </summary>
public class AzuriteFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "AZURITE_TABLES_CONNECTION";

    public AzuriteFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
        {
            Skip = $"Set {ConnectionVariable} to run against Azurite.";
        }
    }
}

public class TableRepositoryIntegrationTests
{
    /// <summary>
    /// Fresh table names per test so runs never step on each other.
    /// </summary>
    private static async Task<TableTelemetryRepository> CreateRepositoryAsync()
    {
        string connectionString = Environment.GetEnvironmentVariable(AzuriteFactAttribute.ConnectionVariable)!;
        string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
        TableStorageOptions options = new TableStorageOptions
        {
            MachinesTableName = "TestMachines" + suffix,
            ReadingsTableName = "TestReadings" + suffix
        };

        TableTelemetryRepository repository = new TableTelemetryRepository(
            new TableServiceClient(connectionString),
            Microsoft.Extensions.Options.Options.Create(options),
            NullLogger<TableTelemetryRepository>.Instance);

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

    [AzuriteFact]
    public async Task Machines_CrudAgainstRealTableStorage()
    {
        TableTelemetryRepository repository = await CreateRepositoryAsync();

        Assert.True(await repository.AddMachineAsync(TestData.TestMachine(), CancellationToken.None));
        Assert.False(await repository.AddMachineAsync(TestData.TestMachine(), CancellationToken.None));

        Machine changed = TestData.TestMachine();
        changed.Location = "Cell Z";
        Assert.True(await repository.UpdateMachineAsync(changed, CancellationToken.None));
        Assert.Equal("Cell Z", (await repository.GetMachineAsync("haas-vf2-01", CancellationToken.None))!.Location);

        Assert.True(await repository.DeleteMachineAsync("haas-vf2-01", CancellationToken.None));
        Assert.False(await repository.DeleteMachineAsync("haas-vf2-01", CancellationToken.None));
    }

    [AzuriteFact]
    public async Task Readings_ComeBackNewestFirstWithReasonsIntact()
    {
        TableTelemetryRepository repository = await CreateRepositoryAsync();
        await repository.AddReadingAsync(ReadingAt(TestData.FrozenNow, 50.0), CancellationToken.None);
        await repository.AddReadingAsync(ReadingAt(TestData.FrozenNow.AddSeconds(10), 60.0), CancellationToken.None);
        await repository.AddReadingAsync(ReadingAt(TestData.FrozenNow.AddSeconds(20), 70.0), CancellationToken.None);

        List<MachineReading> readings = await repository.GetRecentReadingsAsync("haas-vf2-01", 2, CancellationToken.None);

        Assert.Equal(2, readings.Count);
        Assert.Equal(70.0, readings[0].SpindleTemperatureCelsius);
        Assert.Equal(60.0, readings[1].SpindleTemperatureCelsius);
        Assert.Equal(2, readings[0].AlertReasons.Count);
        Assert.Equal(AlertLevel.Warning, readings[0].AlertLevel);
    }

    [AzuriteFact]
    public async Task DeleteAllReadings_ClearsMoreThanOneBatch()
    {
        TableTelemetryRepository repository = await CreateRepositoryAsync();
        for (int index = 0; index < 105; index++)
        {
            await repository.AddReadingAsync(ReadingAt(TestData.FrozenNow.AddSeconds(index), 50.0), CancellationToken.None);
        }

        int deleted = await repository.DeleteAllReadingsAsync("haas-vf2-01", CancellationToken.None);

        Assert.Equal(105, deleted);
        Assert.Empty(await repository.GetRecentReadingsAsync("haas-vf2-01", 10, CancellationToken.None));
    }

    [AzuriteFact]
    public async Task Ping_WhenAzuriteIsUp_ReturnsTrue()
    {
        TableTelemetryRepository repository = await CreateRepositoryAsync();

        Assert.True(await repository.PingAsync(CancellationToken.None));
    }
}

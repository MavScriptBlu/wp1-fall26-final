using Azure;
using Azure.Data.Tables;
using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;

namespace ShopFloorTelemetry.Api.Data;

/* ==========================================================
   TABLE TELEMETRY REPOSITORY
   The real deal. Talks to Azure Table Storage through the official SDK
   ========================================================== */

/// <summary>
/// Table Storage version of the repository. It borrows the one shared TableServiceClient from DI
/// (connection pooling stays happy) and only ever does point reads or single partition queries.
/// </summary>
public class TableTelemetryRepository : ITelemetryRepository
{
    private const char ReasonSeparator = '|';

    // the table service caps a batch at 100 rows, all in the same partition
    private const int MaximumBatchSize = 100;

    private readonly TableServiceClient _tableServiceClient;

    private readonly TableClient _machinesTable;

    private readonly TableClient _readingsTable;

    private readonly ILogger<TableTelemetryRepository> _logger;

    public TableTelemetryRepository(TableServiceClient tableServiceClient, IOptions<TableStorageOptions> options, ILogger<TableTelemetryRepository> logger)
    {
        _tableServiceClient = tableServiceClient;
        _machinesTable = tableServiceClient.GetTableClient(options.Value.MachinesTableName);
        _readingsTable = tableServiceClient.GetTableClient(options.Value.ReadingsTableName);
        _logger = logger;
    }

    /* -------------------- setup and health -------------------- */

    /// <summary>
    /// Makes both tables if they aren't there yet. Safe to run on every startup.
    /// </summary>
    public async Task EnsureStorageReadyAsync(CancellationToken cancellationToken)
    {
        await _machinesTable.CreateIfNotExistsAsync(cancellationToken);
        await _readingsTable.CreateIfNotExistsAsync(cancellationToken);
        _logger.LogInformation("Table Storage ready: {MachinesTable} and {ReadingsTable}", _machinesTable.Name, _readingsTable.Name);
    }

    /// <summary>
    /// Cheap "are you there" check for /health. Pulls one machine row at most.
    /// </summary>
    public async Task<bool> PingAsync(CancellationToken cancellationToken)
    {
        try
        {
            AsyncPageable<MachineEntity> query = _machinesTable.QueryAsync<MachineEntity>(
                entity => entity.PartitionKey == MachineEntity.MachinePartition, maxPerPage: 1, cancellationToken: cancellationToken);
            await foreach (Page<MachineEntity> page in query.AsPages().WithCancellation(cancellationToken))
            {
                break;
            }

            return true;
        }
        catch (RequestFailedException exception)
        {
            _logger.LogError(exception, "Health ping to Table Storage failed with status {StatusCode}", exception.Status);
            return false;
        }
    }

    /* -------------------- machines -------------------- */

    /// <summary>
    /// Every machine. They all live in one partition, so this is one quick read.
    /// </summary>
    public async Task<List<Machine>> GetMachinesAsync(CancellationToken cancellationToken)
    {
        List<Machine> machines = new List<Machine>();
        AsyncPageable<MachineEntity> query = _machinesTable.QueryAsync<MachineEntity>(
            entity => entity.PartitionKey == MachineEntity.MachinePartition, cancellationToken: cancellationToken);

        await foreach (MachineEntity entity in query.WithCancellation(cancellationToken))
        {
            machines.Add(ToMachine(entity));
        }

        return machines.OrderBy(machine => machine.MachineId).ToList();
    }

    /// <summary>
    /// Point read on the machine id, or null if it's not there.
    /// </summary>
    public async Task<Machine?> GetMachineAsync(string machineId, CancellationToken cancellationToken)
    {
        NullableResponse<MachineEntity> response = await _machinesTable.GetEntityIfExistsAsync<MachineEntity>(
            MachineEntity.MachinePartition, machineId, cancellationToken: cancellationToken);
        return response.HasValue && response.Value != null ? ToMachine(response.Value) : null;
    }

    /// <summary>
    /// Adds a machine. Returns false instead of blowing up when the id is already taken.
    /// </summary>
    public async Task<bool> AddMachineAsync(Machine machine, CancellationToken cancellationToken)
    {
        try
        {
            await _machinesTable.AddEntityAsync(ToEntity(machine), cancellationToken);
            return true;
        }
        catch (RequestFailedException exception) when (exception.Status == 409)
        {
            _logger.LogWarning("Machine {MachineId} already exists, add skipped", machine.MachineId);
            return false;
        }
    }

    /// <summary>
    /// Replaces a machine that already exists. False means there was nothing to update.
    /// </summary>
    public async Task<bool> UpdateMachineAsync(Machine machine, CancellationToken cancellationToken)
    {
        try
        {
            // ETag.All = "I don't care who touched it last, just replace it"
            await _machinesTable.UpdateEntityAsync(ToEntity(machine), ETag.All, TableUpdateMode.Replace, cancellationToken);
            return true;
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return false;
        }
    }

    /// <summary>
    /// Deletes the machine row. The delete endpoint clears its readings right after.
    /// </summary>
    public async Task<bool> DeleteMachineAsync(string machineId, CancellationToken cancellationToken)
    {
        Response response = await _machinesTable.DeleteEntityAsync(MachineEntity.MachinePartition, machineId, ETag.All, cancellationToken);
        return response.Status != 404;
    }

    /* -------------------- readings -------------------- */

    /// <summary>
    /// AddEntity (not Upsert) on purpose, so a duplicate RowKey fails loud instead of quietly replacing a reading.
    /// </summary>
    public async Task AddReadingAsync(MachineReading reading, CancellationToken cancellationToken)
    {
        await _readingsTable.AddEntityAsync(ToEntity(reading), cancellationToken);
    }

    /// <summary>
    /// Newest readings for one machine. Single partition query, and the inverted RowKey
    /// means the first page IS the newest stuff, so we stop as soon as we have enough.
    /// </summary>
    public async Task<List<MachineReading>> GetRecentReadingsAsync(string machineId, int take, CancellationToken cancellationToken)
    {
        List<MachineReading> readings = new List<MachineReading>();
        AsyncPageable<ReadingEntity> query = _readingsTable.QueryAsync<ReadingEntity>(
            entity => entity.PartitionKey == machineId, maxPerPage: take, cancellationToken: cancellationToken);

        await foreach (ReadingEntity entity in query.WithCancellation(cancellationToken))
        {
            readings.Add(ToReading(entity));
            if (readings.Count >= take)
            {
                break;
            }
        }

        return readings;
    }

    /// <summary>
    /// Point read on partition and row key, the cheapest lookup Table Storage has.
    /// </summary>
    public async Task<MachineReading?> GetReadingAsync(string machineId, string readingId, CancellationToken cancellationToken)
    {
        NullableResponse<ReadingEntity> response = await _readingsTable.GetEntityIfExistsAsync<ReadingEntity>(
            machineId, readingId, cancellationToken: cancellationToken);
        return response.HasValue && response.Value != null ? ToReading(response.Value) : null;
    }

    /// <summary>
    /// Replaces a reading in place. It can't create one by accident.
    /// </summary>
    public async Task<bool> UpdateReadingAsync(MachineReading reading, CancellationToken cancellationToken)
    {
        try
        {
            await _readingsTable.UpdateEntityAsync(ToEntity(reading), ETag.All, TableUpdateMode.Replace, cancellationToken);
            return true;
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return false;
        }
    }

    /// <summary>
    /// Deletes one reading row. False means it was already gone.
    /// </summary>
    public async Task<bool> DeleteReadingAsync(string machineId, string readingId, CancellationToken cancellationToken)
    {
        Response response = await _readingsTable.DeleteEntityAsync(machineId, readingId, ETag.All, cancellationToken);
        return response.Status != 404;
    }

    /// <summary>
    /// Wipes every reading for one machine, 100 at a time in batch transactions.
    /// Used when a machine gets deleted so we don't leave orphan rows lying around.
    /// </summary>
    public async Task<int> DeleteAllReadingsAsync(string machineId, CancellationToken cancellationToken)
    {
        int deletedCount = 0;
        List<TableTransactionAction> batch = new List<TableTransactionAction>();

        // only pull the keys, we don't need the gauge values to delete a row
        AsyncPageable<TableEntity> query = _readingsTable.QueryAsync<TableEntity>(
            entity => entity.PartitionKey == machineId, select: new[] { "PartitionKey", "RowKey" }, cancellationToken: cancellationToken);

        await foreach (TableEntity entity in query.WithCancellation(cancellationToken))
        {
            batch.Add(new TableTransactionAction(TableTransactionActionType.Delete, entity, ETag.All));
            if (batch.Count == MaximumBatchSize)
            {
                await _readingsTable.SubmitTransactionAsync(batch, cancellationToken);
                deletedCount += batch.Count;
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await _readingsTable.SubmitTransactionAsync(batch, cancellationToken);
            deletedCount += batch.Count;
        }

        return deletedCount;
    }

    /* -------------------- mapping -------------------- */

    private static Machine ToMachine(MachineEntity entity) => new Machine
    {
        MachineId = entity.RowKey,
        DisplayName = entity.DisplayName,
        MachineType = entity.MachineType,
        Location = entity.Location
    };

    private static MachineEntity ToEntity(Machine machine) => new MachineEntity
    {
        RowKey = machine.MachineId,
        DisplayName = machine.DisplayName,
        MachineType = machine.MachineType,
        Location = machine.Location
    };

    private static MachineReading ToReading(ReadingEntity entity) => new MachineReading
    {
        MachineId = entity.PartitionKey,
        ReadingId = entity.RowKey,
        SpindleTemperatureCelsius = entity.SpindleTemperatureCelsius,
        SpindleLoadPercent = entity.SpindleLoadPercent,
        VibrationMillimetersPerSecond = entity.VibrationMillimetersPerSecond,
        SpindleSpeedRpm = entity.SpindleSpeedRpm,
        Status = Enum.TryParse(entity.Status, out MachineStatus status) ? status : MachineStatus.Idle,
        AlertLevel = Enum.TryParse(entity.AlertLevel, out AlertLevel alertLevel) ? alertLevel : AlertLevel.Normal,
        AlertReasons = string.IsNullOrEmpty(entity.AlertReasons)
            ? new List<string>()
            : entity.AlertReasons.Split(ReasonSeparator).ToList(),
        RecordedAtUtc = entity.RecordedAtUtc,
        Phase = Enum.TryParse(entity.Phase, out CuttingPhase phase) ? phase : null,
        ShiftPartCount = entity.ShiftPartCount,
        ShiftScrapCount = entity.ShiftScrapCount,
        ShiftCuttingSeconds = entity.ShiftCuttingSeconds,
        ShiftPlannedSeconds = entity.ShiftPlannedSeconds
    };

    private static ReadingEntity ToEntity(MachineReading reading) => new ReadingEntity
    {
        PartitionKey = reading.MachineId,
        RowKey = reading.ReadingId,
        SpindleTemperatureCelsius = reading.SpindleTemperatureCelsius,
        SpindleLoadPercent = reading.SpindleLoadPercent,
        VibrationMillimetersPerSecond = reading.VibrationMillimetersPerSecond,
        SpindleSpeedRpm = reading.SpindleSpeedRpm,
        Status = reading.Status.ToString(),
        AlertLevel = reading.AlertLevel.ToString(),
        AlertReasons = string.Join(ReasonSeparator, reading.AlertReasons),
        RecordedAtUtc = reading.RecordedAtUtc,
        Phase = reading.Phase?.ToString(),
        ShiftPartCount = reading.ShiftPartCount,
        ShiftScrapCount = reading.ShiftScrapCount,
        ShiftCuttingSeconds = reading.ShiftCuttingSeconds,
        ShiftPlannedSeconds = reading.ShiftPlannedSeconds
    };
}

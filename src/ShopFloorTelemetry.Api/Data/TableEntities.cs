using Azure;
using Azure.Data.Tables;

namespace ShopFloorTelemetry.Api.Data;

/* ==========================================================
   TABLE ENTITIES
   How rows actually look inside Azure Table Storage
   ========================================================== */

/// <summary>
/// Machines table row. Everything sits in one "machine" partition since there's only a handful of them,
/// so listing every machine is a single partition scan instead of a full table scan.
/// </summary>
public class MachineEntity : ITableEntity
{
    public const string MachinePartition = "machine";

    public string PartitionKey { get; set; } = MachinePartition;

    public string RowKey { get; set; } = string.Empty;

    public DateTimeOffset? Timestamp { get; set; }

    public ETag ETag { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public string MachineType { get; set; } = string.Empty;

    public string Location { get; set; } = string.Empty;
}

/// <summary>
/// Readings table row. PartitionKey = machine id (one partition per machine, no hot spot),
/// RowKey = inverted time so the newest reading comes back first with no sorting.
/// </summary>
public class ReadingEntity : ITableEntity
{
    public string PartitionKey { get; set; } = string.Empty;

    public string RowKey { get; set; } = string.Empty;

    public DateTimeOffset? Timestamp { get; set; }

    public ETag ETag { get; set; }

    public double SpindleTemperatureCelsius { get; set; }

    public double SpindleLoadPercent { get; set; }

    public double VibrationMillimetersPerSecond { get; set; }

    public int SpindleSpeedRpm { get; set; }

    public string Status { get; set; } = string.Empty;

    public string AlertLevel { get; set; } = string.Empty;

    // tables can't hold a list, so reasons get glued together with a pipe
    public string AlertReasons { get; set; } = string.Empty;

    public DateTimeOffset RecordedAtUtc { get; set; }

    // optional MTConnect extras, empty for plain POSTed readings
    public string? Phase { get; set; }

    public int? ShiftPartCount { get; set; }

    public int? ShiftScrapCount { get; set; }

    public double? ShiftCuttingSeconds { get; set; }

    public double? ShiftPlannedSeconds { get; set; }
}

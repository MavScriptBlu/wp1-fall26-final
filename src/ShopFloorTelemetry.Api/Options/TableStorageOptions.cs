namespace ShopFloorTelemetry.Api.Options;

/* ==========================================================
   TABLE STORAGE OPTIONS
   Table version of where the data lives. Filled from config, never hardcoded
   ========================================================== */

/// <summary>
/// Pick ONE: a connection string (Azurite locally, App Setting in Azure),
/// or a ServiceUri for managed identity so there's no secret at all.
/// </summary>
public class TableStorageOptions
{
    public const string SectionName = "TableStorage";

    public string? ConnectionString { get; set; }

    public string? ServiceUri { get; set; }

    public string MachinesTableName { get; set; } = "Machines";

    public string ReadingsTableName { get; set; } = "Readings";
}

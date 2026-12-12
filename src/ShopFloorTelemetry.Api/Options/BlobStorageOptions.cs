namespace ShopFloorTelemetry.Api.Options;

/* ==========================================================
   BLOB STORAGE OPTIONS
   For the class subscription, where the app only gets one blob container
   ========================================================== */

/// <summary>
/// Where the blob version of the repository keeps its JSON files.
/// ServiceUri + managed identity in Azure, ConnectionString for Azurite locally.
/// </summary>
public class BlobStorageOptions
{
    public const string SectionName = "BlobStorage";

    public string? ConnectionString { get; set; }

    public string? ServiceUri { get; set; }

    public string ContainerName { get; set; } = "uploads";

    // folder inside the container so telemetry files never mix with anything else in there
    public string Prefix { get; set; } = "telemetry";
}

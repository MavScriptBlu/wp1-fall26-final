namespace ShopFloorTelemetry.Api.Options;

/* ==========================================================
   STORAGE OPTIONS
   Picks which repository gets plugged in: Table or Blob
   ========================================================== */

/// <summary>
/// One switch for the whole data tier. Same interface either way, so nothing above the repository changes.
/// </summary>
public class StorageOptions
{
    public const string SectionName = "Storage";

    public const string TableProvider = "Table";

    public const string BlobProvider = "Blob";

    public string Provider { get; set; } = TableProvider;

    public bool UsesBlob => string.Equals(Provider, BlobProvider, StringComparison.OrdinalIgnoreCase);
}

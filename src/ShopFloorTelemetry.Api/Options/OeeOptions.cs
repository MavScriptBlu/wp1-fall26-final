namespace ShopFloorTelemetry.Api.Options;

/* ==========================================================
   OEE OPTIONS
   ========================================================== */

/// <summary>
/// The ideal spindle-on seconds for one part. Performance compares real cutting time against this.
/// </summary>
public class OeeOptions
{
    public const string SectionName = "Oee";

    public double IdealCuttingSecondsPerPart { get; set; } = 165.0;
}

namespace ShopFloorTelemetry.Api.Options;

/* ==========================================================
   SHIFT OPTIONS
   When the shifts change over, in shop time
   ========================================================== */

/// <summary>
/// Three 8-hour shifts by default: first at 6 AM, second at 2 PM, third at 10 PM.
/// </summary>
public class ShiftOptions
{
    public const string SectionName = "Shifts";

    public string TimeZone { get; set; } = "America/Chicago";

    public List<int> StartHours { get; set; } = new List<int> { 6, 14, 22 };
}

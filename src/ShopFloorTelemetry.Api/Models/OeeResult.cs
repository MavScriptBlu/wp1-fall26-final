namespace ShopFloorTelemetry.Api.Models;

/* ==========================================================
   OEE RESULT
   The one number plant managers actually care about, plus its three parts
   ========================================================== */

/// <summary>
/// Overall equipment effectiveness for one machine this shift. Every value is 0 to 1.
/// Overall = Availability x Performance x Quality.
/// </summary>
public class OeeResult
{
    // how much of the shift the spindle was actually cutting
    public double Availability { get; init; }

    // how close the cutting time per part was to the ideal cycle
    public double Performance { get; init; }

    // good parts out of all parts
    public double Quality { get; init; }

    public double Overall { get; init; }
}

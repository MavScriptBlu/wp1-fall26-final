namespace ShopFloorTelemetry.Api.Models;

/* ==========================================================
   ALERT LEVEL
   Green, yellow, red. Same as the stack light on the machine
   ========================================================== */

/// <summary>
/// How worried we should be about a reading. Ordered on purpose so Critical &gt; Warning &gt; Normal.
/// </summary>
public enum AlertLevel
{
    Normal = 0,
    Warning = 1,
    Critical = 2
}

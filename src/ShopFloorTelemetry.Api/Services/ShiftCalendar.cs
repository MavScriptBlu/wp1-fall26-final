using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Options;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   SHIFT CALENDAR
   Figures out which shift "now" belongs to, in shop time
   ========================================================== */

/// <summary>
/// Turns a UTC time into the start of the shift it falls in. Third shift crosses midnight,
/// so 2 AM belongs to the shift that started at 10 PM the day before.
/// </summary>
public class ShiftCalendar
{
    // CST, used only if the container is missing time zone data
    private static readonly TimeSpan FallbackOffset = TimeSpan.FromHours(-6);

    private readonly TimeZoneInfo? _timeZone;

    private readonly List<int> _startHours;

    public ShiftCalendar(IOptions<ShiftOptions> options)
    {
        _timeZone = TimeZoneInfo.TryFindSystemTimeZoneById(options.Value.TimeZone, out TimeZoneInfo? found) ? found : null;
        _startHours = options.Value.StartHours.Where(hour => hour >= 0 && hour < 24).Distinct().OrderBy(hour => hour).ToList();
        if (_startHours.Count == 0)
        {
            _startHours.Add(0);
        }
    }

    /// <summary>
    /// UTC start of the shift that nowUtc falls in.
    /// </summary>
    public DateTimeOffset GetShiftStart(DateTimeOffset nowUtc)
    {
        DateTimeOffset shopTime = _timeZone != null
            ? TimeZoneInfo.ConvertTime(nowUtc, _timeZone)
            : nowUtc.ToOffset(FallbackOffset);

        DateTime shopDate = shopTime.Date;
        int? latestStartToday = _startHours.Where(hour => hour <= shopTime.Hour).Select(hour => (int?)hour).LastOrDefault();

        // before the first shift of the day = still the last shift from yesterday
        DateTime shiftStartLocal = latestStartToday != null
            ? shopDate.AddHours(latestStartToday.Value)
            : shopDate.AddDays(-1).AddHours(_startHours.Last());

        TimeSpan offset = _timeZone != null ? _timeZone.GetUtcOffset(shiftStartLocal) : FallbackOffset;
        return new DateTimeOffset(shiftStartLocal, offset).ToUniversalTime();
    }
}

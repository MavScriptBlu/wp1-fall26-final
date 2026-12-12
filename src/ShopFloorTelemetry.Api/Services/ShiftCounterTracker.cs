namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   SHIFT COUNTER TRACKER
   Turns a control's never-ending counters into "this shift so far"
   ========================================================== */

/// <summary>
/// A control's part count and cutting time just keep climbing. This remembers where each machine's
/// counters stood when the shift started (or when the app first saw it) and hands back the difference.
/// </summary>
public class ShiftCounterTracker
{
    private readonly ShiftCalendar _shiftCalendar;

    private readonly object _lock = new object();

    private readonly Dictionary<string, ShiftBaseline> _baselines = new Dictionary<string, ShiftBaseline>();

    public ShiftCounterTracker(ShiftCalendar shiftCalendar)
    {
        _shiftCalendar = shiftCalendar;
    }

    /// <summary>
    /// This shift's numbers for one machine, from its running totals right now.
    /// </summary>
    public ShiftCounters Track(string machineId, DateTimeOffset nowUtc, int totalParts, int totalScrap, double totalCuttingSeconds)
    {
        DateTimeOffset shiftStart = _shiftCalendar.GetShiftStart(nowUtc);

        lock (_lock)
        {
            bool hasBaseline = _baselines.TryGetValue(machineId, out ShiftBaseline? baseline);

            // counters going backwards means the control got reset, so start counting fresh
            bool countersReset = hasBaseline && (totalParts < baseline!.Parts || totalScrap < baseline.Scrap || totalCuttingSeconds < baseline.CuttingSeconds);

            if (!hasBaseline || countersReset || baseline!.ShiftStart != shiftStart)
            {
                // first look mid-shift starts the clock now; a shift rollover starts it at the changeover
                DateTimeOffset countFrom = hasBaseline && !countersReset ? shiftStart : nowUtc;
                baseline = new ShiftBaseline(shiftStart, countFrom, totalParts, totalScrap, totalCuttingSeconds);
                _baselines[machineId] = baseline;
            }

            double plannedSeconds = Math.Max(0.0, (nowUtc - baseline.CountFrom).TotalSeconds);
            double cuttingSeconds = Math.Min(plannedSeconds, totalCuttingSeconds - baseline.CuttingSeconds);

            return new ShiftCounters(
                totalParts - baseline.Parts,
                totalScrap - baseline.Scrap,
                Math.Max(0.0, cuttingSeconds),
                plannedSeconds);
        }
    }

    private sealed record ShiftBaseline(DateTimeOffset ShiftStart, DateTimeOffset CountFrom, int Parts, int Scrap, double CuttingSeconds);
}

/// <summary>
/// One machine's numbers for the current shift so far.
/// </summary>
public sealed record ShiftCounters(int PartCount, int ScrapCount, double CuttingSeconds, double PlannedSeconds);

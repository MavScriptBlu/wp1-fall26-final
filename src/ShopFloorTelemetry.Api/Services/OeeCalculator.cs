using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   OEE CALCULATOR
   Availability x Performance x Quality, straight off one reading's shift counters
   ========================================================== */

/// <summary>
/// Pure math, no storage calls. Returns null when there isn't enough to grade yet
/// (no shift counters, no planned time, or no finished parts), so the dashboard can say "waiting on first part".
/// </summary>
public static class OeeCalculator
{
    /// <summary>
    /// OEE = Availability x Performance x Quality, each capped at 100%.
    /// Availability = cutting time / planned time. Performance = parts x ideal cycle / cutting time. Quality = good parts / all parts.
    /// Returns null until there's at least one part, because OEE off zero parts is meaningless.
    /// </summary>
    public static OeeResult? Calculate(MachineReading reading, double idealCuttingSecondsPerPart)
    {
        if (reading.ShiftPlannedSeconds == null || reading.ShiftCuttingSeconds == null
            || reading.ShiftPartCount == null || reading.ShiftScrapCount == null)
        {
            return null;
        }

        double plannedSeconds = reading.ShiftPlannedSeconds.Value;
        double cuttingSeconds = reading.ShiftCuttingSeconds.Value;
        int partCount = reading.ShiftPartCount.Value;
        int scrapCount = reading.ShiftScrapCount.Value;

        if (plannedSeconds <= 0 || partCount <= 0 || idealCuttingSecondsPerPart <= 0)
        {
            return null;
        }

        // every piece is capped at 100%: a clock blip shouldn't let a machine look better than perfect
        double availability = Clamp(cuttingSeconds / plannedSeconds);
        double performance = cuttingSeconds <= 0 ? 0.0 : Clamp(partCount * idealCuttingSecondsPerPart / cuttingSeconds);
        double quality = Clamp((partCount - scrapCount) / (double)partCount);

        return new OeeResult
        {
            Availability = Math.Round(availability, 3),
            Performance = Math.Round(performance, 3),
            Quality = Math.Round(quality, 3),
            Overall = Math.Round(availability * performance * quality, 3)
        };
    }

    private static double Clamp(double value) => Math.Clamp(value, 0.0, 1.0);
}

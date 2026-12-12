using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Api.MTConnect;

/* ==========================================================
   MTCONNECT READING MAPPER
   One snapshot + this shift's counters = one packet for the ingest line
   ========================================================== */

/// <summary>
/// Builds the same ReadingPayload a POST /api/readings takes, so adapter data runs through the exact same
/// parser, alert grading, logging and storage as everything else. Missing values stay missing, and the
/// parser decides if the packet is good enough to keep.
/// </summary>
public static class MTConnectReadingMapper
{
    /// <summary>
    /// Phase only rides along while the machine is running. An idle or down machine isn't in any phase.
    /// </summary>
    public static ReadingPayload ToPayload(MTConnectDeviceSnapshot snapshot, ShiftCounters? shiftCounters)
    {
        MachineStatus status = MTConnectStatusMapper.ToStatus(snapshot.Execution, snapshot.HasFault);

        return new ReadingPayload
        {
            MachineId = snapshot.MachineId,
            SpindleTemperatureCelsius = snapshot.SpindleTemperatureCelsius,
            SpindleLoadPercent = snapshot.SpindleLoadPercent,
            VibrationMillimetersPerSecond = snapshot.VibrationMillimetersPerSecond,
            SpindleSpeedRpm = snapshot.SpindleSpeedRpm == null ? null : (int)Math.Round(snapshot.SpindleSpeedRpm.Value),
            Status = status.ToString(),
            RecordedAtUtc = snapshot.TimestampUtc,
            Phase = status == MachineStatus.Running ? snapshot.Phase : null,
            ShiftPartCount = shiftCounters?.PartCount,
            ShiftScrapCount = shiftCounters?.ScrapCount,
            ShiftCuttingSeconds = shiftCounters == null ? null : Math.Round(shiftCounters.CuttingSeconds, 1),
            ShiftPlannedSeconds = shiftCounters == null ? null : Math.Round(shiftCounters.PlannedSeconds, 1)
        };
    }
}

using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   PAYLOAD PARSER
   The bouncer at the door. Bad packets don't get into the table
   ========================================================== */

/// <summary>
/// Checks every field of an incoming packet against real world limits and builds a MachineReading.
/// It collects ALL the problems instead of quitting on the first one, so the error back to the sender is useful.
/// </summary>
public class PayloadParser : IPayloadParser
{
    // -------- physical limits --------
    // anything outside these isn't a hot machine, it's a broken sensor or garbage data
    public const double MinimumTemperatureCelsius = -40.0;

    public const double MaximumTemperatureCelsius = 250.0;

    public const double MinimumLoadPercent = 0.0;

    public const double MaximumLoadPercent = 150.0;

    public const double MinimumVibration = 0.0;

    public const double MaximumVibration = 100.0;

    public const int MinimumRpm = 0;

    public const int MaximumRpm = 60000;

    // a little clock drift between machines is normal, a packet from next week is not
    public static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(5);

    private readonly TimeProvider _timeProvider;

    public PayloadParser(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Validates the packet and returns either a ready-to-save reading or the full list of errors.
    /// </summary>
    public ParseResult Parse(ReadingPayload? payload)
    {
        List<string> errors = new List<string>();

        if (payload == null)
        {
            errors.Add("Payload body is missing or isn't valid JSON.");
            return ParseResult.Failure(errors);
        }

        // -------- machine id --------
        string machineId = IdentifierRules.Normalize(payload.MachineId);
        if (!IdentifierRules.IsValidMachineId(machineId))
        {
            errors.Add("MachineId is required and can only use lowercase letters, numbers, and dashes (3 to 40 characters).");
        }

        // -------- the gauges --------
        CheckRange(payload.SpindleTemperatureCelsius, "SpindleTemperatureCelsius", MinimumTemperatureCelsius, MaximumTemperatureCelsius, errors);
        CheckRange(payload.SpindleLoadPercent, "SpindleLoadPercent", MinimumLoadPercent, MaximumLoadPercent, errors);
        CheckRange(payload.VibrationMillimetersPerSecond, "VibrationMillimetersPerSecond", MinimumVibration, MaximumVibration, errors);

        if (payload.SpindleSpeedRpm == null)
        {
            errors.Add("SpindleSpeedRpm is required.");
        }
        else if (payload.SpindleSpeedRpm.Value < MinimumRpm || payload.SpindleSpeedRpm.Value > MaximumRpm)
        {
            errors.Add($"SpindleSpeedRpm must be between {MinimumRpm} and {MaximumRpm}.");
        }

        // -------- status --------
        MachineStatus status = MachineStatus.Idle;
        if (string.IsNullOrWhiteSpace(payload.Status))
        {
            errors.Add("Status is required (Running, Idle, or Down).");
        }
        else if (!Enum.TryParse(payload.Status.Trim(), ignoreCase: true, out status) || !Enum.IsDefined(status))
        {
            // Enum.TryParse happily takes "7", so IsDefined keeps numbers from sneaking in
            errors.Add($"Status '{payload.Status}' isn't valid. Use Running, Idle, or Down.");
        }

        // -------- timestamp --------
        DateTimeOffset now = _timeProvider.GetUtcNow();
        DateTimeOffset recordedAtUtc = payload.RecordedAtUtc?.ToUniversalTime() ?? now;
        if (recordedAtUtc > now.Add(AllowedClockSkew))
        {
            errors.Add("RecordedAtUtc is in the future. Check the machine's clock.");
        }

        // -------- optional MTConnect extras --------
        CuttingPhase? phase = null;
        if (!string.IsNullOrWhiteSpace(payload.Phase))
        {
            if (Enum.TryParse(payload.Phase.Trim(), ignoreCase: true, out CuttingPhase parsedPhase) && Enum.IsDefined(parsedPhase)
                && !int.TryParse(payload.Phase.Trim(), out int _))
            {
                phase = parsedPhase;
            }
            else
            {
                errors.Add($"Phase '{payload.Phase}' isn't valid. Use ToolChange, AirCut, Roughing or Finishing.");
            }
        }

        CheckShiftCounters(payload, errors);

        if (errors.Count > 0)
        {
            return ParseResult.Failure(errors);
        }

        MachineReading reading = new MachineReading
        {
            MachineId = machineId,
            ReadingId = ReadingKeyBuilder.BuildRowKey(recordedAtUtc, Guid.NewGuid()),
            SpindleTemperatureCelsius = Math.Round(payload.SpindleTemperatureCelsius!.Value, 2),
            SpindleLoadPercent = Math.Round(payload.SpindleLoadPercent!.Value, 2),
            VibrationMillimetersPerSecond = Math.Round(payload.VibrationMillimetersPerSecond!.Value, 2),
            SpindleSpeedRpm = payload.SpindleSpeedRpm!.Value,
            Status = status,
            RecordedAtUtc = recordedAtUtc,
            Phase = phase,
            ShiftPartCount = payload.ShiftPartCount,
            ShiftScrapCount = payload.ShiftScrapCount,
            ShiftCuttingSeconds = payload.ShiftCuttingSeconds,
            ShiftPlannedSeconds = payload.ShiftPlannedSeconds
        };

        return ParseResult.Success(reading);
    }

    /// <summary>
    /// Shift counters are optional, but if any show up they all have to, and they have to make sense together:
    /// no negatives, scrap can't beat total parts, and the spindle can't cut longer than the shift has run.
    /// </summary>
    private static void CheckShiftCounters(ReadingPayload payload, List<string> errors)
    {
        bool anyPresent = payload.ShiftPartCount != null || payload.ShiftScrapCount != null
            || payload.ShiftCuttingSeconds != null || payload.ShiftPlannedSeconds != null;
        if (!anyPresent)
        {
            return;
        }

        if (payload.ShiftPartCount == null || payload.ShiftScrapCount == null
            || payload.ShiftCuttingSeconds == null || payload.ShiftPlannedSeconds == null)
        {
            errors.Add("Shift counters come as a set: ShiftPartCount, ShiftScrapCount, ShiftCuttingSeconds and ShiftPlannedSeconds.");
            return;
        }

        if (payload.ShiftPartCount < 0 || payload.ShiftScrapCount < 0 || payload.ShiftCuttingSeconds < 0 || payload.ShiftPlannedSeconds < 0)
        {
            errors.Add("Shift counters can't be negative.");
        }

        if (payload.ShiftScrapCount > payload.ShiftPartCount)
        {
            errors.Add("ShiftScrapCount can't be more than ShiftPartCount.");
        }

        // one second of slack for clocks that tick a hair apart
        if (payload.ShiftCuttingSeconds > payload.ShiftPlannedSeconds + 1.0)
        {
            errors.Add("ShiftCuttingSeconds can't be more than ShiftPlannedSeconds.");
        }

        if (double.IsNaN(payload.ShiftCuttingSeconds.Value) || double.IsNaN(payload.ShiftPlannedSeconds.Value))
        {
            errors.Add("Shift times have to be real numbers.");
        }
    }

    /// <summary>
    /// Shared range check so each gauge doesn't need its own copy-pasted if block.
    /// </summary>
    private static void CheckRange(double? value, string fieldName, double minimum, double maximum, List<string> errors)
    {
        if (value == null)
        {
            errors.Add($"{fieldName} is required.");
            return;
        }

        if (double.IsNaN(value.Value) || double.IsInfinity(value.Value))
        {
            errors.Add($"{fieldName} has to be a real number.");
            return;
        }

        if (value.Value < minimum || value.Value > maximum)
        {
            errors.Add($"{fieldName} must be between {minimum} and {maximum}.");
        }
    }
}

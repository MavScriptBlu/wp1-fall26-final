namespace ShopFloorTelemetry.Api.MTConnect;

/* ==========================================================
   MTCONNECT NAMES
   The element and data item names the writer and parser agree on
   ========================================================== */

/// <summary>
/// Standard MTConnect element names, plus the "name" attributes for the two sensor add-ons
/// (spindle temperature and vibration) since most controls don't report those on their own.
/// </summary>
public static class MTConnectNames
{
    public const string StreamsNamespace = "urn:mtconnect.org:MTConnectStreams:2.0";

    public const string DeviceStream = "DeviceStream";

    public const string Execution = "Execution";

    public const string PartCount = "PartCount";

    public const string AccumulatedTime = "AccumulatedTime";

    public const string RotaryVelocity = "RotaryVelocity";

    public const string Load = "Load";

    public const string Temperature = "Temperature";

    public const string Condition = "Condition";

    public const string Fault = "Fault";

    public const string Unavailable = "UNAVAILABLE";

    // name attributes on the data items
    public const string PhaseName = "cycle_phase";

    public const string CuttingTimeName = "cutting_time";

    public const string VibrationName = "spindle_vibration";

    public const string SpindleTemperatureName = "spindle_temperature";
}

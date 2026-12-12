using System.Globalization;
using System.Xml.Linq;

namespace ShopFloorTelemetry.Api.MTConnect;

/* ==========================================================
   MTCONNECT DOCUMENT WRITER
   Turns snapshots into an MTConnectStreams XML doc, like a real agent's /current
   ========================================================== */

/// <summary>
/// Builds the same XML layout a real MTConnect agent serves: one DeviceStream per machine,
/// a controller component (execution, part counts, cutting time, faults) and a spindle component (rpm, load, sensors).
/// </summary>
public static class MTConnectDocumentWriter
{
    private static readonly XNamespace Streams = MTConnectNames.StreamsNamespace;

    /// <summary>
    /// Turns the fake machines into an MTConnect Streams document, close enough to a real Haas agent that the parser can't tell.
    /// </summary>
    public static string Write(IEnumerable<MTConnectDeviceSnapshot> devices, DateTimeOffset createdUtc)
    {
        string created = createdUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

        XElement streams = new XElement(Streams + "Streams",
            devices.Select(device => BuildDevice(device, created)));

        XDocument document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(Streams + "MTConnectStreams",
                new XElement(Streams + "Header",
                    new XAttribute("creationTime", created),
                    new XAttribute("sender", "shop-floor-simulator"),
                    new XAttribute("instanceId", "1"),
                    new XAttribute("version", "2.0")),
                streams));

        return document.Declaration + Environment.NewLine + document.Root;
    }

    private static XElement BuildDevice(MTConnectDeviceSnapshot device, string created)
    {
        string timestamp = device.TimestampUtc?.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture) ?? created;

        XElement controller = new XElement(Streams + "ComponentStream",
            new XAttribute("component", "Controller"), new XAttribute("name", "controller"), new XAttribute("componentId", "cont"),
            new XElement(Streams + "Events",
                Item(MTConnectNames.Execution, "exec", timestamp, device.Execution),
                Item(MTConnectNames.PartCount, "pc_all", timestamp, Number(device.PartCountAll), ("subType", "ALL")),
                Item(MTConnectNames.PartCount, "pc_bad", timestamp, Number(device.PartCountBad), ("subType", "BAD")),
                Item("Message", "phase", timestamp, device.Phase ?? MTConnectNames.Unavailable, ("name", MTConnectNames.PhaseName))),
            new XElement(Streams + "Samples",
                Item(MTConnectNames.AccumulatedTime, "cut_time", timestamp, Number(device.CuttingTimeSeconds), ("name", MTConnectNames.CuttingTimeName))),
            new XElement(Streams + MTConnectNames.Condition,
                device.HasFault
                    ? new XElement(Streams + MTConnectNames.Fault, new XAttribute("dataItemId", "system"), new XAttribute("timestamp", timestamp), new XAttribute("type", "SYSTEM"), "Machine fault")
                    : new XElement(Streams + "Normal", new XAttribute("dataItemId", "system"), new XAttribute("timestamp", timestamp), new XAttribute("type", "SYSTEM"))));

        XElement spindle = new XElement(Streams + "ComponentStream",
            new XAttribute("component", "Rotary"), new XAttribute("name", "spindle"), new XAttribute("componentId", "spindle"),
            new XElement(Streams + "Samples",
                Item(MTConnectNames.RotaryVelocity, "s_rpm", timestamp, Number(device.SpindleSpeedRpm), ("subType", "ACTUAL")),
                Item(MTConnectNames.Load, "s_load", timestamp, Number(device.SpindleLoadPercent)),
                Item(MTConnectNames.Temperature, "s_temp", timestamp, Number(device.SpindleTemperatureCelsius), ("name", MTConnectNames.SpindleTemperatureName)),
                Item("Velocity", "s_vib", timestamp, Number(device.VibrationMillimetersPerSecond), ("name", MTConnectNames.VibrationName))));

        return new XElement(Streams + MTConnectNames.DeviceStream,
            new XAttribute("name", device.MachineId), new XAttribute("uuid", device.MachineId),
            controller, spindle);
    }

    private static XElement Item(string elementName, string dataItemId, string timestamp, string value, params (string Name, string Value)[] extraAttributes)
    {
        XElement element = new XElement(Streams + elementName,
            new XAttribute("dataItemId", dataItemId), new XAttribute("timestamp", timestamp), value);
        foreach ((string Name, string Value) attribute in extraAttributes)
        {
            element.SetAttributeValue(attribute.Name, attribute.Value);
        }

        return element;
    }

    // MTConnect says UNAVAILABLE when a value isn't known, not an empty tag
    private static string Number(double? value) =>
        value == null ? MTConnectNames.Unavailable : value.Value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Number(int? value) =>
        value == null ? MTConnectNames.Unavailable : value.Value.ToString(CultureInfo.InvariantCulture);
}

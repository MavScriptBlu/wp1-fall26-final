using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace ShopFloorTelemetry.Api.MTConnect;

/* ==========================================================
   MTCONNECT STREAM PARSER
   Reads an agent's /current XML back into snapshots
   ========================================================== */

/// <summary>
/// Pulls each DeviceStream's values out of an MTConnectStreams document. It ignores the namespace version
/// (agents ship 1.x and 2.x), treats UNAVAILABLE as "no value", and skips a broken device instead of
/// throwing out the whole document, listing what was wrong in Errors.
/// </summary>
public static class MTConnectStreamParser
{
    /// <summary>
    /// Never throws. Bad XML, empty responses and nameless devices come back as errors so one broken poll can't kill the adapter.
    /// </summary>
    public static MTConnectParseResult Parse(string? xml)
    {
        MTConnectParseResult result = new MTConnectParseResult();
        if (string.IsNullOrWhiteSpace(xml))
        {
            result.Errors.Add("Agent response was empty.");
            return result;
        }

        XDocument document;
        try
        {
            // DTDs off: an agent response never needs one, and they're a classic XML attack door
            XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using StringReader stringReader = new StringReader(xml);
            using XmlReader xmlReader = XmlReader.Create(stringReader, settings);
            document = XDocument.Load(xmlReader);
        }
        catch (XmlException exception)
        {
            result.Errors.Add($"Agent response isn't valid XML: {exception.Message}");
            return result;
        }

        if (document.Root == null || document.Root.Name.LocalName != "MTConnectStreams")
        {
            result.Errors.Add("Agent response isn't an MTConnectStreams document.");
            return result;
        }

        foreach (XElement deviceStream in document.Descendants().Where(element => element.Name.LocalName == MTConnectNames.DeviceStream))
        {
            string? machineId = (string?)deviceStream.Attribute("name");
            if (string.IsNullOrWhiteSpace(machineId))
            {
                result.Errors.Add("Skipped a DeviceStream with no name.");
                continue;
            }

            result.Devices.Add(ParseDevice(machineId.Trim(), deviceStream));
        }

        if (result.Devices.Count == 0 && result.Errors.Count == 0)
        {
            result.Errors.Add("Agent response had no devices in it.");
        }

        return result;
    }

    /// <summary>
    /// One machine's values. Data items are found by element type, with the "name" attribute used for the sensor add-ons.
    /// </summary>
    private static MTConnectDeviceSnapshot ParseDevice(string machineId, XElement deviceStream)
    {
        List<XElement> items = deviceStream.Descendants().ToList();

        return new MTConnectDeviceSnapshot
        {
            MachineId = machineId,
            Execution = TextOf(FirstByType(items, MTConnectNames.Execution)) ?? MTConnectNames.Unavailable,
            HasFault = items.Any(item => item.Name.LocalName == MTConnectNames.Fault
                && item.Parent != null && item.Parent.Name.LocalName == MTConnectNames.Condition),
            Phase = TextOf(FirstByName(items, MTConnectNames.PhaseName)),
            SpindleSpeedRpm = NumberOf(FirstByType(items, MTConnectNames.RotaryVelocity)),
            SpindleLoadPercent = NumberOf(FirstByType(items, MTConnectNames.Load)),
            SpindleTemperatureCelsius = NumberOf(FirstByName(items, MTConnectNames.SpindleTemperatureName)
                ?? FirstByType(items, MTConnectNames.Temperature)),
            VibrationMillimetersPerSecond = NumberOf(FirstByName(items, MTConnectNames.VibrationName)),
            PartCountAll = WholeNumberOf(items.FirstOrDefault(item => item.Name.LocalName == MTConnectNames.PartCount
                && ((string?)item.Attribute("subType") ?? "ALL").Equals("ALL", StringComparison.OrdinalIgnoreCase))),
            PartCountBad = WholeNumberOf(items.FirstOrDefault(item => item.Name.LocalName == MTConnectNames.PartCount
                && ((string?)item.Attribute("subType") ?? string.Empty).Equals("BAD", StringComparison.OrdinalIgnoreCase))),
            CuttingTimeSeconds = NumberOf(FirstByName(items, MTConnectNames.CuttingTimeName)),
            TimestampUtc = TimestampOf(FirstByType(items, MTConnectNames.Execution))
        };
    }

    private static XElement? FirstByType(List<XElement> items, string localName) =>
        items.FirstOrDefault(item => item.Name.LocalName == localName && !item.HasElements);

    private static XElement? FirstByName(List<XElement> items, string nameAttribute) =>
        items.FirstOrDefault(item => string.Equals((string?)item.Attribute("name"), nameAttribute, StringComparison.OrdinalIgnoreCase));

    private static string? TextOf(XElement? element)
    {
        string? text = element?.Value.Trim();
        return string.IsNullOrEmpty(text) || text.Equals(MTConnectNames.Unavailable, StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    private static double? NumberOf(XElement? element)
    {
        string? text = TextOf(element);
        return text != null && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : null;
    }

    private static int? WholeNumberOf(XElement? element)
    {
        double? number = NumberOf(element);
        return number == null ? null : (int)Math.Round(number.Value);
    }

    private static DateTimeOffset? TimestampOf(XElement? element)
    {
        string? text = (string?)element?.Attribute("timestamp");
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset timestamp) ? timestamp.ToUniversalTime() : null;
    }
}

/// <summary>
/// Everything the parser got out of one agent response, plus what it had to skip.
/// </summary>
public class MTConnectParseResult
{
    public List<MTConnectDeviceSnapshot> Devices { get; } = new List<MTConnectDeviceSnapshot>();

    public List<string> Errors { get; } = new List<string>();
}

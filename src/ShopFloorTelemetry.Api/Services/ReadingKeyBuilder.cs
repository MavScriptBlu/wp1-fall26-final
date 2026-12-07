using System.Globalization;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   READING KEY BUILDER
   Makes RowKeys that sort newest first inside a machine's partition
   ========================================================== */

/// <summary>
/// Table Storage sorts RowKeys A to Z, no way to flip it. So we flip the time instead:
/// max ticks minus the reading's ticks, padded to 19 digits. Newest reading = smallest key = first row back.
/// </summary>
public static class ReadingKeyBuilder
{
    private const string TickFormat = "D19";

    /// <summary>
    /// Builds the inverted time RowKey. The short guid tail keeps two packets in the same tick from colliding.
    /// </summary>
    public static string BuildRowKey(DateTimeOffset recordedAtUtc, Guid uniqueTail)
    {
        long invertedTicks = DateTimeOffset.MaxValue.UtcTicks - recordedAtUtc.UtcTicks;
        string tail = uniqueTail.ToString("N").Substring(0, 8);
        return $"{invertedTicks.ToString(TickFormat, CultureInfo.InvariantCulture)}-{tail}";
    }

    /// <summary>
    /// Goes the other way: pulls the original timestamp back out of a RowKey. Handy for sanity checks.
    /// </summary>
    public static bool TryReadTimestamp(string rowKey, out DateTimeOffset recordedAtUtc)
    {
        recordedAtUtc = default;
        if (string.IsNullOrWhiteSpace(rowKey) || rowKey.Length < 19)
        {
            return false;
        }

        string tickPart = rowKey.Substring(0, 19);
        if (!long.TryParse(tickPart, NumberStyles.None, CultureInfo.InvariantCulture, out long invertedTicks))
        {
            return false;
        }

        long originalTicks = DateTimeOffset.MaxValue.UtcTicks - invertedTicks;
        if (originalTicks < DateTimeOffset.MinValue.UtcTicks || originalTicks > DateTimeOffset.MaxValue.UtcTicks)
        {
            return false;
        }

        recordedAtUtc = new DateTimeOffset(originalTicks, TimeSpan.Zero);
        return true;
    }
}

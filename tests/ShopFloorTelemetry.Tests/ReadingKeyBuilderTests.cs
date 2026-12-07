using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   READING KEY BUILDER TESTS
   Makes sure newest-first sorting actually holds up
   ========================================================== */

/// <summary>
/// The whole Table Storage design leans on these keys sorting newest first, so we prove it.
/// </summary>
public class ReadingKeyBuilderTests
{
    [Fact]
    public void BuildRowKey_NewerReading_SortsBeforeOlderReading()
    {
        string olderKey = ReadingKeyBuilder.BuildRowKey(TestData.FrozenNow, Guid.NewGuid());
        string newerKey = ReadingKeyBuilder.BuildRowKey(TestData.FrozenNow.AddMilliseconds(1), Guid.NewGuid());

        Assert.True(string.CompareOrdinal(newerKey, olderKey) < 0);
    }

    [Fact]
    public void BuildRowKey_SameMoment_StillUnique()
    {
        string firstKey = ReadingKeyBuilder.BuildRowKey(TestData.FrozenNow, Guid.NewGuid());
        string secondKey = ReadingKeyBuilder.BuildRowKey(TestData.FrozenNow, Guid.NewGuid());

        Assert.NotEqual(firstKey, secondKey);
    }

    [Fact]
    public void BuildRowKey_IsFixedWidthSoStringSortMatchesTimeSort()
    {
        string earlyKey = ReadingKeyBuilder.BuildRowKey(new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero), Guid.NewGuid());
        string lateKey = ReadingKeyBuilder.BuildRowKey(new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero), Guid.NewGuid());

        Assert.Equal(earlyKey.Length, lateKey.Length);
    }

    [Fact]
    public void TryReadTimestamp_RoundTripsTheOriginalTime()
    {
        string rowKey = ReadingKeyBuilder.BuildRowKey(TestData.FrozenNow, Guid.NewGuid());

        bool worked = ReadingKeyBuilder.TryReadTimestamp(rowKey, out DateTimeOffset recordedAtUtc);

        Assert.True(worked);
        Assert.Equal(TestData.FrozenNow, recordedAtUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("abcdefghijklmnopqrstuvwxyz")]
    public void TryReadTimestamp_GarbageKey_ReturnsFalse(string rowKey)
    {
        Assert.False(ReadingKeyBuilder.TryReadTimestamp(rowKey, out DateTimeOffset _));
    }
}

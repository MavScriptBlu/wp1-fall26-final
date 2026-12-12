using Azure;
using Microsoft.Extensions.Logging.Abstractions;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   STORAGE RETRY POLICY TESTS
   Jittered backoff that retries the blips and gives up on the real problems
   ========================================================== */

/// <summary>
/// The delay is swapped for one that just writes down how long it would have waited,
/// so these run instantly and the waits can be checked.
/// </summary>
public class StorageRetryPolicyTests
{
    private readonly List<TimeSpan> _waits = new List<TimeSpan>();

    private readonly StorageRetryPolicy _policy;

    public StorageRetryPolicyTests()
    {
        _policy = new StorageRetryPolicy(
            NullLogger<StorageRetryPolicy>.Instance,
            (wait, token) =>
            {
                _waits.Add(wait);
                return Task.CompletedTask;
            },
            new Random(7));
    }

    [Fact]
    public async Task ExecuteAsync_TwoBlipsThenSuccess_RetriesTwiceAndFinishes()
    {
        int calls = 0;

        await _policy.ExecuteAsync(token =>
        {
            calls++;
            if (calls < 3)
            {
                throw new RequestFailedException(503, "Server busy");
            }

            return Task.CompletedTask;
        }, "test write", CancellationToken.None);

        Assert.Equal(3, calls);
        Assert.Equal(2, _waits.Count);
    }

    [Fact]
    public async Task ExecuteAsync_KeepsFailing_GivesUpAfterMaximumAttempts()
    {
        int calls = 0;

        await Assert.ThrowsAsync<RequestFailedException>(() => _policy.ExecuteAsync(token =>
        {
            calls++;
            throw new RequestFailedException(429, "Too many requests");
        }, "test write", CancellationToken.None));

        Assert.Equal(StorageRetryPolicy.MaximumAttempts, calls);
        Assert.Equal(StorageRetryPolicy.MaximumAttempts - 1, _waits.Count);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(409)]
    public async Task ExecuteAsync_RealErrors_FailRightAwayWithNoRetry(int status)
    {
        int calls = 0;

        await Assert.ThrowsAsync<RequestFailedException>(() => _policy.ExecuteAsync(token =>
        {
            calls++;
            throw new RequestFailedException(status, "Nope");
        }, "test write", CancellationToken.None));

        Assert.Equal(1, calls);
        Assert.Empty(_waits);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(408, true)]
    [InlineData(429, true)]
    [InlineData(500, true)]
    [InlineData(502, true)]
    [InlineData(503, true)]
    [InlineData(504, true)]
    [InlineData(401, false)]
    [InlineData(412, false)]
    public void IsTransient_OnlyFlagsTheBlips(int status, bool expected)
    {
        Assert.Equal(expected, StorageRetryPolicy.IsTransient(new RequestFailedException(status, "test")));
    }

    [Theory]
    [InlineData(1, 200)]
    [InlineData(2, 400)]
    [InlineData(3, 800)]
    public void GetDelay_DoublesEachTimeWithTenToOneHundredMsOfJitter(int attempt, int baseMilliseconds)
    {
        for (int sample = 0; sample < 50; sample++)
        {
            double milliseconds = _policy.GetDelay(attempt).TotalMilliseconds;
            Assert.InRange(milliseconds, baseMilliseconds + 10, baseMilliseconds + 100);
        }
    }
}

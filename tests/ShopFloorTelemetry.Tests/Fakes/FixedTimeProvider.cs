namespace ShopFloorTelemetry.Tests.Fakes;

/* ==========================================================
   FIXED TIME PROVIDER (TESTS ONLY)
   Freezes the clock so time based checks give the same answer every run
   ========================================================== */

/// <summary>
/// A clock that only moves when the test says so.
/// </summary>
public class FixedTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    public FixedTimeProvider(DateTimeOffset now)
    {
        _now = now;
    }

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan amount) => _now = _now.Add(amount);
}

using Azure;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   STORAGE RETRY POLICY
   Jittered exponential backoff so a storage hiccup isn't a lost reading
   ========================================================== */

/// <summary>
/// Retries a storage call on the errors that usually clear up on their own (throttling, timeouts, 5xx).
/// Wait = 2^attempt x 100ms plus 10 to 100ms of random jitter, so a bunch of writers don't all retry in lockstep.
/// Anything else (like a 404 or 409) goes straight back up, retrying those just wastes time.
/// </summary>
public class StorageRetryPolicy
{
    public const int MaximumAttempts = 4;

    private static readonly int[] TransientStatusCodes = { 0, 408, 429, 500, 502, 503, 504 };

    private readonly ILogger<StorageRetryPolicy> _logger;

    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    private readonly Random _random;

    public StorageRetryPolicy(ILogger<StorageRetryPolicy> logger)
        : this(logger, Task.Delay, Random.Shared)
    {
    }

    /// <summary>
    /// Tests pass a fake delay and a seeded Random so nothing actually sleeps.
    /// </summary>
    public StorageRetryPolicy(ILogger<StorageRetryPolicy> logger, Func<TimeSpan, CancellationToken, Task> delay, Random random)
    {
        _logger = logger;
        _delay = delay;
        _random = random;
    }

    /// <summary>
    /// The blips worth waiting out: timeouts, throttling and 5xx. Anything else is a real problem and fails right away.
    /// </summary>
    public static bool IsTransient(RequestFailedException exception) => TransientStatusCodes.Contains(exception.Status);

    /// <summary>
    /// How long to wait before the next try. attempt starts at 1.
    /// </summary>
    public TimeSpan GetDelay(int attempt)
    {
        double backoffMilliseconds = Math.Pow(2, attempt) * 100.0;
        int jitterMilliseconds = _random.Next(10, 101);
        return TimeSpan.FromMilliseconds(backoffMilliseconds + jitterMilliseconds);
    }

    /// <summary>
    /// Runs the storage call, and on a blip waits and tries again, up to MaximumAttempts total.
    /// The jitter keeps a bunch of writers from all retrying at the exact same moment.
    /// </summary>
    public async Task ExecuteAsync(Func<CancellationToken, Task> operation, string operationName, CancellationToken cancellationToken)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await operation(cancellationToken);
                return;
            }
            catch (RequestFailedException exception) when (IsTransient(exception) && attempt < MaximumAttempts)
            {
                TimeSpan wait = GetDelay(attempt);
                _logger.LogWarning("Transient storage error {StatusCode} on {Operation}, retry {Attempt} of {MaximumRetries} in {DelayMilliseconds} ms",
                    exception.Status, operationName, attempt, MaximumAttempts - 1, (int)wait.TotalMilliseconds);
                await _delay(wait, cancellationToken);
            }
        }
    }
}

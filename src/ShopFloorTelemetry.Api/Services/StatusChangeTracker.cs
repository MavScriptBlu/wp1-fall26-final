using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   STATUS CHANGE TRACKER
   Remembers when each machine last switched between running, idle and down
   ========================================================== */

/// <summary>
/// Every accepted reading passes through Track. When the status changes, the clock restarts at that
/// reading's time, so the dashboard can say "Down 14 min". Kept in memory: the app runs one replica,
/// and after a restart it just counts from the first reading it sees.
/// </summary>
public class StatusChangeTracker
{
    private readonly Dictionary<string, StatusSince> _statusByMachine = new Dictionary<string, StatusSince>(StringComparer.OrdinalIgnoreCase);

    private readonly object _lock = new object();

    /// <summary>
    /// Restarts the clock only when the status actually changes, so "Down 14 min" counts from the moment it went down.
    /// </summary>
    public void Track(string machineId, MachineStatus status, DateTimeOffset recordedAtUtc)
    {
        lock (_lock)
        {
            bool known = _statusByMachine.TryGetValue(machineId, out StatusSince? current);

            // a packet that shows up late (older than the one we already have) can't rewrite history
            if (known && recordedAtUtc < current!.LastSeenUtc)
            {
                return;
            }

            _statusByMachine[machineId] = known && current!.Status == status
                ? current with { LastSeenUtc = recordedAtUtc }
                : new StatusSince(status, recordedAtUtc, recordedAtUtc);
        }
    }

    /// <summary>
    /// When the machine's current status started, or null if this app hasn't seen it yet.
    /// </summary>
    public DateTimeOffset? GetStatusSince(string machineId, MachineStatus currentStatus)
    {
        lock (_lock)
        {
            return _statusByMachine.TryGetValue(machineId, out StatusSince? current) && current.Status == currentStatus
                ? current.SinceUtc
                : null;
        }
    }

    private sealed record StatusSince(MachineStatus Status, DateTimeOffset SinceUtc, DateTimeOffset LastSeenUtc);
}

using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Tests.Fakes;

/* ==========================================================
   IN-MEMORY TELEMETRY REPOSITORY (TESTS ONLY)
   Stand-in for Table Storage so tests run fast with no cloud
   ========================================================== */

/// <summary>
/// Fake repository that copies the real one's rules: newest reading first, ids unique,
/// delete of a missing row returns false. The live app never touches this.
/// </summary>
public class InMemoryTelemetryRepository : ITelemetryRepository
{
    private readonly object _lock = new object();

    public Dictionary<string, Machine> Machines { get; } = new Dictionary<string, Machine>();

    public List<MachineReading> Readings { get; } = new List<MachineReading>();

    public bool IsReachable { get; set; } = true;

    public Task EnsureStorageReadyAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<bool> PingAsync(CancellationToken cancellationToken) => Task.FromResult(IsReachable);

    public Task<List<Machine>> GetMachinesAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(Machines.Values.OrderBy(machine => machine.MachineId).ToList());
        }
    }

    public Task<Machine?> GetMachineAsync(string machineId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            Machines.TryGetValue(machineId, out Machine? machine);
            return Task.FromResult(machine);
        }
    }

    public Task<bool> AddMachineAsync(Machine machine, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(Machines.TryAdd(machine.MachineId, machine));
        }
    }

    public Task<bool> UpdateMachineAsync(Machine machine, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (!Machines.ContainsKey(machine.MachineId))
            {
                return Task.FromResult(false);
            }

            Machines[machine.MachineId] = machine;
            return Task.FromResult(true);
        }
    }

    public Task<bool> DeleteMachineAsync(string machineId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(Machines.Remove(machineId));
        }
    }

    public Task AddReadingAsync(MachineReading reading, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            Readings.Add(reading);
        }

        return Task.CompletedTask;
    }

    public Task<List<MachineReading>> GetRecentReadingsAsync(string machineId, int take, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            // ordinal sort on ReadingId = same order Table Storage gives back
            List<MachineReading> readings = Readings
                .Where(reading => reading.MachineId == machineId)
                .OrderBy(reading => reading.ReadingId, StringComparer.Ordinal)
                .Take(take)
                .ToList();
            return Task.FromResult(readings);
        }
    }

    public Task<MachineReading?> GetReadingAsync(string machineId, string readingId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            MachineReading? reading = Readings.FirstOrDefault(item => item.MachineId == machineId && item.ReadingId == readingId);
            return Task.FromResult(reading);
        }
    }

    public Task<bool> UpdateReadingAsync(MachineReading reading, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            int index = Readings.FindIndex(item => item.MachineId == reading.MachineId && item.ReadingId == reading.ReadingId);
            if (index < 0)
            {
                return Task.FromResult(false);
            }

            Readings[index] = reading;
            return Task.FromResult(true);
        }
    }

    public Task<bool> DeleteReadingAsync(string machineId, string readingId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            int removed = Readings.RemoveAll(item => item.MachineId == machineId && item.ReadingId == readingId);
            return Task.FromResult(removed > 0);
        }
    }

    public Task<int> DeleteAllReadingsAsync(string machineId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(Readings.RemoveAll(item => item.MachineId == machineId));
        }
    }
}

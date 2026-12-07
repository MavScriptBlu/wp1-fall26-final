using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Data;

/* ==========================================================
   TELEMETRY REPOSITORY CONTRACT
   The only door to storage. Swap Table Storage out and nothing else notices
   ========================================================== */

/// <summary>
/// Every read and write the app does goes through here. The live app uses Table Storage,
/// the tests plug in a fake, and nobody above this line knows or cares which one they got.
/// </summary>
public interface ITelemetryRepository
{
    // -------- setup and health --------
    Task EnsureStorageReadyAsync(CancellationToken cancellationToken);
    Task<bool> PingAsync(CancellationToken cancellationToken);

    // -------- machines --------
    Task<List<Machine>> GetMachinesAsync(CancellationToken cancellationToken);
    Task<Machine?> GetMachineAsync(string machineId, CancellationToken cancellationToken);
    Task<bool> AddMachineAsync(Machine machine, CancellationToken cancellationToken);
    Task<bool> UpdateMachineAsync(Machine machine, CancellationToken cancellationToken);
    Task<bool> DeleteMachineAsync(string machineId, CancellationToken cancellationToken);

    // -------- readings --------
    Task AddReadingAsync(MachineReading reading, CancellationToken cancellationToken);
    Task<List<MachineReading>> GetRecentReadingsAsync(string machineId, int take, CancellationToken cancellationToken);
    Task<MachineReading?> GetReadingAsync(string machineId, string readingId, CancellationToken cancellationToken);
    Task<bool> UpdateReadingAsync(MachineReading reading, CancellationToken cancellationToken);
    Task<bool> DeleteReadingAsync(string machineId, string readingId, CancellationToken cancellationToken);
    Task<int> DeleteAllReadingsAsync(string machineId, CancellationToken cancellationToken);
}

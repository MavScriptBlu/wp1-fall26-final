using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   STORAGE INITIALIZER
   Runs once at startup: make the tables, park the starter machines
   ========================================================== */

/// <summary>
/// Gets storage ready before traffic shows up. If storage is down it logs an Error and lets the app
/// keep booting, so /health can report Unhealthy instead of the whole site just crashing.
/// </summary>
public class StorageInitializer : IHostedService
{
    // the shop floor we're pretending to watch. ids double as Table Storage keys
    public static readonly IReadOnlyList<Machine> StarterMachines = new List<Machine>
    {
        new Machine { MachineId = "haas-vf2-01", DisplayName = "Haas VF-2", MachineType = "3-Axis Vertical Mill", Location = "Cell A" },
        new Machine { MachineId = "haas-umc750-01", DisplayName = "Haas UMC-750", MachineType = "5-Axis Mill", Location = "Cell A" },
        new Machine { MachineId = "haas-st20-01", DisplayName = "Haas ST-20", MachineType = "CNC Lathe", Location = "Cell B" },
        new Machine { MachineId = "dmg-dmu50-01", DisplayName = "DMG MORI DMU 50", MachineType = "5-Axis Mill", Location = "Cell C" }
    };

    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger<StorageInitializer> _logger;

    public StorageInitializer(IServiceScopeFactory scopeFactory, ILogger<StorageInitializer> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Creates tables and seeds any starter machine that isn't there yet. Never overwrites edits.
    /// </summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        ITelemetryRepository repository = scope.ServiceProvider.GetRequiredService<ITelemetryRepository>();

        try
        {
            await repository.EnsureStorageReadyAsync(cancellationToken);

            List<Machine> existing = await repository.GetMachinesAsync(cancellationToken);
            if (existing.Count > 0)
            {
                _logger.LogInformation("Found {MachineCount} machine(s) already registered, skipping seed", existing.Count);
                return;
            }

            foreach (Machine machine in StarterMachines)
            {
                await repository.AddMachineAsync(machine, cancellationToken);
            }

            _logger.LogInformation("Seeded {MachineCount} starter machines into empty storage", StarterMachines.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Storage setup failed at startup, storage settings look wrong or unreachable");
        }
    }

    /// <summary>
    /// Nothing to clean up on shutdown.
    /// </summary>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

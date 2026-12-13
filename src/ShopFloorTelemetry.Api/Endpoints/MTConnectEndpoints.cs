using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.MTConnect;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Api.Endpoints;

/* ==========================================================
   MTCONNECT ENDPOINTS
   The fake agent: serves the simulated machines as MTConnect XML
   ========================================================== */

/// <summary>
/// GET /mtconnect/current answers like a real MTConnect agent's /current, one DeviceStream per registered machine.
/// The adapter reads it over HTTP, the same way it would read a real agent on the shop network.
/// </summary>
public static class MTConnectEndpoints
{
    /// <summary>
    /// GET /mtconnect/current, my fake MTConnect agent. It 404s when the simulator is off so nobody mistakes it for real machines.
    /// </summary>
    public static IEndpointRouteBuilder MapMTConnectEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/mtconnect/current", async (ShopFloorSimulator simulator, ITelemetryRepository repository,
            TimeProvider timeProvider, CancellationToken cancellationToken) =>
        {
            if (!simulator.IsEnabled)
            {
                return Results.NotFound();
            }

            List<Machine> machines = await repository.GetMachinesAsync(cancellationToken);
            List<MTConnectDeviceSnapshot> snapshots = simulator.GetSnapshots(machines.Select(machine => machine.MachineId));
            string xml = MTConnectDocumentWriter.Write(snapshots, timeProvider.GetUtcNow());
            return Results.Text(xml, "application/xml");
        }).WithTags("MTConnect").WithSummary("The fake machines as an MTConnect Streams document (404 when the simulator is off)");

        return routes;
    }
}

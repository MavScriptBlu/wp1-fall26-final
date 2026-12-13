using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Api.Endpoints;

/* ==========================================================
   DASHBOARD ENDPOINTS
   What the live board polls every few seconds
   ========================================================== */

/// <summary>
/// /api/dashboard gives one tile per machine, /api/thresholds tells the gauges where to turn yellow and red.
/// </summary>
public static class DashboardEndpoints
{
    /// <summary>
    /// GET /api/dashboard for the cards and GET /api/thresholds so the page colors gauges with the same lines the server grades with.
    /// </summary>
    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/dashboard", async (ITelemetryService telemetryService, CancellationToken cancellationToken) =>
        {
            List<DashboardTile> tiles = await telemetryService.GetDashboardAsync(cancellationToken);
            return Results.Ok(tiles);
        }).WithTags("Dashboard").WithSummary("One tile per machine with its latest reading and OEE");

        // the front end reads the same numbers the server grades with, so colors never disagree
        routes.MapGet("/api/thresholds", (IOptions<AlertThresholdOptions> thresholds) => Results.Ok(thresholds.Value))
            .WithTags("Dashboard").WithSummary("The alert lines the dashboard colors gauges with");

        return routes;
    }
}

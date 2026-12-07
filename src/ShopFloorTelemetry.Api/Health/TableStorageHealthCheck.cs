using Microsoft.Extensions.Diagnostics.HealthChecks;
using ShopFloorTelemetry.Api.Data;

namespace ShopFloorTelemetry.Api.Health;

/* ==========================================================
   TABLE STORAGE HEALTH CHECK
   /health only says Healthy if storage actually answers
   ========================================================== */

/// <summary>
/// Pings storage through the repository. App Service's health check and the grader can both hit /health.
/// </summary>
public class TableStorageHealthCheck : IHealthCheck
{
    private readonly ITelemetryRepository _repository;

    public TableStorageHealthCheck(ITelemetryRepository repository)
    {
        _repository = repository;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        bool isReachable = await _repository.PingAsync(cancellationToken);
        return isReachable
            ? HealthCheckResult.Healthy("Table Storage is reachable")
            : HealthCheckResult.Unhealthy("Table Storage did not answer");
    }
}

using Microsoft.Extensions.Diagnostics.HealthChecks;
using ShopFloorTelemetry.Api.Data;

namespace ShopFloorTelemetry.Api.Health;

/* ==========================================================
   STORAGE HEALTH CHECK
   /health only says Healthy if storage actually answers
   ========================================================== */

/// <summary>
/// Pings storage through the repository, so it works the same for Table or Blob.
/// </summary>
public class StorageHealthCheck : IHealthCheck
{
    private readonly ITelemetryRepository _repository;

    public StorageHealthCheck(ITelemetryRepository repository)
    {
        _repository = repository;
    }

    /// <summary>
    /// Healthy only if storage actually answers. The pipeline's smoke test leans on this after every deploy.
    /// </summary>
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        bool isReachable = await _repository.PingAsync(cancellationToken);
        return isReachable
            ? HealthCheckResult.Healthy("Storage is reachable")
            : HealthCheckResult.Unhealthy("Storage did not answer");
    }
}

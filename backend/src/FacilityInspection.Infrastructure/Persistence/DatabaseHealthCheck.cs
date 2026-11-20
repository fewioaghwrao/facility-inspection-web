using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FacilityInspection.Infrastructure.Persistence;

/// <summary>/health/ready 用。詳細なエラー内容は返さない。</summary>
public sealed class DatabaseHealthCheck(InspectionDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("database unavailable");
        }
#pragma warning disable CA1031 // ヘルスチェックはすべての例外を Unhealthy として扱う
        catch (Exception)
#pragma warning restore CA1031
        {
            return HealthCheckResult.Unhealthy("database unavailable");
        }
    }
}

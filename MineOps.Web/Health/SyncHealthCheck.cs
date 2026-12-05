using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MineOps.Domain.Enums;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Web.Health;

public sealed class SyncHealthCheck : IHealthCheck
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SyncHealthCheck(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
            var failed = await db.SyncQueue.CountAsync(x => x.Status == SyncStatus.Failed, cancellationToken);
            var conflicts = await db.SyncQueue.CountAsync(x => x.Status == SyncStatus.Conflict, cancellationToken);
            var pending = await db.SyncQueue.CountAsync(x => x.Status == SyncStatus.Pending, cancellationToken);

            return failed > 0 || conflicts > 0
                ? HealthCheckResult.Degraded(
                    $"{failed} sync item(s) failed, {conflicts} conflict(s); {pending} pending.")
                : HealthCheckResult.Healthy($"{pending} sync item(s) pending.");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Sync queue check failed.", exception);
        }
    }
}

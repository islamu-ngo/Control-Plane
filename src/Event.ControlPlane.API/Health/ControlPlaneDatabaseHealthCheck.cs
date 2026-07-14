// ABOUTME: Verifies PostgreSQL connectivity and that the dedicated migrator applied the current schema.
// ABOUTME: Reports only coarse readiness so database details never enter health responses.

using Event.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Event.ControlPlane.API.Health;

internal sealed class ControlPlaneDatabaseHealthCheck(
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            if (!await dbContext.Database.CanConnectAsync(cancellationToken))
            {
                return HealthCheckResult.Unhealthy("Control Plane database is unavailable.");
            }

            var pendingMigrations = await dbContext.Database.GetPendingMigrationsAsync(cancellationToken);
            return pendingMigrations.Any()
                ? HealthCheckResult.Unhealthy("Control Plane database migration is pending.")
                : HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Control Plane database readiness failed.");
        }
    }
}

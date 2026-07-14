// ABOUTME: Reports migration job readiness without exposing database or exception details.
// ABOUTME: Lets orchestration distinguish running, completed, and failed schema application.

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Event.ControlPlane.MigrationService;

internal sealed class MigrationStateHealthCheck(MigrationState state) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken)
    {
        var result = state.Status switch
        {
            MigrationRunStatus.Pending => HealthCheckResult.Degraded("Migration has not started."),
            MigrationRunStatus.Running => HealthCheckResult.Degraded("Migration is running."),
            MigrationRunStatus.Succeeded => HealthCheckResult.Healthy("Migration completed."),
            MigrationRunStatus.Failed => HealthCheckResult.Unhealthy("Migration failed."),
            _ => HealthCheckResult.Unhealthy("Migration state is unknown.")
        };

        return Task.FromResult(result);
    }
}

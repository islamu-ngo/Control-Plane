// ABOUTME: Probes Svix reachability with fixed non-sensitive application and event identifiers.
// ABOUTME: Reports provider outages as degraded while durable publications remain queued.

using Event.ControlPlane.Application.Webhooks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Event.ControlPlane.API.Health;

internal sealed class SvixHealthCheck(
    ISvixMessagePublisher publisher,
    ILogger<SvixHealthCheck> logger) : IHealthCheck
{
    private static readonly Guid ProbeEventId = Guid.Parse("01900000-0000-7000-8000-000000000001");

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            SvixReconciliationResult result = await publisher.ReconcileAsync(
                new SvixReconcileRequest("control-plane-readiness", ProbeEventId),
                cancellationToken);
            return result.Outcome switch
            {
                SvixReconciliationOutcome.Found or SvixReconciliationOutcome.NotFound =>
                    HealthCheckResult.Healthy(),
                SvixReconciliationOutcome.Unavailable => Degraded(),
                _ => HealthCheckResult.Unhealthy("Svix publication readiness failed.")
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Svix publication readiness failed with {ExceptionType}.",
                exception.GetType().Name);
            return Degraded();
        }
    }

    private static HealthCheckResult Degraded() =>
        HealthCheckResult.Degraded("Svix publication is unavailable; durable events remain queued.");
}

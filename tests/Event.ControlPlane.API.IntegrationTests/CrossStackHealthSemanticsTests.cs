// ABOUTME: Verifies dependency-specific worker gates and degraded Svix readiness semantics.
// ABOUTME: Keeps mandatory outages fail-closed without exposing provider or secret details.

using Event.ControlPlane.API.Health;
using Event.ControlPlane.Application.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class CrossStackHealthSemanticsTests
{
    [Test]
    public async Task Workers_ClaimOnlyWhenEveryRequiredDependencyIsHealthy()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHealthChecks()
            .AddCheck("control-plane-database", () => HealthCheckResult.Healthy())
            .AddCheck("protected-storage", () => HealthCheckResult.Healthy())
            .AddCheck("svix-publication", () => HealthCheckResult.Degraded())
            .AddCheck("coolify-connections", () => HealthCheckResult.Degraded());
        await using ServiceProvider provider = services.BuildServiceProvider();
        var gate = new ControlPlaneWorkerReadinessGate(
            provider.GetRequiredService<HealthCheckService>());

        await Assert.That(await gate.CanClaimAsync(
            ControlPlaneWorkerState.RegistrationCleanup,
            CancellationToken.None)).IsTrue();
        await Assert.That(await gate.CanClaimAsync(
            ControlPlaneWorkerState.CredentialFileCleanup,
            CancellationToken.None)).IsTrue();
        await Assert.That(await gate.CanClaimAsync(
            ControlPlaneWorkerState.WebhookPublications,
            CancellationToken.None)).IsFalse();
        await Assert.That(await gate.CanClaimAsync(
            ControlPlaneWorkerState.Operations,
            CancellationToken.None)).IsFalse();
    }

    [Test]
    public async Task SvixReadiness_IsHealthyWhenReachableAndDegradedWhenUnavailable()
    {
        var reachable = new SvixHealthCheck(
            new TestPublisher(SvixReconciliationOutcome.NotFound),
            NullLogger<SvixHealthCheck>.Instance);
        HealthCheckResult reachableResult = await reachable.CheckHealthAsync(
            new HealthCheckContext(),
            CancellationToken.None);
        await Assert.That(reachableResult.Status).IsEqualTo(HealthStatus.Healthy);

        var unavailable = new SvixHealthCheck(
            new TestPublisher(SvixReconciliationOutcome.Unavailable),
            NullLogger<SvixHealthCheck>.Instance);
        HealthCheckResult unavailableResult = await unavailable.CheckHealthAsync(
            new HealthCheckContext(),
            CancellationToken.None);
        await Assert.That(unavailableResult.Status).IsEqualTo(HealthStatus.Degraded);
        await Assert.That(unavailableResult.Description)
            .IsEqualTo("Svix publication is unavailable; durable events remain queued.");
        await Assert.That(unavailableResult.Data).IsEmpty();
        await Assert.That(unavailableResult.Exception).IsNull();
    }

    private sealed class TestPublisher(SvixReconciliationOutcome outcome) : ISvixMessagePublisher
    {
        public Task<SvixPublishResult> PublishAsync(
            SvixPublishRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SvixReconciliationResult> ReconcileAsync(
            SvixReconcileRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new SvixReconciliationResult(outcome, null, null));

        public Task<SvixApplicationResult> EnsureApplicationAsync(
            SvixEnsureApplicationRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SvixPortalAccessResult> CreatePortalAccessAsync(
            SvixPortalAccessRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

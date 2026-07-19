// ABOUTME: Provides secret-free readiness for protected storage, provider metadata, workers, and Event freshness.
// ABOUTME: Uses bounded database probes and coarse health results without returning identifiers or secret material.

using System.Collections.Concurrent;
using System.Collections.Frozen;
using Event.ControlPlane.API.ManagedInstances;
using Event.ControlPlane.API.Onboarding;
using Event.ControlPlane.API.Operations;
using Event.ControlPlane.API.Security;
using Event.ControlPlane.API.Webhooks;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;
using Event.ControlPlane.Domain.Security;
using Event.ControlPlane.Domain.Webhooks;
using Event.ControlPlane.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.Health;

internal sealed record WorkerHeartbeat(
    bool Enabled,
    TimeSpan PollInterval,
    DateTimeOffset ObservedAt,
    bool LastIterationSucceeded,
    bool InFlight);

internal sealed class ControlPlaneWorkerState
{
    public const string Operations = "operations";
    public const string RegistrationCleanup = "registration-cleanup";
    public const string WebhookPublications = "webhook-publication";
    public const string CredentialFileCleanup = "credential-file-cleanup";

    private readonly ConcurrentDictionary<string, WorkerHeartbeat> _heartbeats =
        new(StringComparer.Ordinal);

    public void Report(
        string worker,
        bool enabled,
        TimeSpan pollInterval,
        bool succeeded,
        bool inFlight = false) =>
        _heartbeats[worker] = new(
            enabled,
            pollInterval,
            DateTimeOffset.UtcNow,
            succeeded,
            inFlight);

    public WorkerHeartbeat? Get(string worker) =>
        _heartbeats.TryGetValue(worker, out var heartbeat) ? heartbeat : null;
}

internal sealed class ControlPlaneWorkerReadinessGate(HealthCheckService healthChecks)
{
    private static readonly FrozenSet<string> SharedDependencies =
        new[] { "control-plane-database", "protected-storage" }
            .ToFrozenSet(StringComparer.Ordinal);
    private static readonly FrozenSet<string> OperationDependencies =
        new[] { "control-plane-database", "protected-storage", "coolify-connections" }
            .ToFrozenSet(StringComparer.Ordinal);
    private static readonly FrozenSet<string> WebhookDependencies =
        new[] { "control-plane-database", "protected-storage", "svix-publication" }
            .ToFrozenSet(StringComparer.Ordinal);

    public async Task<bool> CanClaimAsync(string worker, CancellationToken cancellationToken)
    {
        FrozenSet<string> required = worker switch
        {
            ControlPlaneWorkerState.Operations => OperationDependencies,
            ControlPlaneWorkerState.WebhookPublications => WebhookDependencies,
            _ => SharedDependencies
        };
        var report = await healthChecks.CheckHealthAsync(
            registration => required.Contains(registration.Name),
            cancellationToken);
        return required.All(name => report.Entries.TryGetValue(name, out HealthReportEntry entry)
            && entry.Status == HealthStatus.Healthy);
    }
}

internal sealed class ProtectedStorageHealthCheck(
    IDataProtectionProvider dataProtectionProvider,
    IConfiguration configuration) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var keyDirectory = RequiredDirectory("CredentialProtection:KeyDirectory");
            var credentialDirectory = RequiredDirectory("CredentialProtection:CredentialDirectory");
            var protector = dataProtectionProvider.CreateProtector("Health", "ProtectedStorage", "v1");
            var plaintext = "control-plane-health"u8.ToArray();
            var protectedPayload = protector.Protect(plaintext);
            var roundTrip = protector.Unprotect(protectedPayload);
            if (!roundTrip.AsSpan().SequenceEqual(plaintext)
                || !keyDirectory.EnumerateFiles("key-*.xml").Any())
            {
                return Unavailable();
            }

            var probePath = Path.Combine(
                credentialDirectory.FullName,
                $"health-{Guid.CreateVersion7():N}.probe");
            try
            {
                await File.WriteAllBytesAsync(probePath, protectedPayload, cancellationToken);
                var persisted = await File.ReadAllBytesAsync(probePath, cancellationToken);
                return persisted.AsSpan().SequenceEqual(protectedPayload)
                    ? HealthCheckResult.Healthy()
                    : Unavailable();
            }
            finally
            {
                File.Delete(probePath);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Unavailable();
        }
    }

    private DirectoryInfo RequiredDirectory(string key)
    {
        var path = configuration[key];
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            throw new InvalidOperationException("Protected storage is not configured.");
        }

        return new DirectoryInfo(path);
    }

    private static HealthCheckResult Unavailable() =>
        HealthCheckResult.Unhealthy("Protected storage readiness failed.");
}

internal sealed class CoolifyConnectionHealthCheck(
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory,
    IConnectorCredentialStore credentialStore) : IHealthCheck
{
    private const int MaximumConnections = 20;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            var connections = await dbContext.InfrastructureConnections
                .AsNoTracking()
                .Where(connection => connection.Status == InfrastructureConnectionStatus.Enabled)
                .OrderBy(connection => connection.CreatedAt)
                .Take(MaximumConnections + 1)
                .ToArrayAsync(cancellationToken);
            if (connections.Length == 0)
            {
                return HealthCheckResult.Degraded("No enabled Coolify connection is configured.");
            }

            if (connections.Length > MaximumConnections
                || connections.Any(connection => connection.LastValidationSucceeded != true
                    || connection.CapabilitySnapshotVersion is null))
            {
                return Unavailable();
            }

            foreach (var connection in connections)
            {
                var available = await credentialStore.UseAsync(
                    new ConnectorCredentialReference(connection.RequireCredentialReference()),
                    (_, _) => Task.FromResult(true),
                    cancellationToken);
                if (!available)
                {
                    return Unavailable();
                }
            }

            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Unavailable();
        }
    }

    private static HealthCheckResult Unavailable() =>
        HealthCheckResult.Unhealthy("Enabled Coolify connection readiness failed.");
}

internal sealed class ManagedInstanceFreshnessHealthCheck(
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory) : IHealthCheck
{
    private static readonly TimeSpan MaximumObservationAge = TimeSpan.FromMinutes(2);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var cutoff = DateTimeOffset.UtcNow.Subtract(MaximumObservationAge);
            await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            var stale = await dbContext.ManagedEventInstances
                .AsNoTracking()
                .Where(instance => instance.RegistrationState == InstanceRegistrationState.Registered
                    && instance.TrustState == InstanceTrustState.Trusted)
                .AnyAsync(instance => !dbContext.InstanceSnapshots.Any(snapshot =>
                    snapshot.ManagedEventInstanceId == instance.Id
                    && snapshot.ObservedAt > cutoff), cancellationToken);
            return stale
                ? HealthCheckResult.Degraded("A managed Event observation is stale or unavailable.")
                : HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Managed Event freshness readiness failed.");
        }
    }
}

internal sealed class ControlPlaneWorkerHealthCheck(
    ControlPlaneWorkerState workerState,
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory,
    IOptions<OperationRunnerOptions> operationOptions,
    IOptions<OutboundWebhookPublicationWorkerOptions> webhookOptions,
    IOptions<RegistrationChallengeCleanupWorkerOptions> cleanupOptions,
    IOptions<CredentialFileIntentWorkerOptions> credentialCleanupOptions) : IHealthCheck
{
    private const int BacklogProbeLimit = 100;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        if (!IsCurrent(ControlPlaneWorkerState.Operations, operationOptions.Value.Enabled, now)
            || !IsCurrent(ControlPlaneWorkerState.WebhookPublications, webhookOptions.Value.Enabled, now)
            || !IsCurrent(ControlPlaneWorkerState.RegistrationCleanup, cleanupOptions.Value.Enabled, now)
            || !IsCurrent(
                ControlPlaneWorkerState.CredentialFileCleanup,
                credentialCleanupOptions.Value.Enabled,
                now))
        {
            return HealthCheckResult.Unhealthy("A durable worker heartbeat is unavailable.");
        }

        try
        {
            await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            var operations = await dbContext.ProvisioningOperations
                .AsNoTracking()
                .Where(operation =>
                    (operation.Status == ProvisioningOperationStatus.Pending
                        || operation.Status == ProvisioningOperationStatus.Running
                            && operation.LeaseExpiresAt <= now)
                    && (operation.NextAttemptAt == null || operation.NextAttemptAt <= now))
                .Take(BacklogProbeLimit)
                .CountAsync(cancellationToken);
            var publications = await dbContext.OutboundWebhookPublications
                .AsNoTracking()
                .Where(publication => publication.Status == OutboundWebhookPublicationStatus.Pending
                    || publication.Status == OutboundWebhookPublicationStatus.RetryScheduled
                        && publication.NextAttemptAt <= now
                    || publication.Status == OutboundWebhookPublicationStatus.Claimed
                        && publication.ClaimExpiresAt <= now
                    || publication.Status == OutboundWebhookPublicationStatus.Ambiguous
                        && publication.NextAttemptAt <= now)
                .Take(BacklogProbeLimit)
                .CountAsync(cancellationToken);
            var cleanups = await dbContext.RegistrationChallenges
                .AsNoTracking()
                .Where(challenge =>
                    challenge.CleanupState == RegistrationChallengeCleanupState.Pending
                        && challenge.NextCleanupAttemptAt <= now
                    || challenge.CleanupState == RegistrationChallengeCleanupState.NotRequired
                        && (challenge.Status == RegistrationChallengeStatus.Active
                                && challenge.ExpiresAt <= now
                            || challenge.Status == RegistrationChallengeStatus.Consumed
                            || challenge.Status == RegistrationChallengeStatus.Expired
                            || challenge.Status == RegistrationChallengeStatus.AttemptsExhausted))
                .Take(BacklogProbeLimit)
                .CountAsync(cancellationToken);
            var credentialCleanups = await dbContext.CredentialFileIntents
                .AsNoTracking()
                .Where(intent => intent.DueAt <= now
                    && (intent.Status == CredentialFileIntentStatus.Pending
                        || intent.Status == CredentialFileIntentStatus.Claimed
                            && intent.ClaimExpiresAt <= now))
                .Take(BacklogProbeLimit)
                .CountAsync(cancellationToken);
            ControlPlaneTelemetry.RecordBacklog(ControlPlaneWorkerState.Operations, operations);
            ControlPlaneTelemetry.RecordBacklog(
                ControlPlaneWorkerState.WebhookPublications,
                publications);
            ControlPlaneTelemetry.RecordBacklog(ControlPlaneWorkerState.RegistrationCleanup, cleanups);
            ControlPlaneTelemetry.RecordBacklog(
                ControlPlaneWorkerState.CredentialFileCleanup,
                credentialCleanups);
            return operations >= BacklogProbeLimit
                || publications >= BacklogProbeLimit
                || cleanups >= BacklogProbeLimit
                || credentialCleanups >= BacklogProbeLimit
                    ? HealthCheckResult.Degraded("A durable worker backlog reached the readiness probe bound.")
                    : HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Durable worker backlog readiness failed.");
        }
    }

    private bool IsCurrent(string worker, bool enabled, DateTimeOffset now)
    {
        if (!enabled)
        {
            return true;
        }

        var heartbeat = workerState.Get(worker);
        if (heartbeat is null || !heartbeat.Enabled || !heartbeat.LastIterationSucceeded)
        {
            return false;
        }

        var maximumAge = heartbeat.PollInterval.Multiply(3).Add(TimeSpan.FromSeconds(10));
        return now - heartbeat.ObservedAt <= maximumAge;
    }
}

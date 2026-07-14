// ABOUTME: Deduplicates partner-scoped operational incidents from existing typed instance evidence.
// ABOUTME: Resolves incidents only when a corresponding fresh reconciliation proves recovery.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Features.ManagedInstances;

public sealed class OperationalIncidentReconciler(
    IIncidentRepository incidents,
    IManagedEventInstanceRepository managedInstances,
    ICustomerAccountRepository customers,
    IAuditWriter auditWriter,
    IUuidGenerator uuidGenerator)
{
    public const string ProviderOutage = "provider-outage";
    public const string ProviderEffectAmbiguous = "provider-effect-ambiguous";
    public const string ProviderDrift = "provider-drift";
    public const string EventHealthUnavailable = "event-health-unavailable";
    public const string EventHealthStale = "event-health-stale";
    public const string EventHealthDegraded = "event-health-degraded";
    public const string EventCompatibilityDrift = "event-compatibility-drift";
    public const string CallbackDeadLetter = "callback-deadletter";
    public const string RegistrationCleanupBacklog = "registration-cleanup-backlog";

    public Task RecordOperationFailureAsync(
        Guid managedEventInstanceId,
        string errorCode,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var descriptor = errorCode switch
        {
            "provider_effect_ambiguous" => new IncidentDescriptor(
                ProviderEffectAmbiguous,
                IncidentSeverity.High,
                "Provider result requires reconciliation",
                "The provider effect was not repeated because its terminal result is unknown."),
            "provider_effect_unconfirmed" or "coolify_capability_unavailable" => new IncidentDescriptor(
                ProviderOutage,
                IncidentSeverity.High,
                "Coolify operation unavailable",
                "The delegated provider operation could not be confirmed."),
            "event_health_stale" => new IncidentDescriptor(
                EventHealthStale,
                IncidentSeverity.Medium,
                "Event health observation is stale",
                "Event did not provide a current post-operation health observation."),
            "event_health_degraded" => new IncidentDescriptor(
                EventHealthDegraded,
                IncidentSeverity.High,
                "Event health is degraded",
                "Event reported a non-healthy post-operation state."),
            "event_health_unavailable" or "event_management_clock_ahead" => new IncidentDescriptor(
                EventHealthUnavailable,
                IncidentSeverity.High,
                "Event health is unavailable",
                "The Control Plane could not verify current Event health."),
            "event_identity_drift" or "event_compatibility_drift" => new IncidentDescriptor(
                EventCompatibilityDrift,
                IncidentSeverity.High,
                "Event compatibility drift detected",
                "Event identity, version, or management compatibility no longer matches."),
            _ => new IncidentDescriptor(
                ProviderDrift,
                IncidentSeverity.Medium,
                "Operational reconciliation failed",
                "The managed operation requires a fresh reconciliation.")
        };
        return EnsureAsync(
            managedEventInstanceId,
            descriptor,
            occurredAt,
            cancellationToken);
    }

    public Task RecordProviderReferenceDriftAsync(
        Guid managedEventInstanceId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        EnsureAsync(
            managedEventInstanceId,
            new IncidentDescriptor(
                ProviderDrift,
                IncidentSeverity.High,
                "Provider reference drift detected",
                "Stored deployment and managed-instance provider identities are inconsistent."),
            occurredAt,
            cancellationToken);

    public Task RecordProviderReadFailureAsync(
        Guid managedEventInstanceId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        EnsureAsync(
            managedEventInstanceId,
            new IncidentDescriptor(
                ProviderOutage,
                IncidentSeverity.High,
                "Coolify readback unavailable",
                "The bounded provider readback could not be completed."),
            occurredAt,
            cancellationToken);

    public async Task ReconcileProviderObservationAsync(
        Guid managedEventInstanceId,
        bool drifted,
        bool complete,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        if (!complete)
        {
            await EnsureAsync(
                managedEventInstanceId,
                new IncidentDescriptor(
                    ProviderDrift,
                    IncidentSeverity.High,
                    "Provider reconciliation evidence is incomplete",
                    "The checked provider contract could not attribute every desired service field."),
                occurredAt,
                cancellationToken);
            return;
        }

        await ReconcileAsync(
            managedEventInstanceId,
            new IncidentDescriptor(
                ProviderDrift,
                IncidentSeverity.High,
                "Provider drift detected",
                "The observed Coolify service state differs from current desired state."),
            drifted,
            occurredAt,
            cancellationToken);
        await ResolveAsync(
            managedEventInstanceId,
            ProviderOutage,
            occurredAt,
            cancellationToken);
    }

    public async Task ReconcileEventObservationAsync(
        Guid managedEventInstanceId,
        InstanceHealthState healthState,
        InstanceCompatibilityState compatibilityState,
        bool fresh,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        await ReconcileAsync(
            managedEventInstanceId,
            new IncidentDescriptor(
                EventHealthStale,
                IncidentSeverity.Medium,
                "Event health observation is stale",
                "Event did not provide a current health observation."),
            !fresh,
            occurredAt,
            cancellationToken);
        await ReconcileAsync(
            managedEventInstanceId,
            new IncidentDescriptor(
                EventHealthDegraded,
                IncidentSeverity.High,
                "Event health is degraded",
                "Event reported a non-healthy state."),
            healthState != InstanceHealthState.Healthy,
            occurredAt,
            cancellationToken);
        await ReconcileAsync(
            managedEventInstanceId,
            new IncidentDescriptor(
                EventCompatibilityDrift,
                IncidentSeverity.High,
                "Event compatibility drift detected",
                "Event identity, version, or management compatibility no longer matches."),
            compatibilityState != InstanceCompatibilityState.Compatible,
            occurredAt,
            cancellationToken);
        if (fresh
            && healthState == InstanceHealthState.Healthy
            && compatibilityState == InstanceCompatibilityState.Compatible)
        {
            await ResolveAsync(
                managedEventInstanceId,
                EventHealthUnavailable,
                occurredAt,
                cancellationToken);
        }
    }

    public async Task ReconcileLifecycleObservationAsync(
        Guid managedEventInstanceId,
        Guid operationId,
        DateTimeOffset providerDispatchedAt,
        DateTimeOffset eventObservedAt,
        InstanceHealthState healthState,
        InstanceCompatibilityState compatibilityState,
        bool fresh,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty)
        {
            throw new ArgumentException("A lifecycle operation identifier is required.", nameof(operationId));
        }

        await ReconcileEventObservationAsync(
            managedEventInstanceId,
            healthState,
            compatibilityState,
            fresh,
            occurredAt,
            cancellationToken);
        if (!fresh
            || healthState != InstanceHealthState.Healthy
            || compatibilityState != InstanceCompatibilityState.Compatible
            || eventObservedAt <= providerDispatchedAt)
        {
            return;
        }

        var evidence = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["operationId"] = operationId.ToString("D"),
            ["providerDispatchedAt"] = providerDispatchedAt.ToString("O"),
            ["eventObservedAt"] = eventObservedAt.ToString("O")
        };
        var resolution = $"Lifecycle operation {operationId:D} reconciled fresh Event health after its provider dispatch.";
        foreach (var code in new[] { ProviderEffectAmbiguous, ProviderDrift, ProviderOutage })
        {
            await ResolveAsync(
                managedEventInstanceId,
                code,
                resolution,
                evidence,
                occurredAt,
                cancellationToken);
        }
    }

    public Task RecordCallbackDeadLetterAsync(
        Guid managedEventInstanceId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        EnsureAsync(
            managedEventInstanceId,
            new IncidentDescriptor(
                CallbackDeadLetter,
                IncidentSeverity.Medium,
                "Partner callback delivery failed",
                "A signed onboarding callback reached its terminal retry limit."),
            occurredAt,
            cancellationToken);

    public Task ReconcileCleanupBacklogAsync(
        Guid managedEventInstanceId,
        bool cleanupPending,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        ReconcileAsync(
            managedEventInstanceId,
            new IncidentDescriptor(
                RegistrationCleanupBacklog,
                IncidentSeverity.Medium,
                "Registration secret cleanup is delayed",
                "Encrypted registration bootstrap cleanup remains pending."),
            cleanupPending,
            occurredAt,
            cancellationToken);

    private async Task ReconcileAsync(
        Guid managedEventInstanceId,
        IncidentDescriptor descriptor,
        bool active,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        if (active)
        {
            await EnsureAsync(
                managedEventInstanceId,
                descriptor,
                occurredAt,
                cancellationToken);
            return;
        }

        await ResolveAsync(
            managedEventInstanceId,
            descriptor.Code,
            occurredAt,
            cancellationToken);
    }

    private async Task EnsureAsync(
        Guid managedEventInstanceId,
        IncidentDescriptor descriptor,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var scope = await GetScopeAsync(managedEventInstanceId, cancellationToken);
        if (scope is null
            || await incidents.GetUnresolvedAsync(
                scope.PartnerAccountId,
                managedEventInstanceId,
                descriptor.Code,
                cancellationToken) is not null)
        {
            return;
        }

        var incident = Incident.Open(
            uuidGenerator.New(),
            scope.PartnerAccountId,
            scope.CustomerAccountId,
            scope.DeploymentId,
            managedEventInstanceId,
            descriptor.Code,
            descriptor.Severity,
            descriptor.Title,
            uuidGenerator.New(),
            "operational-reconciler",
            descriptor.Message,
            occurredAt);
        if (!await incidents.TryAddAsync(incident, cancellationToken))
        {
            return;
        }

        ControlPlaneTelemetry.RecordIncident("opened", incident.Code);
        await AppendAuditAsync(incident, "operational-incident.opened", AuditOutcome.Failed, occurredAt, cancellationToken);
    }

    public async Task ResolveAsync(
        Guid managedEventInstanceId,
        string code,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        await ResolveAsync(
            managedEventInstanceId,
            code,
            "Fresh reconciliation confirmed recovery.",
            null,
            occurredAt,
            cancellationToken);

    private async Task ResolveAsync(
        Guid managedEventInstanceId,
        string code,
        string resolution,
        IReadOnlyDictionary<string, string>? evidence,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var scope = await GetScopeAsync(managedEventInstanceId, cancellationToken);
        if (scope is null)
        {
            return;
        }

        var incident = await incidents.GetUnresolvedAsync(
            scope.PartnerAccountId,
            managedEventInstanceId,
            code,
            cancellationToken);
        if (incident is null)
        {
            return;
        }

        incident.Resolve(
            uuidGenerator.New(),
            "operational-reconciler",
            resolution,
            occurredAt);
        ControlPlaneTelemetry.RecordIncident("resolved", incident.Code);
        await AppendAuditAsync(
            incident,
            "operational-incident.resolved",
            AuditOutcome.Succeeded,
            evidence,
            occurredAt,
            cancellationToken);
    }

    private async Task<IncidentScope?> GetScopeAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken)
    {
        var instance = await managedInstances.GetByIdAsync(managedEventInstanceId, cancellationToken);
        if (instance is null)
        {
            return null;
        }

        var customer = await customers.GetByIdAsync(instance.CustomerAccountId, cancellationToken);
        return customer is null
            ? null
            : new(
                customer.PartnerAccountId,
                customer.Id,
                instance.DeploymentId);
    }

    private Task AppendAuditAsync(
        Incident incident,
        string action,
        AuditOutcome outcome,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        AppendAuditAsync(incident, action, outcome, null, occurredAt, cancellationToken);

    private Task AppendAuditAsync(
        Incident incident,
        string action,
        AuditOutcome outcome,
        IReadOnlyDictionary<string, string>? evidence,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["incidentCode"] = incident.Code,
            ["managedEventInstanceId"] = incident.ManagedEventInstanceId.ToString("D"),
            ["status"] = incident.Status.ToString()
        };
        if (evidence is not null)
        {
            foreach (var item in evidence)
            {
                metadata[item.Key] = item.Value;
            }
        }

        return auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Service,
                "operational-reconciler",
                action,
                "incident",
                incident.Id.ToString("D"),
                outcome,
                incident.Id.ToString("N"),
                metadata,
                occurredAt),
            cancellationToken);
    }

    private sealed record IncidentDescriptor(
        string Code,
        IncidentSeverity Severity,
        string Title,
        string Message);

    private sealed record IncidentScope(
        Guid PartnerAccountId,
        Guid CustomerAccountId,
        Guid? DeploymentId);
}

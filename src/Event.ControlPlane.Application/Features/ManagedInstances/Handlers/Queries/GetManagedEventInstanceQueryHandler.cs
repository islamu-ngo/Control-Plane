// ABOUTME: Reads one partner-owned managed Event instance and its operational projections.
// ABOUTME: Preserves authorization facts, freshness calculations, and secret-free view mapping.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;
public sealed class GetManagedEventInstanceQueryHandler(
    ActivePartnerManagedInstanceAccess access,
    IManagedInstanceProviderResourceBindingRepository bindings,
    IRegistrationChallengeRepository registrationChallenges,
    IMachineCredentialMetadataRepository machineCredentials,
    IInstanceSnapshotRepository snapshots,
    IProvisioningOperationRepository operations,
    IClock clock,
    ManagedInstanceLifecycleSafetyEvaluator lifecycleSafety,
    IBackupSnapshotRepository? backupSnapshots = null,
    IIncidentRepository? incidents = null,
    IInfrastructureConnectionRepository? connections = null,
    IProviderReconciliationSnapshotRepository? providerReconciliations = null)
    : IRequestHandler<GetManagedEventInstanceQuery, CommandResult<ManagedEventInstanceView>>
{
    public async Task<CommandResult<ManagedEventInstanceView>> Handle(
        GetManagedEventInstanceQuery request,
        CancellationToken cancellationToken)
    {
        await new GetManagedEventInstanceQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetInstanceContextAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (!context.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<ManagedEventInstanceView>(context.Error!);
        }

        var currentBindings = await bindings.ListByInstanceAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        var activeChallenge = await registrationChallenges.GetActiveByInstanceIdAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        var now = clock.UtcNow;
        var activeCredential = await machineCredentials.GetActiveByDirectionAsync(
            request.ManagedEventInstanceId,
            MachineCredentialDirection.ControlPlaneToEvent,
            now,
            cancellationToken);
        var latestSnapshot = await snapshots.GetLatestAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        var activeLifecycleOperation = await operations.GetActiveByManagedInstanceAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        var recentOperations = await operations.ListAsync(
            new QuerySpecification<ProvisioningOperation>(
                operation => operation.ManagedEventInstanceId == request.ManagedEventInstanceId,
                [new(operation => operation.UpdatedAt, Descending: true), new(operation => operation.Id)],
                new PageRequest(1, 10)),
            cancellationToken);
        var recentBackups = backupSnapshots is null
            ? new PaginatedResult<BackupSnapshot>([], 1, 5, 0)
            : await backupSnapshots.ListAsync(
                new QuerySpecification<BackupSnapshot>(
                    backup => backup.ManagedEventInstanceId == request.ManagedEventInstanceId,
                    [new(backup => backup.ObservedAt, Descending: true), new(backup => backup.Id)],
                    new PageRequest(1, 5)),
                cancellationToken);
        var instance = context.Value!.Instance;
        var recentIncidents = incidents is null
            ? new PaginatedResult<Incident>([], 1, 10, 0)
            : await incidents.ListAsync(
                new QuerySpecification<Incident>(
                    incident => incident.PartnerAccountId == context.Value.Partner.Id
                        && incident.CustomerAccountId == instance.CustomerAccountId
                        && incident.ManagedEventInstanceId == instance.Id,
                    [new(incident => incident.UpdatedAt, Descending: true), new(incident => incident.Id)],
                    new PageRequest(1, 10)),
                cancellationToken);
        var serviceBindings = currentBindings
            .Where(binding => binding.Kind == ManagedInstanceProviderResourceKind.Service)
            .ToArray();
        var hasCoherentServiceBinding = serviceBindings.Length == 1
            && currentBindings.All(binding =>
                binding.InfrastructureConnectionId == serviceBindings[0].InfrastructureConnectionId);
        var lifecycleGate = await lifecycleSafety.EvaluateAsync(
            context.Value.Partner.Id,
            request.ManagedEventInstanceId,
            cancellationToken);
        var lifecycleReady = instance.RegistrationState == InstanceRegistrationState.Registered
            && instance.TrustState == InstanceTrustState.Trusted
            && hasCoherentServiceBinding
            && serviceBindings[0].CanMutate
            && activeLifecycleOperation is null
            && !lifecycleGate.IsBlocked;
        var canRestart = lifecycleReady
            && (await access.GetConnectionWithCapabilityAsync(
                serviceBindings[0].InfrastructureConnectionId,
                context.Value.Partner.Id,
                CoolifyCapabilityNames.ServicesRestart,
                cancellationToken)).IsSuccess;
        var canRedeploy = lifecycleReady
            && EventCompatibilityPolicy.Evaluate() is null
            && (await access.GetConnectionWithCapabilityAsync(
                serviceBindings[0].InfrastructureConnectionId,
                context.Value.Partner.Id,
                CoolifyCapabilityNames.ServicesRedeploy,
                cancellationToken)).IsSuccess;
        var providerConnection = hasCoherentServiceBinding && connections is not null
            ? await connections.GetByIdAsync(
                serviceBindings[0].InfrastructureConnectionId,
                cancellationToken)
            : null;
        var coolifyDeepLink = providerConnection?.PartnerAccountId == context.Value.Partner.Id
            ? ReconcileManagedInstanceProviderCommandHandler.ProviderOrigin(providerConnection.Endpoint)
            : null;
        var canReconcileProvider = instance.DeploymentId is not null
            && currentBindings.Count == 4
            && hasCoherentServiceBinding
            && providerConnection is not null
            && ActivePartnerDeploymentAccess.EnsureReconcilable(providerConnection) is null;
        var latestProviderReconciliation = providerReconciliations is null
            ? null
            : await providerReconciliations.GetLatestAsync(instance.Id, cancellationToken);
        var incidentViews = recentIncidents.Items
            .Select(ManagedInstanceIncidentView.From)
            .ToArray();
        var warnings = BuildOperationalWarnings(
            latestSnapshot,
            recentOperations.Items,
            incidentViews,
            now);
        var capabilities = BuildOperationalCapabilities(
            instance,
            coolifyDeepLink,
            canReconcileProvider);
        var latestProviderReconciliationView = latestProviderReconciliation is null
            ? null
            : ProviderReconciliationView.From(
                latestProviderReconciliation,
                now,
                canReconcileProvider,
                coolifyDeepLink,
                providerConnection is null
                    ? []
                    : ReconcileManagedInstanceProviderCommandHandler.BuildCapabilities(
                        providerConnection,
                        latestProviderReconciliation.ServiceOwnership,
                        coolifyDeepLink));
        var operationalEvents = BuildOperationalEvents(
            currentBindings,
            latestSnapshot,
            recentOperations.Items,
            recentBackups.Items,
            recentIncidents.Items);
        return CommandResult<ManagedEventInstanceView>.Succeeded(
            ManagedEventInstanceView.From(
                instance,
                currentBindings.Count == 0,
                instance.RegistrationState == InstanceRegistrationState.Pending
                    && (activeChallenge is null || activeChallenge.ExpiresAt <= now),
                instance.RegistrationState == InstanceRegistrationState.Registered
                    && instance.TrustState == InstanceTrustState.Trusted
                    && activeCredential is not null,
                canRestart,
                canRedeploy,
                canReconcileProvider,
                currentBindings.Select(ManagedInstanceProviderResourceBindingView.From).ToArray(),
                latestSnapshot is null ? null : ManagedEventInstanceHealthView.From(latestSnapshot),
                latestProviderReconciliationView,
                capabilities,
                warnings,
                incidentViews,
                operationalEvents));
    }

    private static IReadOnlyList<ManagedInstanceOperationalCapabilityView> BuildOperationalCapabilities(
        ManagedEventInstance instance,
        Uri? coolifyDeepLink,
        bool canReconcileProvider) =>
    [
        new(
            "provider-reconciliation",
            canReconcileProvider
                ? ManagedInstanceOperationalCapabilityState.Available
                : ManagedInstanceOperationalCapabilityState.Unavailable,
            canReconcileProvider
                ? "coolify_partial_resource_readback_available"
                : "coolify_reconciliation_prerequisites_unavailable",
            canReconcileProvider
                ? "Read-only reconciliation is available, but service-domain evidence remains indeterminate."
                : "A deployment-backed instance, coherent bindings, and exact read capabilities are required.",
            coolifyDeepLink),
        new(
            "service-domain-readback",
            ManagedInstanceOperationalCapabilityState.Unavailable,
            "coolify_service_domain_readback_unavailable",
            "The checked service GET contract has no service-attributable domain field.",
            coolifyDeepLink),
        new(
            "database",
            ManagedInstanceOperationalCapabilityState.Unavailable,
            "coolify_database_contract_untyped",
            "The checked Coolify schema exposes database responses only as an untyped placeholder.",
            coolifyDeepLink),
        new(
            "backup",
            ManagedInstanceOperationalCapabilityState.Unavailable,
            "coolify_backup_contract_untyped",
            "The checked Coolify schema exposes database backup responses only as an untyped placeholder.",
            coolifyDeepLink),
        new(
            "logs",
            ManagedInstanceOperationalCapabilityState.Unavailable,
            "coolify_service_logs_contract_unverified",
            "The checked Coolify log route targets applications, not the managed Compose service identity.",
            coolifyDeepLink),
        new(
            "webhooks",
            ManagedInstanceOperationalCapabilityState.Unavailable,
            "coolify_webhook_authenticity_unverified",
            "No signed Coolify deployment, backup, or server webhook contract is configured.",
            coolifyDeepLink),
        new(
            "upgrade",
            ManagedInstanceOperationalCapabilityState.ManualActionRequired,
            "event_upgrade_execution_unavailable",
            "Event owns upgrade consistency checks; automated upgrade execution is not configured.",
            instance.PublicEndpoint)
    ];

    private static IReadOnlyList<ManagedInstanceOperationalWarningView> BuildOperationalWarnings(
        InstanceSnapshot? latestSnapshot,
        IReadOnlyList<ProvisioningOperation> recentOperations,
        IReadOnlyList<ManagedInstanceIncidentView> incidents,
        DateTimeOffset now)
    {
        var warnings = new List<ManagedInstanceOperationalWarningView>();
        if (latestSnapshot is null)
        {
            warnings.Add(new(
                "event_health_not_observed",
                IncidentSeverity.Medium,
                "Event health has not been observed.",
                null));
        }
        else
        {
            if (now - latestSnapshot.ObservedAt > TimeSpan.FromMinutes(2))
            {
                warnings.Add(new(
                    "event_health_stale",
                    IncidentSeverity.Medium,
                    "The latest Event health observation is stale.",
                    latestSnapshot.ObservedAt));
            }

            if (latestSnapshot.HealthState != InstanceHealthState.Healthy)
            {
                warnings.Add(new(
                    "event_health_degraded",
                    IncidentSeverity.High,
                    "Event is not reporting a healthy state.",
                    latestSnapshot.ObservedAt));
            }

            if (latestSnapshot.CompatibilityState != InstanceCompatibilityState.Compatible)
            {
                warnings.Add(new(
                    "event_compatibility_drift",
                    IncidentSeverity.High,
                    "Event compatibility does not match the managed contract.",
                    latestSnapshot.ObservedAt));
            }
        }

        var latestLifecycle = recentOperations.FirstOrDefault(operation =>
            operation.Kind is ProvisioningOperationKind.Restart or ProvisioningOperationKind.Redeploy);
        if (latestLifecycle is { Status: ProvisioningOperationStatus.Failed })
        {
            warnings.Add(new(
                latestLifecycle.TerminalErrorCode ?? "managed_lifecycle_failed",
                IncidentSeverity.High,
                "The latest delegated lifecycle operation requires reconciliation.",
                latestLifecycle.CompletedAt));
        }

        foreach (var incident in incidents.Where(incident => incident.Status != IncidentStatus.Resolved))
        {
            if (warnings.All(warning => !string.Equals(warning.Code, incident.Code, StringComparison.Ordinal)))
            {
                warnings.Add(new(
                    incident.Code,
                    incident.Severity,
                    incident.Title,
                    incident.UpdatedAt));
            }
        }

        return warnings
            .OrderByDescending(warning => warning.Severity)
            .ThenByDescending(warning => warning.ObservedAt)
            .Take(10)
            .ToArray();
    }

    private static IReadOnlyList<ManagedInstanceOperationalEventView> BuildOperationalEvents(
        IReadOnlyList<ManagedInstanceProviderResourceBinding> bindings,
        InstanceSnapshot? latestSnapshot,
        IReadOnlyList<ProvisioningOperation> operations,
        IReadOnlyList<BackupSnapshot> backups,
        IReadOnlyList<Incident> incidents)
    {
        var events = new List<ManagedInstanceOperationalEventView>();
        events.AddRange(bindings
            .Where(binding => binding.Kind is ManagedInstanceProviderResourceKind.Server
                or ManagedInstanceProviderResourceKind.Service)
            .Select(binding => new ManagedInstanceOperationalEventView(
                binding.Kind == ManagedInstanceProviderResourceKind.Server ? "server" : "deployment",
                "provider-binding-observed",
                binding.Ownership.ToString(),
                null,
                null,
                binding.LastObservedAt)));
        events.AddRange(operations
            .Where(operation => operation.Kind is ProvisioningOperationKind.Restart
                or ProvisioningOperationKind.Redeploy)
            .Select(operation => new ManagedInstanceOperationalEventView(
                "deployment",
                operation.Kind.ToString().ToLowerInvariant(),
                operation.Status.ToString(),
                operation.TerminalErrorCode,
                operation.Id,
                operation.UpdatedAt)));
        if (latestSnapshot is not null)
        {
            events.Add(new(
                "event",
                "health-observed",
                latestSnapshot.HealthState.ToString(),
                latestSnapshot.CompatibilityState.ToString(),
                null,
                latestSnapshot.ObservedAt));
        }

        events.AddRange(backups.Select(backup => new ManagedInstanceOperationalEventView(
            "backup",
            "backup-observed",
            backup.Status.ToString(),
            backup.RedactedErrorCode,
            null,
            backup.ObservedAt)));
        events.AddRange(incidents.Select(incident => new ManagedInstanceOperationalEventView(
            "incident",
            incident.Code,
            incident.Status.ToString(),
            incident.Severity.ToString(),
            null,
            incident.UpdatedAt)));
        return events
            .OrderByDescending(operationEvent => operationEvent.OccurredAt)
            .Take(20)
            .ToArray();
    }
}


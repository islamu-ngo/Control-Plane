// ABOUTME: Adopts existing SingleTenant Event instances and binds verified pre-existing Coolify resources.
// ABOUTME: Performs provider reads only, preserves partner ownership, and records atomic audit evidence.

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

public sealed record ManagedEventInstanceView(
    Guid Id,
    Guid CustomerAccountId,
    Guid? DeploymentId,
    string DisplayName,
    EventDeploymentMode EventDeploymentMode,
    ManagedEventEnvironment Environment,
    ManagedEventInstanceOrigin Origin,
    Uri PublicEndpoint,
    Uri? ManagementEndpoint,
    Guid? EventInstanceId,
    string? EventVersion,
    string? ManagementApiVersion,
    InstanceRegistrationState RegistrationState,
    InstanceTrustState TrustState,
    InstanceCompatibilityState CompatibilityState,
    bool CanBindProviderResources,
    bool CanIssueRegistrationChallenge,
    bool CanRefreshStatus,
    bool CanRestart,
    bool CanRedeploy,
    bool CanReconcileProvider,
    IReadOnlyList<ManagedInstanceProviderResourceBindingView> ProviderBindings,
    ManagedEventInstanceHealthView? LatestHealth,
    ProviderReconciliationView? LatestProviderReconciliation,
    IReadOnlyList<ManagedInstanceOperationalCapabilityView> OperationalCapabilities,
    IReadOnlyList<ManagedInstanceOperationalWarningView> OperationalWarnings,
    IReadOnlyList<ManagedInstanceIncidentView> Incidents,
    IReadOnlyList<ManagedInstanceOperationalEventView> OperationalEvents,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    internal static ManagedEventInstanceView From(
        ManagedEventInstance instance,
        bool canBindProviderResources,
        bool canIssueRegistrationChallenge = false,
        bool canRefreshStatus = false,
        bool canRestart = false,
        bool canRedeploy = false,
        bool canReconcileProvider = false,
        IReadOnlyList<ManagedInstanceProviderResourceBindingView>? providerBindings = null,
        ManagedEventInstanceHealthView? latestHealth = null,
        ProviderReconciliationView? latestProviderReconciliation = null,
        IReadOnlyList<ManagedInstanceOperationalCapabilityView>? operationalCapabilities = null,
        IReadOnlyList<ManagedInstanceOperationalWarningView>? operationalWarnings = null,
        IReadOnlyList<ManagedInstanceIncidentView>? incidents = null,
        IReadOnlyList<ManagedInstanceOperationalEventView>? operationalEvents = null) =>
        new(
            instance.Id,
            instance.CustomerAccountId,
            instance.DeploymentId,
            instance.DisplayName,
            instance.EventDeploymentMode,
            instance.Environment,
            instance.Origin,
            instance.PublicEndpoint,
            instance.ManagementEndpoint,
            instance.EventInstanceId,
            instance.EventVersion,
            instance.ManagementApiVersion,
            instance.RegistrationState,
            instance.TrustState,
            instance.CompatibilityState,
            canBindProviderResources,
            canIssueRegistrationChallenge,
            canRefreshStatus,
            canRestart,
            canRedeploy,
            canReconcileProvider,
            providerBindings ?? [],
            latestHealth,
            latestProviderReconciliation,
            operationalCapabilities ?? [],
            operationalWarnings ?? [],
            incidents ?? [],
            operationalEvents ?? [],
            instance.CreatedAt,
            instance.UpdatedAt);
}

public enum ManagedInstanceOperationalCapabilityState
{
    Available,
    Unavailable,
    ManualActionRequired
}

public sealed record ManagedInstanceOperationalCapabilityView(
    string Capability,
    ManagedInstanceOperationalCapabilityState State,
    string ReasonCode,
    string Description,
    Uri? DeepLink);

public sealed record ManagedInstanceOperationalWarningView(
    string Code,
    IncidentSeverity Severity,
    string Message,
    DateTimeOffset? ObservedAt);

public sealed record ManagedInstanceIncidentView(
    Guid Id,
    string Code,
    IncidentSeverity Severity,
    IncidentStatus Status,
    string Title,
    DateTimeOffset OpenedAt,
    DateTimeOffset UpdatedAt)
{
    internal static ManagedInstanceIncidentView From(Incident incident) =>
        new(
            incident.Id,
            incident.Code,
            incident.Severity,
            incident.Status,
            incident.Title,
            incident.OpenedAt,
            incident.UpdatedAt);
}

public sealed record ManagedInstanceOperationalEventView(
    string Category,
    string Code,
    string State,
    string? DetailCode,
    Guid? OperationId,
    DateTimeOffset OccurredAt);

public sealed record ManagedEventInstanceHealthView(
    InstanceHealthState HealthState,
    InstanceCompatibilityState CompatibilityState,
    string EventVersion,
    DateTimeOffset ObservedAt,
    DateTimeOffset ReceivedAt)
{
    internal static ManagedEventInstanceHealthView From(InstanceSnapshot snapshot) =>
        new(
            snapshot.HealthState,
            snapshot.CompatibilityState,
            snapshot.EventVersion,
            snapshot.ObservedAt,
            snapshot.ReceivedAt);
}

public sealed record ManagedInstanceProviderResourceBindingView(
    Guid Id,
    Guid ManagedEventInstanceId,
    Guid InfrastructureConnectionId,
    ManagedInstanceProviderResourceKind Kind,
    ManagedInstanceProviderResourceRole Role,
    string ExternalReference,
    ProviderResourceOwnership Ownership,
    DateTimeOffset FirstObservedAt,
    DateTimeOffset LastObservedAt)
{
    internal static ManagedInstanceProviderResourceBindingView From(
        ManagedInstanceProviderResourceBinding binding) =>
        new(
            binding.Id,
            binding.ManagedEventInstanceId,
            binding.InfrastructureConnectionId,
            binding.Kind,
            binding.Role,
            binding.ExternalReference,
            binding.Ownership,
            binding.FirstObservedAt,
            binding.LastObservedAt);
}

public sealed record AdoptExistingEventInstanceCommand(
    Guid CustomerAccountId,
    string DisplayName,
    EventDeploymentMode EventDeploymentMode,
    ManagedEventEnvironment Environment,
    Uri PublicEndpoint)
    : IRequest<CommandResult<ManagedEventInstanceView>>, IAuthorizedRequest;

public sealed record GetManagedEventInstanceQuery(Guid ManagedEventInstanceId)
    : IRequest<CommandResult<ManagedEventInstanceView>>, IAuthorizedRequest;

public sealed record BindExistingCoolifyResourcesCommand(
    Guid ManagedEventInstanceId,
    Guid InfrastructureConnectionId,
    string ServerUuid,
    string ProjectUuid,
    string EnvironmentUuid,
    string ServiceUuid)
    : IRequest<CommandResult<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>>,
      IAuthorizedRequest;

public sealed class AdoptExistingEventInstanceCommandHandler(
    ActivePartnerManagedInstanceAccess access,
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    IManagedEventInstanceRepository managedInstances,
    ControlPlaneCapacityPolicyService capacity,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IAuditWriter auditWriter,
    ICommercialAttributionRepository commercialAttributions)
    : IRequestHandler<AdoptExistingEventInstanceCommand, CommandResult<ManagedEventInstanceView>>
{
    public async Task<CommandResult<ManagedEventInstanceView>> Handle(
        AdoptExistingEventInstanceCommand request,
        CancellationToken cancellationToken)
    {
        await new AdoptExistingEventInstanceCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        if (request.EventDeploymentMode != EventDeploymentMode.SingleTenant)
        {
            return ManagedEventInstanceFeatureResults.Failed<ManagedEventInstanceView>(
                "existing_instance_mode_not_supported",
                ApplicationErrorCategory.Validation,
                "The initial existing-instance adoption path requires explicit SingleTenant mode.");
        }

        var context = await access.GetCreateContextAsync(request.CustomerAccountId, cancellationToken);
        if (!context.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<ManagedEventInstanceView>(context.Error!);
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                await capacity.AcquireLockAsync(context.Value!.Partner, transactionCancellationToken);
                var partner = await partnerAccounts.ReloadAsync(
                    context.Value.Partner.Id,
                    transactionCancellationToken);
                var customer = await customerAccounts.ReloadAsync(
                    context.Value.Customer.Id,
                    transactionCancellationToken);
                if (partner is null
                    || partner.Status != Event.ControlPlane.Domain.Accounts.AccountStatus.Active
                    || customer is null
                    || customer.PartnerAccountId != partner.Id
                    || customer.Status != Event.ControlPlane.Domain.Accounts.AccountStatus.Active)
                {
                    return ManagedEventInstanceFeatureResults.Failed<ManagedEventInstanceView>(
                        "customer_not_found",
                        ApplicationErrorCategory.NotFound,
                        "The active customer account was not found.");
                }

                var capacityError = await capacity.CheckManagedInstanceCapacityAsync(
                    partner,
                    customer.Id,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    return CommandResult<ManagedEventInstanceView>.Failed(capacityError);
                }

                var duplicate = await managedInstances.GetByPublicEndpointAsync(
                    request.PublicEndpoint,
                    transactionCancellationToken);
                if (duplicate is not null)
                {
                    return ManagedEventInstanceFeatureResults.Failed<ManagedEventInstanceView>(
                        "managed_event_instance_endpoint_conflict",
                        ApplicationErrorCategory.Conflict,
                        "That Event public endpoint is already managed.");
                }

                var now = clock.UtcNow;
                var instance = ManagedEventInstance.CreateAdopted(
                    uuidGenerator.New(),
                    customer.Id,
                    request.DisplayName,
                    request.EventDeploymentMode,
                    request.Environment,
                    request.PublicEndpoint,
                    now);
                await managedInstances.AddAsync(instance, transactionCancellationToken);
                await auditWriter.AppendAsync(
                    CreateAudit(
                        "managed-event-instance.adopted",
                        instance.Id,
                        now,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["customerAccountId"] = instance.CustomerAccountId.ToString("D"),
                            ["eventDeploymentMode"] = instance.EventDeploymentMode.ToString(),
                            ["environment"] = instance.Environment.ToString()
                        }),
                    transactionCancellationToken);
                await commercialAttributions.TryAddAsync(
                    CommercialAttributionEntry.Create(
                        uuidGenerator.New(),
                        partner.Id,
                        customer.Id,
                        null,
                        $"managed-event-instance:{instance.Id:D}:adopted",
                        "managed-instance.adopted",
                        customer.CommercialAttributionReference ?? customer.Id.ToString("D"),
                        requestContext.CorrelationId,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["managedEventInstanceId"] = instance.Id.ToString("D"),
                            ["status"] = "Adopted"
                        },
                        now,
                        now),
                    transactionCancellationToken);
                return CommandResult<ManagedEventInstanceView>.Succeeded(
                    ManagedEventInstanceView.From(instance, true, true));
            },
            cancellationToken);
    }

    private AuditEntry CreateAudit(
        string action,
        Guid instanceId,
        DateTimeOffset occurredAt,
        IReadOnlyDictionary<string, string> metadata) =>
        AuditEntry.Create(
            uuidGenerator.New(),
            AuditActorKind.HumanOperator,
            currentActor.Subject!,
            action,
            "managed-event-instance",
            instanceId.ToString("D"),
            AuditOutcome.Succeeded,
            requestContext.CorrelationId,
            metadata,
            occurredAt);
}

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

public sealed class BindExistingCoolifyResourcesCommandHandler(
    ActivePartnerManagedInstanceAccess access,
    IManagedInstanceProviderResourceBindingRepository bindings,
    ICoolifyClient coolifyClient,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IAuditWriter auditWriter)
    : IRequestHandler<
        BindExistingCoolifyResourcesCommand,
        CommandResult<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>>
{
    public async Task<CommandResult<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>> Handle(
        BindExistingCoolifyResourcesCommand request,
        CancellationToken cancellationToken)
    {
        await new BindExistingCoolifyResourcesCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var instanceContext = await access.GetInstanceContextAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (!instanceContext.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>(
                instanceContext.Error!);
        }

        var connection = await access.GetDiscoverableConnectionAsync(
            request.InfrastructureConnectionId,
            instanceContext.Value!.Partner.Id,
            cancellationToken);
        if (!connection.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>(
                connection.Error!);
        }

        var currentBindings = await bindings.ListByInstanceAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (currentBindings.Count != 0)
        {
            return ManagedEventInstanceFeatureResults.Failed<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>(
                "managed_instance_provider_bindings_exist",
                ApplicationErrorCategory.Conflict,
                "This managed Event instance already has provider resource bindings.");
        }

        var observed = await ObserveAsync(connection.Value!, request, cancellationToken);
        if (!observed.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>(
                observed.Error!);
        }

        var now = clock.UtcNow;
        var created = CreateBindings(request, now);
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                foreach (var binding in created)
                {
                    await bindings.AddAsync(binding, transactionCancellationToken);
                }

                await auditWriter.AppendAsync(
                    AuditEntry.Create(
                        uuidGenerator.New(),
                        AuditActorKind.HumanOperator,
                        currentActor.Subject!,
                        "managed-event-instance.provider-resources-bound",
                        "managed-event-instance",
                        request.ManagedEventInstanceId.ToString("D"),
                        AuditOutcome.Succeeded,
                        requestContext.CorrelationId,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["infrastructureConnectionId"] = request.InfrastructureConnectionId.ToString("D"),
                            ["resourceCount"] = created.Count.ToString(
                                System.Globalization.CultureInfo.InvariantCulture)
                        },
                        now),
                    transactionCancellationToken);
            },
            cancellationToken);
        return CommandResult<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>.Succeeded(
            created.Select(ManagedInstanceProviderResourceBindingView.From).ToArray());
    }

    private async Task<CommandResult<bool>> ObserveAsync(
        InfrastructureConnection connection,
        BindExistingCoolifyResourcesCommand request,
        CancellationToken cancellationToken)
    {
        var credential = new ConnectorCredentialReference(connection.CredentialReference);
        var serversTask = coolifyClient.ListServersAsync(connection.Endpoint, credential, cancellationToken);
        var projectsTask = coolifyClient.ListProjectsAsync(connection.Endpoint, credential, cancellationToken);
        var servicesTask = coolifyClient.ListServicesAsync(connection.Endpoint, credential, cancellationToken);
        await Task.WhenAll(serversTask, projectsTask, servicesTask);
        var servers = await serversTask;
        var projects = await projectsTask;
        var services = await servicesTask;
        if (!servers.IsSuccess || !projects.IsSuccess || !services.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<bool>(
                servers.Error ?? projects.Error ?? services.Error!);
        }

        var environments = await coolifyClient.ListEnvironmentsAsync(
            connection.Endpoint,
            request.ProjectUuid,
            credential,
            cancellationToken);
        if (!environments.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<bool>(environments.Error!);
        }

        var server = servers.Value!.Where(value => value.Uuid == request.ServerUuid).ToArray();
        var project = projects.Value!.Where(value => value.Uuid == request.ProjectUuid).ToArray();
        var environment = environments.Value!
            .Where(value => value.Uuid == request.EnvironmentUuid
                && value.ProjectUuid == request.ProjectUuid)
            .ToArray();
        var service = services.Value!.Where(value => value.Uuid == request.ServiceUuid).ToArray();
        if (server.Length != 1
            || project.Length != 1
            || environment.Length != 1
            || service.Length != 1
            || service[0].ServerId != server[0].Id
            || service[0].EnvironmentId != environment[0].Id)
        {
            return ManagedEventInstanceFeatureResults.Failed<bool>(
                "coolify_resource_binding_mismatch",
                ApplicationErrorCategory.Conflict,
                "The selected Coolify resources do not form one discoverable Event placement.");
        }

        return CommandResult<bool>.Succeeded(true);
    }

    private IReadOnlyList<ManagedInstanceProviderResourceBinding> CreateBindings(
        BindExistingCoolifyResourcesCommand request,
        DateTimeOffset observedAt) =>
        [
            CreateBinding(request, ManagedInstanceProviderResourceKind.Server,
                ManagedInstanceProviderResourceRole.Placement, request.ServerUuid, observedAt),
            CreateBinding(request, ManagedInstanceProviderResourceKind.Project,
                ManagedInstanceProviderResourceRole.Placement, request.ProjectUuid, observedAt),
            CreateBinding(request, ManagedInstanceProviderResourceKind.Environment,
                ManagedInstanceProviderResourceRole.Placement, request.EnvironmentUuid, observedAt),
            CreateBinding(request, ManagedInstanceProviderResourceKind.Service,
                ManagedInstanceProviderResourceRole.Runtime, request.ServiceUuid, observedAt)
        ];

    private ManagedInstanceProviderResourceBinding CreateBinding(
        BindExistingCoolifyResourcesCommand request,
        ManagedInstanceProviderResourceKind kind,
        ManagedInstanceProviderResourceRole role,
        string externalReference,
        DateTimeOffset observedAt) =>
        ManagedInstanceProviderResourceBinding.Create(
            uuidGenerator.New(),
            request.ManagedEventInstanceId,
            request.InfrastructureConnectionId,
            kind,
            role,
            externalReference,
            ProviderResourceOwnership.PreExisting,
            null,
            observedAt);
}

internal sealed class AdoptExistingEventInstanceCommandValidator
    : AbstractValidator<AdoptExistingEventInstanceCommand>
{
    public AdoptExistingEventInstanceCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.DisplayName).NotEmpty().MaximumLength(200);
        RuleFor(request => request.EventDeploymentMode).IsInEnum();
        RuleFor(request => request.Environment).IsInEnum();
        RuleFor(request => request.PublicEndpoint)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(value => value.IsAbsoluteUri
                && value.Scheme == Uri.UriSchemeHttps
                && string.IsNullOrEmpty(value.UserInfo)
                && value.AbsolutePath == "/"
                && string.IsNullOrEmpty(value.Query)
                && string.IsNullOrEmpty(value.Fragment));
    }
}

internal sealed class GetManagedEventInstanceQueryValidator
    : AbstractValidator<GetManagedEventInstanceQuery>
{
    public GetManagedEventInstanceQueryValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
    }
}

internal sealed class BindExistingCoolifyResourcesCommandValidator
    : AbstractValidator<BindExistingCoolifyResourcesCommand>
{
    public BindExistingCoolifyResourcesCommandValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
        RuleFor(request => request.InfrastructureConnectionId).Must(value => value.Version == 7);
        RuleFor(request => request.ServerUuid).NotEmpty().MaximumLength(200);
        RuleFor(request => request.ProjectUuid).NotEmpty().MaximumLength(200);
        RuleFor(request => request.EnvironmentUuid).NotEmpty().MaximumLength(200);
        RuleFor(request => request.ServiceUuid).NotEmpty().MaximumLength(200);
    }
}

file static class ManagedEventInstanceFeatureResults
{
    public static CommandResult<T> Failed<T>(ApplicationError error) =>
        CommandResult<T>.Failed(error);

    public static CommandResult<T> Failed<T>(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        Failed<T>(new ApplicationError(code, category, message));
}

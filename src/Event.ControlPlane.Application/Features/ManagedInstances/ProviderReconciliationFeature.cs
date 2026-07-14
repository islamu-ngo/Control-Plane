// ABOUTME: Reconciles deployment-backed managed instances through bounded read-only Coolify evidence.
// ABOUTME: Persists secret-free desired/observed snapshots without adopting or mutating provider resources.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;

public sealed record ReconcileManagedInstanceProviderCommand(Guid ManagedEventInstanceId)
    : IRequest<CommandResult<ProviderReconciliationView>>, IAuthorizedRequest;

public sealed record GetProviderReconciliationHistoryQuery(
    Guid ManagedEventInstanceId,
    int MaximumCount)
    : IRequest<CommandResult<ProviderReconciliationHistoryView>>, IAuthorizedRequest;

public sealed record ProviderReconciliationView(
    Guid Id,
    Guid ManagedEventInstanceId,
    Guid DeploymentId,
    Guid InfrastructureConnectionId,
    long DesiredRevision,
    string DesiredSpecificationHash,
    string DesiredPreviewHash,
    string DesiredStateHash,
    string ObservedStateHash,
    IReadOnlyList<string> DriftCodes,
    ProviderResourceOwnership ServiceOwnership,
    bool IsDrifted,
    bool IsIndeterminate,
    bool IsFresh,
    DateTimeOffset ObservedAt,
    DateTimeOffset FreshUntil,
    bool CanReconcileProvider,
    Uri? ProviderOrigin,
    IReadOnlyList<ManagedInstanceOperationalCapabilityView> Capabilities)
{
    internal static ProviderReconciliationView From(
        ProviderReconciliationSnapshot snapshot,
        DateTimeOffset viewedAt,
        bool canReconcileProvider,
        Uri? providerOrigin,
        IReadOnlyList<ManagedInstanceOperationalCapabilityView> capabilities) =>
        new(
            snapshot.Id,
            snapshot.ManagedEventInstanceId,
            snapshot.DeploymentId,
            snapshot.InfrastructureConnectionId,
            snapshot.DesiredRevision,
            snapshot.DesiredSpecificationHash,
            snapshot.DesiredPreviewHash,
            snapshot.DesiredStateHash,
            snapshot.ObservedStateHash,
            snapshot.DriftCodes.Select(ProviderReconciliationDriftCodes.ToCode).ToArray(),
            snapshot.ServiceOwnership,
            snapshot.IsDrifted,
            snapshot.IsIndeterminate,
            snapshot.IsFreshAt(viewedAt),
            snapshot.ObservedAt,
            snapshot.FreshUntil,
            canReconcileProvider,
            providerOrigin,
            capabilities);
}

public sealed record ProviderReconciliationHistoryView(
    Guid ManagedEventInstanceId,
    bool CanReconcileProvider,
    IReadOnlyList<ProviderReconciliationView> Items);

public sealed class ReconcileManagedInstanceProviderCommandHandler(
    ActivePartnerManagedInstanceAccess instanceAccess,
    ActivePartnerDeploymentAccess deploymentAccess,
    IEventDeploymentRevisionRepository revisions,
    IDeploymentProviderResourceRepository deploymentResources,
    IManagedInstanceProviderResourceBindingRepository instanceBindings,
    IProviderReconciliationSnapshotRepository snapshots,
    ICoolifyClient coolifyClient,
    IEventStackManifestBuilder manifestBuilder,
    IControlPlaneRegistrationEndpoint registrationEndpoint,
    DeploymentSpecificationCanonicalizer canonicalizer,
    OperationalIncidentReconciler incidentReconciler,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<ReconcileManagedInstanceProviderCommand, CommandResult<ProviderReconciliationView>>
{
    private const int MaximumStoredSnapshots = 100;

    public async Task<CommandResult<ProviderReconciliationView>> Handle(
        ReconcileManagedInstanceProviderCommand request,
        CancellationToken cancellationToken)
    {
        await new ReconcileManagedInstanceProviderCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var instanceContext = await instanceAccess.GetInstanceContextAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (!instanceContext.IsSuccess)
        {
            return Failed(instanceContext.Error!);
        }

        var instance = instanceContext.Value!.Instance;
        if (instance.DeploymentId is not { } deploymentId)
        {
            return Failed(Conflict(
                "provider_reconciliation_deployment_unavailable",
                "Only deployment-backed managed Event instances have deterministic desired provider state."));
        }

        var deploymentContext = await deploymentAccess.GetDeploymentContextAsync(
            deploymentId,
            cancellationToken);
        if (!deploymentContext.IsSuccess
            || deploymentContext.Value!.Customer.Id != instance.CustomerAccountId
            || deploymentContext.Value.Deployment.Id != deploymentId)
        {
            return await FailWithEvidenceAsync(
                request.ManagedEventInstanceId,
                Conflict(
                    "provider_reconciliation_scope_mismatch",
                    "The deployment and managed-instance ownership scope is inconsistent."),
                ProviderFailureKind.ReferenceDrift,
                cancellationToken);
        }

        var deployment = deploymentContext.Value.Deployment;
        var connection = deploymentContext.Value.Connection;
        var capabilityError = ActivePartnerDeploymentAccess.EnsureReconcilable(connection);
        if (capabilityError is not null)
        {
            return await FailWithEvidenceAsync(
                request.ManagedEventInstanceId,
                capabilityError,
                ProviderFailureKind.ReadUnavailable,
                cancellationToken);
        }

        var revision = await revisions.GetLatestAsync(deploymentId, cancellationToken);
        var (_, specificationHash) = canonicalizer.CanonicalizeSpecification(deployment.DesiredState);
        if (revision is null
            || revision.Revision != deployment.DesiredStateVersion
            || !string.Equals(
                revision.SpecificationHash,
                specificationHash,
                StringComparison.Ordinal))
        {
            return await FailWithEvidenceAsync(
                request.ManagedEventInstanceId,
                Conflict(
                    "provider_reconciliation_desired_state_mismatch",
                    "The current deployment revision does not match its canonical desired specification."),
                ProviderFailureKind.ReferenceDrift,
                cancellationToken);
        }

        var storedResources = await deploymentResources.ListByDeploymentAsync(
            deploymentId,
            cancellationToken);
        var storedBindings = await instanceBindings.ListByInstanceAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        var references = ValidateReferences(
            deployment,
            instance.Id,
            connection.Id,
            storedResources,
            storedBindings);
        if (!references.IsSuccess)
        {
            return await FailWithEvidenceAsync(
                request.ManagedEventInstanceId,
                references.Error!,
                ProviderFailureKind.ReferenceDrift,
                cancellationToken);
        }

        var manifest = await manifestBuilder.BuildAsync(
            deployment.DesiredState,
            EventDeploymentResourceNaming.Prefix(deployment.Id),
            cancellationToken);
        if (!manifest.IsSuccess)
        {
            return await FailWithEvidenceAsync(
                request.ManagedEventInstanceId,
                manifest.Error!,
                ProviderFailureKind.ReferenceDrift,
                cancellationToken);
        }

        var expected = references.Value!;
        var expectedEnvironment = manifest.Value!.EnvironmentVariables.Concat([
            new CoolifyServiceEnvironmentVariable(
                EventManagementContract.ManagedModeEnvironmentVariable,
                "true",
                false),
            new CoolifyServiceEnvironmentVariable(
                EventManagementContract.ControlPlaneUrlEnvironmentVariable,
                registrationEndpoint.BaseUri.AbsoluteUri.TrimEnd('/'),
                false),
            new CoolifyServiceEnvironmentVariable(
                EventManagementContract.ManagedInstanceIdEnvironmentVariable,
                instance.Id.ToString("D"),
                false)
        ]).ToArray();
        var definition = new CoolifyServiceDefinition(
            expected.Project.ExternalReference,
            expected.Environment.ExternalReference,
            deployment.DesiredState.TargetServerUuid,
            expected.Service.LogicalKey,
            $"ISLAMU Event deployment {deployment.Id:D}",
            manifest.Value!.DockerCompose,
            manifest.Value.Domains);
        using var activity = ControlPlaneTelemetry.StartActivity("provider.reconcile");
        activity?.SetTag("provider", "coolify");
        activity?.SetTag("reconciliation.kind", "provider-state");
        var observation = await coolifyClient.ObserveServiceStateAsync(
            connection.Endpoint,
            expected.Service.ExternalReference,
            definition,
            expectedEnvironment,
            new ConnectorCredentialReference(connection.CredentialReference),
            cancellationToken);
        if (!observation.IsSuccess)
        {
            activity?.SetTag("outcome", "failed");
            ControlPlaneTelemetry.RecordReconciliation("provider-state", "failed");
            return await FailWithEvidenceAsync(
                request.ManagedEventInstanceId,
                observation.Error!,
                ProviderFailureKind.ReadUnavailable,
                cancellationToken);
        }

        var observedAt = clock.UtcNow;
        var desiredStateHash = Hash(
            revision.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            revision.SpecificationHash,
            revision.PreviewHash);
        var materialHash = Hash(
            desiredStateHash,
            observation.Value!.ObservedStateHash,
            expected.Service.Ownership.ToString(),
            string.Join('\n', observation.Value.DriftCodes.Order()));
        var candidate = ProviderReconciliationSnapshot.Create(
            uuidGenerator.New(),
            instanceContext.Value.Partner.Id,
            instanceContext.Value.Customer.Id,
            instance.Id,
            deployment.Id,
            connection.Id,
            revision.Revision,
            revision.SpecificationHash,
            revision.PreviewHash,
            desiredStateHash,
            observation.Value.ObservedStateHash,
            materialHash,
            observation.Value.DriftCodes,
            expected.Service.Ownership,
            observedAt);
        var persisted = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                await snapshots.AcquireMutationLockAsync(
                    instance.Id,
                    transactionCancellationToken);
                var existing = await snapshots.GetInObservationBucketAsync(
                    instance.Id,
                    candidate.MaterialHash,
                    candidate.ObservationBucket,
                    transactionCancellationToken);
                var snapshot = existing;
                if (existing is null)
                {
                    snapshot = await snapshots.TryAddAsync(candidate, transactionCancellationToken)
                        ? candidate
                        : await snapshots.GetInObservationBucketAsync(
                            instance.Id,
                            candidate.MaterialHash,
                            candidate.ObservationBucket,
                            transactionCancellationToken)
                            ?? throw new InvalidOperationException(
                                "The provider reconciliation snapshot conflict could not be reloaded.");
                }

                await snapshots.PruneAsync(
                    instance.Id,
                    MaximumStoredSnapshots,
                    transactionCancellationToken);
                await incidentReconciler.ReconcileProviderObservationAsync(
                    instance.Id,
                    snapshot!.IsDrifted,
                    !snapshot.IsIndeterminate,
                    observedAt,
                    transactionCancellationToken);
                await auditWriter.AppendAsync(
                    CreateAudit(
                        "managed-event-instance.provider-reconciled",
                        instance.Id,
                        AuditOutcome.Succeeded,
                        observedAt,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["snapshotId"] = snapshot.Id.ToString("D"),
                            ["snapshotReused"] = (snapshot.Id != candidate.Id).ToString(),
                            ["drifted"] = snapshot.IsDrifted.ToString(),
                            ["indeterminate"] = snapshot.IsIndeterminate.ToString(),
                            ["serviceOwnership"] = snapshot.ServiceOwnership.ToString()
                        }),
                    transactionCancellationToken);
                return snapshot;
            },
            cancellationToken);
        var outcome = persisted.IsIndeterminate
            ? "indeterminate"
            : persisted.IsDrifted
                ? "drifted"
                : "matched";
        activity?.SetTag("outcome", outcome);
        ControlPlaneTelemetry.RecordReconciliation("provider-state", outcome);
        var providerOrigin = ProviderOrigin(connection.Endpoint);
        return CommandResult<ProviderReconciliationView>.Succeeded(
            ProviderReconciliationView.From(
                persisted,
                observedAt,
                true,
                providerOrigin,
                BuildCapabilities(connection, persisted.ServiceOwnership, providerOrigin)));
    }

    private async Task<CommandResult<ProviderReconciliationView>> FailWithEvidenceAsync(
        Guid managedEventInstanceId,
        ApplicationError error,
        ProviderFailureKind failureKind,
        CancellationToken cancellationToken)
    {
        var occurredAt = clock.UtcNow;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                if (failureKind == ProviderFailureKind.ReferenceDrift)
                {
                    await incidentReconciler.RecordProviderReferenceDriftAsync(
                        managedEventInstanceId,
                        occurredAt,
                        transactionCancellationToken);
                }
                else
                {
                    await incidentReconciler.RecordProviderReadFailureAsync(
                        managedEventInstanceId,
                        occurredAt,
                        transactionCancellationToken);
                }

                await auditWriter.AppendAsync(
                    CreateAudit(
                        "managed-event-instance.provider-reconciliation-failed",
                        managedEventInstanceId,
                        AuditOutcome.Failed,
                        occurredAt,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["errorCode"] = error.Code,
                            ["failureKind"] = failureKind.ToString()
                        }),
                    transactionCancellationToken);
            },
            cancellationToken);
        return Failed(error);
    }

    private AuditEntry CreateAudit(
        string action,
        Guid managedEventInstanceId,
        AuditOutcome outcome,
        DateTimeOffset occurredAt,
        IReadOnlyDictionary<string, string> metadata) =>
        AuditEntry.Create(
            uuidGenerator.New(),
            AuditActorKind.HumanOperator,
            currentActor.Subject!,
            action,
            "managed-event-instance",
            managedEventInstanceId.ToString("D"),
            outcome,
            requestContext.CorrelationId,
            metadata,
            occurredAt);

    private static CommandResult<ProviderReferenceSet> ValidateReferences(
        Domain.Deployments.EventDeployment deployment,
        Guid managedEventInstanceId,
        Guid infrastructureConnectionId,
        IReadOnlyList<DeploymentProviderResource> resources,
        IReadOnlyList<ManagedInstanceProviderResourceBinding> bindings)
    {
        var project = resources.Where(item => item.Kind == DeploymentProviderResourceKind.Project).ToArray();
        var environment = resources.Where(item => item.Kind == DeploymentProviderResourceKind.Environment).ToArray();
        var service = resources.Where(item => item.Kind == DeploymentProviderResourceKind.Service).ToArray();
        var serverBinding = bindings.Where(item => item.Kind == ManagedInstanceProviderResourceKind.Server).ToArray();
        var projectBinding = bindings.Where(item => item.Kind == ManagedInstanceProviderResourceKind.Project).ToArray();
        var environmentBinding = bindings.Where(item => item.Kind == ManagedInstanceProviderResourceKind.Environment).ToArray();
        var serviceBinding = bindings.Where(item => item.Kind == ManagedInstanceProviderResourceKind.Service).ToArray();
        var resourcePrefix = EventDeploymentResourceNaming.Prefix(deployment.Id);
        var valid = resources.Count == 3
            && bindings.Count == 4
            && project.Length == 1
            && environment.Length == 1
            && service.Length == 1
            && serverBinding.Length == 1
            && projectBinding.Length == 1
            && environmentBinding.Length == 1
            && serviceBinding.Length == 1
            && resources.All(item => item.InfrastructureConnectionId == infrastructureConnectionId)
            && bindings.All(item => item.ManagedEventInstanceId == managedEventInstanceId
                && item.InfrastructureConnectionId == infrastructureConnectionId)
            && project[0].LogicalKey == resourcePrefix
            && environment[0].LogicalKey == $"{project[0].ExternalReference}/production"
            && service[0].LogicalKey == $"{resourcePrefix}-stack"
            && Matches(project[0], projectBinding[0])
            && Matches(environment[0], environmentBinding[0])
            && Matches(service[0], serviceBinding[0])
            && serverBinding[0].ExternalReference == deployment.DesiredState.TargetServerUuid
            && serverBinding[0].Ownership == ProviderResourceOwnership.PreExisting
            && serverBinding[0].CreatedByOperationId is null;
        return valid
            ? CommandResult<ProviderReferenceSet>.Succeeded(new(project[0], environment[0], service[0]))
            : CommandResult<ProviderReferenceSet>.Failed(Conflict(
                "provider_reference_set_mismatch",
                "Stored deployment and managed-instance provider identities require manual reconciliation."));
    }

    private static bool Matches(
        DeploymentProviderResource resource,
        ManagedInstanceProviderResourceBinding binding) =>
        resource.ExternalReference == binding.ExternalReference
        && resource.Ownership == binding.Ownership
        && resource.CreatedByOperationId == binding.CreatedByOperationId;

    internal static IReadOnlyList<ManagedInstanceOperationalCapabilityView> BuildCapabilities(
        Domain.Infrastructure.InfrastructureConnection connection,
        ProviderResourceOwnership serviceOwnership,
        Uri? providerOrigin)
    {
        var lifecycleAvailable = serviceOwnership == ProviderResourceOwnership.CreatedByControlPlane
            && (CoolifyConnectionCapabilityPolicy.Supports(connection, CoolifyCapabilityNames.ServicesRestart)
                || CoolifyConnectionCapabilityPolicy.Supports(connection, CoolifyCapabilityNames.ServicesRedeploy));
        return
        [
            new(
                "provider-resource-readback",
                ManagedInstanceOperationalCapabilityState.ManualActionRequired,
                "coolify_service_domain_readback_unavailable",
                "Typed identity, placement, Compose, and environment readback is available; service-attributable domain readback is not.",
                providerOrigin),
            new(
                "database",
                ManagedInstanceOperationalCapabilityState.Unavailable,
                "coolify_database_contract_untyped",
                "The checked Coolify schema exposes database responses only as an untyped placeholder.",
                providerOrigin),
            new(
                "backup",
                ManagedInstanceOperationalCapabilityState.Unavailable,
                "coolify_backup_contract_untyped",
                "The checked Coolify schema exposes database backup responses only as an untyped placeholder.",
                providerOrigin),
            new(
                "logs",
                ManagedInstanceOperationalCapabilityState.Unavailable,
                "coolify_service_logs_contract_unverified",
                "The checked Coolify log route targets applications, not the managed Compose service identity.",
                providerOrigin),
            new(
                "typed-lifecycle-recovery",
                lifecycleAvailable
                    ? ManagedInstanceOperationalCapabilityState.Available
                    : ManagedInstanceOperationalCapabilityState.Unavailable,
                lifecycleAvailable
                    ? "managed_instance_hal_authoritative"
                    : serviceOwnership == ProviderResourceOwnership.CreatedByControlPlane
                        ? "coolify_lifecycle_capability_unavailable"
                        : "provider_resource_not_control_plane_owned",
                lifecycleAvailable
                    ? "Use only lifecycle actions advertised by the managed-instance HAL resource."
                    : "No provider mutation is available for this observation.",
                providerOrigin)
        ];
    }

    internal static Uri ProviderOrigin(Uri endpoint) =>
        new(endpoint.GetLeftPart(UriPartial.Authority), UriKind.Absolute);

    private static string Hash(params string[] values) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values))))
            .ToLowerInvariant();

    private static CommandResult<ProviderReconciliationView> Failed(ApplicationError error) =>
        CommandResult<ProviderReconciliationView>.Failed(error);

    private static ApplicationError Conflict(string code, string message) =>
        new(code, ApplicationErrorCategory.Conflict, message);

    private sealed record ProviderReferenceSet(
        DeploymentProviderResource Project,
        DeploymentProviderResource Environment,
        DeploymentProviderResource Service);

    private enum ProviderFailureKind
    {
        ReferenceDrift,
        ReadUnavailable
    }
}

public sealed class GetProviderReconciliationHistoryQueryHandler(
    ActivePartnerManagedInstanceAccess access,
    ActivePartnerDeploymentAccess deploymentAccess,
    IProviderReconciliationSnapshotRepository snapshots,
    IClock clock)
    : IRequestHandler<
        GetProviderReconciliationHistoryQuery,
        CommandResult<ProviderReconciliationHistoryView>>
{
    public async Task<CommandResult<ProviderReconciliationHistoryView>> Handle(
        GetProviderReconciliationHistoryQuery request,
        CancellationToken cancellationToken)
    {
        await new GetProviderReconciliationHistoryQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetInstanceContextAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (!context.IsSuccess)
        {
            return CommandResult<ProviderReconciliationHistoryView>.Failed(context.Error!);
        }

        var history = await snapshots.ListLatestAsync(
            request.ManagedEventInstanceId,
            request.MaximumCount,
            cancellationToken);
        Domain.Infrastructure.InfrastructureConnection? connection = null;
        if (context.Value!.Instance.DeploymentId is { } deploymentId)
        {
            var deploymentContext = await deploymentAccess.GetDeploymentContextAsync(
                deploymentId,
                cancellationToken);
            if (deploymentContext.IsSuccess
                && deploymentContext.Value!.Customer.Id == context.Value.Customer.Id)
            {
                connection = deploymentContext.Value.Connection;
            }
        }

        var canReconcileProvider = connection is not null
            && ActivePartnerDeploymentAccess.EnsureReconcilable(connection) is null;
        var providerOrigin = connection is null
            ? null
            : ReconcileManagedInstanceProviderCommandHandler.ProviderOrigin(connection.Endpoint);
        var viewedAt = clock.UtcNow;
        var items = history.Select(snapshot => ProviderReconciliationView.From(
                snapshot,
                viewedAt,
                canReconcileProvider,
                providerOrigin,
                connection is null
                    ? []
                    : ReconcileManagedInstanceProviderCommandHandler.BuildCapabilities(
                        connection,
                        snapshot.ServiceOwnership,
                        providerOrigin)))
            .ToArray();
        return CommandResult<ProviderReconciliationHistoryView>.Succeeded(
            new(request.ManagedEventInstanceId, canReconcileProvider, items));
    }
}

internal static class ProviderReconciliationDriftCodes
{
    public static string ToCode(ProviderReconciliationDriftCode code) =>
        code switch
        {
            ProviderReconciliationDriftCode.ProjectIdentity => "coolify-project-identity-drift",
            ProviderReconciliationDriftCode.EnvironmentIdentity => "coolify-environment-identity-drift",
            ProviderReconciliationDriftCode.ServerIdentity => "coolify-server-identity-drift",
            ProviderReconciliationDriftCode.ServiceIdentity => "coolify-service-identity-drift",
            ProviderReconciliationDriftCode.ServiceName => "coolify-service-name-drift",
            ProviderReconciliationDriftCode.ServicePlacement => "coolify-service-placement-drift",
            ProviderReconciliationDriftCode.ServiceCompose => "coolify-service-compose-drift",
            ProviderReconciliationDriftCode.ServiceEnvironment => "coolify-service-environment-drift",
            ProviderReconciliationDriftCode.ServiceEnvironmentIndeterminate =>
                "coolify-service-environment-indeterminate",
            ProviderReconciliationDriftCode.ServiceDomains => "coolify-service-domain-drift",
            ProviderReconciliationDriftCode.ServiceDomainsIndeterminate =>
                "coolify-service-domain-indeterminate",
            _ => throw new ArgumentOutOfRangeException(nameof(code))
        };
}

internal sealed class ReconcileManagedInstanceProviderCommandValidator
    : AbstractValidator<ReconcileManagedInstanceProviderCommand>
{
    public ReconcileManagedInstanceProviderCommandValidator() =>
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
}

internal sealed class GetProviderReconciliationHistoryQueryValidator
    : AbstractValidator<GetProviderReconciliationHistoryQuery>
{
    public GetProviderReconciliationHistoryQueryValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
        RuleFor(request => request.MaximumCount).InclusiveBetween(1, 100);
    }
}

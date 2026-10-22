// ABOUTME: Drives one leased provisioning step and persists restart-safe success, retry, or terminal evidence.
// ABOUTME: Keeps provider effects outside transactions while committing every attempt and external identity atomically.

using System.Globalization;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.Application.Features.Operations;

public sealed record ProvisioningExecutionSettings(
    TimeSpan LeaseDuration,
    TimeSpan InitialRetryDelay,
    TimeSpan MaximumRetryDelay);

public sealed partial class ProvisioningOperationProcessor(
    IOperationLeaseManager leaseManager,
    IProvisioningOperationRepository operationRepository,
    IDeploymentProviderResourceRepository resources,
    IEventDeploymentRepository deployments,
    IEventDeploymentRevisionRepository revisions,
    IManagedEventInstanceRepository managedInstances,
    IManagedInstanceProviderResourceBindingRepository managedInstanceBindings,
    IInfrastructureConnectionRepository connections,
    ICoolifyClient coolifyClient,
    IEventStackManifestBuilder manifestBuilder,
    DeploymentSpecificationCanonicalizer canonicalizer,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    IUuidGenerator uuidGenerator,
    IClock clock,
    IClientOnboardingOrderRepository? onboardingOrders = null,
    ControlPlaneWebhookPublicationEnqueuer? webhookPublications = null,
    IClientOnboardingTenantPreviewRepository? tenantPreviews = null,
    ICustomerProvisioningProfileRevisionRepository? customerProfiles = null,
    IManagedTenantBindingRepository? managedTenantBindings = null,
    IMachineCredentialMetadataRepository? machineCredentials = null,
    IInstanceSnapshotRepository? instanceSnapshots = null,
    IEventManagementClient? eventManagementClient = null,
    ClientOnboardingTenantProvisioning? tenantProvisioning = null,
    IClientOnboardingDedicatedPreviewRepository? dedicatedPreviews = null,
    IRegistrationChallengeRepository? registrationChallenges = null,
    IRegistrationBootstrapSecretStore? registrationBootstrapSecrets = null,
    IControlPlaneRegistrationEndpoint? registrationEndpoint = null,
    RegistrationChallengeCleanupProcessor? registrationChallengeCleanup = null,
    OperationalIncidentReconciler? operationalIncidents = null,
    ICustomerAccountRepository? customerAccounts = null,
    ICommercialAttributionRepository? commercialAttributions = null,
    IPartnerAccountRepository? partnerAccounts = null,
    ControlPlaneCapacityPolicyService? capacity = null)
{
    public async Task<bool> TryProcessNextAsync(
        string leaseOwner,
        ProvisioningExecutionSettings settings,
        CancellationToken cancellationToken) =>
        await TryProcessNextAsync(
            leaseOwner,
            settings,
            cancellationToken,
            cancellationToken);

    public async Task<bool> TryProcessNextAsync(
        string leaseOwner,
        ProvisioningExecutionSettings settings,
        CancellationToken claimCancellationToken,
        CancellationToken executionCancellationToken)
    {
        ValidateSettings(settings);
        var operation = await leaseManager.TryClaimNextAsync(
            leaseOwner,
            clock.UtcNow,
            settings.LeaseDuration,
            claimCancellationToken);
        if (operation is null)
        {
            return false;
        }

        var initialStep = operation.CurrentStep;
        using var activity = ControlPlaneTelemetry.StartActivity("operation.process");
        activity?.SetTag("operation.kind", operation.Kind.ToString());
        activity?.SetTag("operation.step", initialStep);
        try
        {
            await ProcessClaimedAsync(operation, leaseOwner, settings, executionCancellationToken);
            operation = await ReloadRequiredOperationAsync(operation.Id, executionCancellationToken);
            var outcome = operation.Status.ToString();
            activity?.SetTag("outcome", outcome);
            ControlPlaneTelemetry.RecordOperation(operation.Kind.ToString(), initialStep, outcome);
            return true;
        }
        catch (OperationCanceledException) when (executionCancellationToken.IsCancellationRequested)
        {
            activity?.SetTag("outcome", "Cancelled");
            ControlPlaneTelemetry.RecordOperation(operation.Kind.ToString(), initialStep, "Cancelled");
            if (!operation.Attempts.Any(attempt => attempt.Status == OperationAttemptStatus.Running))
            {
                using var releaseTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await leaseManager.ReleaseAsync(
                    operation.Id,
                    leaseOwner,
                    clock.UtcNow,
                    releaseTimeout.Token);
            }
            throw;
        }
        catch
        {
            activity?.SetTag("outcome", "Failed");
            ControlPlaneTelemetry.RecordOperation(operation.Kind.ToString(), initialStep, "Failed");
            throw;
        }
    }

    private async Task AppendCommercialFactAsync(
        string factKey,
        string evidenceType,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        Guid? expectedDeploymentId,
        string correlationId,
        DateTimeOffset effectiveAt,
        CancellationToken cancellationToken)
    {
        if (customerAccounts is null || commercialAttributions is null)
        {
            throw new InvalidOperationException("Commercial attribution persistence is unavailable.");
        }

        var customer = await customerAccounts.ReloadAsync(customerAccountId, cancellationToken);
        var instance = await managedInstances.ReloadAsync(managedEventInstanceId, cancellationToken);
        if (customer is null
            || customer.PartnerAccountId != partnerAccountId
            || instance is null
            || instance.CustomerAccountId != customer.Id
            || expectedDeploymentId is not null && instance.DeploymentId != expectedDeploymentId)
        {
            throw new InvalidOperationException("Commercial attribution ownership is inconsistent.");
        }

        if (instance.DeploymentId is { } deploymentId)
        {
            var deployment = await deployments.ReloadAsync(deploymentId, cancellationToken);
            if (deployment is null || deployment.CustomerAccountId != customer.Id)
            {
                throw new InvalidOperationException("Commercial deployment attribution is inconsistent.");
            }
        }

        await commercialAttributions.TryAddAsync(
            CommercialAttributionEntry.Create(
                uuidGenerator.New(),
                partnerAccountId,
                customer.Id,
                instance.DeploymentId,
                factKey,
                evidenceType,
                customer.CommercialAttributionReference ?? customer.Id.ToString("D"),
                correlationId,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["managedEventInstanceId"] = instance.Id.ToString("D"),
                    ["status"] = "Completed"
                },
                effectiveAt,
                effectiveAt),
            cancellationToken);
    }

    private async Task ProcessClaimedAsync(
        ProvisioningOperation operation,
        string leaseOwner,
        ProvisioningExecutionSettings settings,
        CancellationToken cancellationToken)
    {
        if (operation.Kind == ProvisioningOperationKind.ClientOnboarding)
        {
            await ProcessClientOnboardingAsync(
                operation,
                leaseOwner,
                cancellationToken);
            return;
        }

        if (operation.CancellationRequestedAt is not null
            && !ManagedInstanceLifecycleOperationPolicy.IsLifecycle(operation.Kind))
        {
            var cancelledAt = clock.UtcNow;
            var cancellationOperationId = operation.Id;
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    var lockedOperation = await ReloadRequiredOperationAsync(
                        cancellationOperationId,
                        transactionCancellationToken);
                    lockedOperation.AcknowledgeCancellation(leaseOwner, cancelledAt);
                    await AppendAuditAsync(
                        lockedOperation,
                        "provisioning-operation.cancelled",
                        AuditOutcome.Succeeded,
                        null,
                        cancelledAt,
                        transactionCancellationToken);
                },
                cancellationToken);
            return;
        }

        if (operation.Kind is ProvisioningOperationKind.Restart or ProvisioningOperationKind.Redeploy)
        {
            await ProcessManagedInstanceLifecycleAsync(
                operation,
                leaseOwner,
                settings,
                cancellationToken);
            return;
        }

        var context = await LoadContextAsync(operation, cancellationToken);
        if (!context.IsSuccess)
        {
            await FailPreconditionAsync(
                operation,
                leaseOwner,
                context.Error!,
                cancellationToken);
            return;
        }

        var attemptId = uuidGenerator.New();
        var startedAt = clock.UtcNow;
        var operationId = operation.Id;
        operation = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                lockedOperation.StartAttempt(
                    attemptId,
                    lockedOperation.CurrentStep,
                    leaseOwner,
                    startedAt);
                return lockedOperation;
            },
            cancellationToken);
        if (!await leaseManager.HeartbeatAsync(
                operation.Id,
                leaseOwner,
                clock.UtcNow,
                settings.LeaseDuration,
                cancellationToken))
        {
            return;
        }

        var outcome = await ExecuteStepAsync(
            operation,
            context.Value!,
            cancellationToken);
        var completedAt = clock.UtcNow;
        if (outcome.IsSuccess)
        {
            await CommitSuccessAsync(
                operation,
                attemptId,
                leaseOwner,
                outcome,
                completedAt,
                cancellationToken);
            return;
        }

        await CommitFailureAsync(
            operation,
            attemptId,
            leaseOwner,
            outcome.Error!,
            settings,
            completedAt,
            cancellationToken);
    }

    private async Task<CommandResult<ProvisioningContext>> LoadContextAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken)
    {
        if (operation.Kind != ProvisioningOperationKind.Provision
            || operation.ApprovedRevision is null
            || operation.SpecificationHash is null
            || operation.DesiredStateHash is null)
        {
            return ContextFailed(
                "operation_contract_invalid",
                "The provisioning operation contract is invalid.");
        }

        var deploymentId = RequiredDeploymentId(operation);
        var deployment = await deployments.GetByIdAsync(deploymentId, cancellationToken);
        var revision = await revisions.GetAsync(
            deploymentId,
            operation.ApprovedRevision.Value,
            cancellationToken);
        if (deployment is null
            || deployment.Status == EventDeploymentStatus.Archived
            || deployment.DesiredStateVersion != operation.DesiredStateVersion
            || revision is null
            || revision.Status != EventDeploymentRevisionStatus.Approved
            || revision.HasBlockedSteps
            || !string.Equals(revision.SpecificationHash, operation.SpecificationHash, StringComparison.Ordinal)
            || !string.Equals(revision.PreviewHash, operation.DesiredStateHash, StringComparison.Ordinal))
        {
            return ContextFailed(
                "approved_revision_changed",
                "The approved deployment revision no longer matches the scheduled operation.");
        }

        var (_, currentSpecificationHash) = canonicalizer.CanonicalizeSpecification(deployment.DesiredState);
        if (!string.Equals(currentSpecificationHash, operation.SpecificationHash, StringComparison.Ordinal))
        {
            return ContextFailed(
                "desired_state_changed",
                "The deployment desired state changed after provisioning was scheduled.");
        }

        var connection = await connections.GetByIdAsync(
            deployment.InfrastructureConnectionId,
            cancellationToken);
        if (connection is null)
        {
            return ContextFailed(
                "coolify_connection_not_ready",
                "The Coolify connection is unavailable.");
        }

        var capabilityError = operation.CurrentStep == ProvisioningOperationSteps.ReconcileObservedState
            ? ActivePartnerDeploymentAccess.EnsureReconcilable(connection)
            : ActivePartnerDeploymentAccess.EnsureProvisionable(connection, deployment.DesiredState);
        if (capabilityError is not null)
        {
            return ContextFailed(
                capabilityError.Code,
                capabilityError.RedactedMessage);
        }

        return CommandResult<ProvisioningContext>.Succeeded(new(
            deployment,
            revision,
            connection,
            EventDeploymentResourceNaming.Prefix(deployment.Id)));
    }

    private async Task CommitSuccessAsync(
        ProvisioningOperation operation,
        Guid attemptId,
        string leaseOwner,
        StepOutcome outcome,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken)
    {
        var operationId = operation.Id;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    true,
                    null,
                    null,
                    outcome.ExternalCorrelationReference,
                    completedAt);
                if (outcome.Resource is not null)
                {
                    await PersistResourceAsync(
                        lockedOperation,
                        outcome.Resource,
                        completedAt,
                        transactionCancellationToken);
                }

                var completedStep = lockedOperation.CurrentStep;
                if (outcome.NextStep == ProvisioningOperationSteps.Completed)
                {
                    lockedOperation.MarkSucceeded(
                        leaseOwner,
                        lockedOperation.DesiredStateVersion,
                        lockedOperation.DesiredStateHash!,
                        completedAt);
                }
                else
                {
                    lockedOperation.AdvanceStep(
                        leaseOwner,
                        completedStep,
                        outcome.NextStep,
                        completedAt);
                    lockedOperation.ReleaseLease(leaseOwner, completedAt);
                }

                await AppendAuditAsync(
                    lockedOperation,
                    outcome.NextStep == ProvisioningOperationSteps.Completed
                        ? "provisioning-operation.succeeded"
                        : "provisioning-operation.step-completed",
                    AuditOutcome.Succeeded,
                    outcome.Resource?.ExternalReference,
                    completedAt,
                    transactionCancellationToken,
                    completedStep);
            },
            cancellationToken);
    }

    private async Task PersistResourceAsync(
        ProvisioningOperation operation,
        ResourceObservation observation,
        DateTimeOffset observedAt,
        CancellationToken cancellationToken)
    {
        var existing = await resources.GetAsync(
            RequiredDeploymentId(operation),
            observation.Kind,
            observation.LogicalKey,
            cancellationToken);
        if (existing is null)
        {
            await resources.AddAsync(
                DeploymentProviderResource.Create(
                    uuidGenerator.New(),
                    RequiredDeploymentId(operation),
                    observation.InfrastructureConnectionId,
                    observation.Kind,
                    observation.LogicalKey,
                    observation.ExternalReference,
                    observation.Ownership,
                    observation.Ownership == ProviderResourceOwnership.CreatedByControlPlane
                        ? operation.Id
                        : null,
                    observedAt),
                cancellationToken);
            return;
        }

        existing.ConfirmObservation(
            observation.InfrastructureConnectionId,
            observation.ExternalReference,
            observedAt);
    }

    private async Task CommitFailureAsync(
        ProvisioningOperation operation,
        Guid attemptId,
        string leaseOwner,
        ApplicationError error,
        ProvisioningExecutionSettings settings,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken)
    {
        var operationId = operation.Id;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    false,
                    error.Code,
                    error.RedactedMessage,
                    null,
                    completedAt);
                var retry = error.Category == ApplicationErrorCategory.Dependency
                    && lockedOperation.Attempts.Count < ProvisioningOperation.MaximumAttempts;
                if (retry)
                {
                    lockedOperation.ScheduleRetry(
                        leaseOwner,
                        completedAt.Add(RetryDelay(lockedOperation.Attempts.Count, settings)),
                        completedAt);
                }
                else
                {
                    if (error.Code == "observed_state_drift"
                        || error.Code.EndsWith("_effect_ambiguous", StringComparison.Ordinal))
                    {
                        lockedOperation.MarkDrifted(leaseOwner, error.Code, completedAt);
                    }
                    else
                    {
                        lockedOperation.MarkFailed(leaseOwner, error.Code, completedAt);
                    }
                }

                await AppendAuditAsync(
                    lockedOperation,
                    retry
                        ? "provisioning-operation.retry-scheduled"
                        : "provisioning-operation.failed",
                    AuditOutcome.Failed,
                    null,
                    completedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task FailPreconditionAsync(
        ProvisioningOperation operation,
        string leaseOwner,
        ApplicationError error,
        CancellationToken cancellationToken)
    {
        var failedAt = clock.UtcNow;
        var operationId = operation.Id;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                lockedOperation.MarkFailed(leaseOwner, error.Code, failedAt);
                await AppendAuditAsync(
                    lockedOperation,
                    "provisioning-operation.failed",
                    AuditOutcome.Failed,
                    null,
                    failedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task<ProvisioningOperation> ReloadRequiredOperationAsync(
        Guid operationId,
        CancellationToken cancellationToken) =>
        await operationRepository.ReloadAsync(operationId, cancellationToken)
            ?? throw new InvalidOperationException("The provisioning operation no longer exists.");

    private async Task<ClientOnboardingOrder> ReloadRequiredOnboardingOrderAsync(
        Guid partnerAccountId,
        Guid orderId,
        CancellationToken cancellationToken) =>
        await onboardingOrders!.ReloadAsync(partnerAccountId, orderId, cancellationToken)
            ?? throw new InvalidOperationException("The client onboarding order no longer exists.");

    private async Task<ManagedEventInstance> ReloadRequiredManagedInstanceAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        await managedInstances.ReloadAsync(managedEventInstanceId, cancellationToken)
            ?? throw new InvalidOperationException("The managed Event instance no longer exists.");

    private Task AppendAuditAsync(
        ProvisioningOperation operation,
        string action,
        AuditOutcome outcome,
        string? externalReference,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken,
        string? completedStep = null)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["deploymentId"] = RequiredDeploymentId(operation).ToString("D"),
            ["revision"] = operation.ApprovedRevision?.ToString(CultureInfo.InvariantCulture) ?? "none",
            ["currentStep"] = operation.CurrentStep,
            ["status"] = operation.Status.ToString()
        };
        if (completedStep is not null)
        {
            metadata["completedStep"] = completedStep;
        }

        if (externalReference is not null)
        {
            metadata["externalReference"] = externalReference;
        }

        return auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Service,
                "provisioning-runner",
                action,
                "provisioning-operation",
                operation.Id.ToString("D"),
                outcome,
                operation.CorrelationId ?? operation.Id.ToString("D"),
                metadata,
                occurredAt),
            cancellationToken);
    }

    private static TimeSpan RetryDelay(int attemptCount, ProvisioningExecutionSettings settings)
    {
        var multiplier = Math.Pow(2, Math.Min(attemptCount - 1, 10));
        var ticks = Math.Min(
            settings.InitialRetryDelay.Ticks * multiplier,
            settings.MaximumRetryDelay.Ticks);
        return TimeSpan.FromTicks((long)ticks);
    }

    private static void ValidateSettings(ProvisioningExecutionSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.LeaseDuration <= TimeSpan.Zero
            || settings.LeaseDuration > ProvisioningOperation.MaximumLeaseDuration
            || settings.InitialRetryDelay <= TimeSpan.Zero
            || settings.MaximumRetryDelay < settings.InitialRetryDelay)
        {
            throw new ArgumentOutOfRangeException(nameof(settings));
        }
    }

    private static CommandResult<ProvisioningContext> ContextFailed(string code, string message) =>
        CommandResult<ProvisioningContext>.Failed(new ApplicationError(
            code,
            ApplicationErrorCategory.Conflict,
            message));

    private static Guid RequiredDeploymentId(ProvisioningOperation operation) =>
        operation.DeploymentId
        ?? throw new InvalidOperationException("The operation does not target a deployment.");

    private sealed record ProvisioningContext(
        EventDeployment Deployment,
        EventDeploymentRevision Revision,
        InfrastructureConnection Connection,
        string ResourcePrefix);

    private sealed record ResourceObservation(
        DeploymentProviderResourceKind Kind,
        string LogicalKey,
        string ExternalReference,
        Guid InfrastructureConnectionId,
        ProviderResourceOwnership Ownership);

    private sealed record StepOutcome(
        ApplicationError? Error,
        string NextStep,
        ResourceObservation? Resource = null,
        string? ExternalCorrelationReference = null)
    {
        public bool IsSuccess => Error is null;

        public static StepOutcome Succeeded(
            string nextStep,
            ResourceObservation? resource = null,
            string? externalCorrelationReference = null) =>
            new(null, nextStep, resource, externalCorrelationReference);

        public static StepOutcome Failed(ApplicationError error) =>
            new(error, string.Empty);
    }
}

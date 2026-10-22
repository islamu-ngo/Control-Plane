// ABOUTME: Executes dedicated client onboarding as a durable coordinator over the deployment runner.
// ABOUTME: Checkpoints registration, health, compatibility, provider bindings, callbacks, and cancellation.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;

namespace Event.ControlPlane.Application.Features.Operations;

public sealed partial class ProvisioningOperationProcessor
{
    private static readonly TimeSpan DedicatedPollDelay = TimeSpan.FromSeconds(5);

    private async Task ProcessClientOnboardingAsync(
        ProvisioningOperation operation,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var order = onboardingOrders is null
            ? null
            : await onboardingOrders.GetByOperationIdAsync(operation.Id, cancellationToken);
        if (order?.FulfillmentMode == ClientFulfillmentMode.TenantInExistingInstance)
        {
            await ProcessTenantOnboardingAsync(operation, order, leaseOwner, cancellationToken);
            return;
        }

        if (order?.FulfillmentMode != ClientFulfillmentMode.DedicatedInstance)
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "onboarding_operation_contract_invalid",
                    ApplicationErrorCategory.Conflict,
                    "The onboarding operation target is invalid."),
                cancellationToken);
            return;
        }

        await ProcessDedicatedOnboardingAsync(operation, order, leaseOwner, cancellationToken);
    }

    private async Task ProcessDedicatedOnboardingAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var context = await LoadDedicatedContextAsync(operation, order, cancellationToken);
        if (!context.IsSuccess)
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                context.Error!,
                cancellationToken);
            return;
        }

        if (operation.CancellationRequestedAt is not null)
        {
            await CancelDedicatedOnboardingAsync(operation, order, leaseOwner, cancellationToken);
            return;
        }

        switch (operation.CurrentStep)
        {
            case ProvisioningOperationSteps.DispatchClientOnboarding:
                await PrepareDedicatedInstanceAsync(
                    operation,
                    order,
                    context.Value!,
                    leaseOwner,
                    cancellationToken);
                return;
            case ProvisioningOperationSteps.PrepareDedicatedRegistration:
                await PrepareDedicatedRegistrationAsync(
                    operation,
                    order,
                    context.Value!,
                    leaseOwner,
                    cancellationToken);
                return;
            case ProvisioningOperationSteps.WaitForDedicatedProvisioning:
                await WaitForDedicatedProvisioningAsync(
                    operation,
                    order,
                    leaseOwner,
                    cancellationToken);
                return;
            case ProvisioningOperationSteps.WaitForDedicatedRegistration:
                await WaitForDedicatedRegistrationAsync(
                    operation,
                    order,
                    context.Value!,
                    leaseOwner,
                    cancellationToken);
                return;
            case ProvisioningOperationSteps.VerifyDedicatedHealth:
                await VerifyDedicatedHealthAsync(
                    operation,
                    order,
                    context.Value!,
                    leaseOwner,
                    cancellationToken);
                return;
            case ProvisioningOperationSteps.VerifyDedicatedPostflight:
                await VerifyDedicatedPostflightAsync(
                    operation,
                    order,
                    context.Value!,
                    leaseOwner,
                    cancellationToken);
                return;
            default:
                await FailDedicatedOnboardingAsync(
                    operation,
                    order,
                    leaseOwner,
                    new ApplicationError(
                        "dedicated_onboarding_step_invalid",
                        ApplicationErrorCategory.Conflict,
                        "The dedicated onboarding operation step is invalid."),
                    cancellationToken);
                return;
        }
    }

    private async Task<CommandResult<DedicatedOnboardingContext>> LoadDedicatedContextAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        CancellationToken cancellationToken)
    {
        if (dedicatedPreviews is null
            || customerProfiles is null
            || registrationChallenges is null
            || registrationBootstrapSecrets is null
            || registrationChallengeCleanup is null
            || machineCredentials is null
            || instanceSnapshots is null
            || eventManagementClient is null
            || webhookPublications is null
            || order.DedicatedOnboardingPreviewId is not { } previewId
            || order.DedicatedDeploymentId is not { } deploymentId
            || order.DedicatedDeploymentRevision is not { } deploymentRevision
            || operation.ApprovedRevision != deploymentRevision
            || !string.Equals(operation.SpecificationHash, order.DeploymentSpecificationHash, StringComparison.Ordinal)
            || !string.Equals(operation.DesiredStateHash, order.DeploymentPreviewHash, StringComparison.Ordinal))
        {
            return DedicatedContextFailed(
                "dedicated_onboarding_contract_invalid",
                "The durable dedicated onboarding contract is incomplete.");
        }

        var preview = await dedicatedPreviews.GetAsync(
            order.PartnerAccountId,
            previewId,
            cancellationToken);
        var profile = await customerProfiles.GetByIdAsync(
            order.PartnerAccountId,
            order.CustomerAccountId,
            order.RequestedProfileRevisionId,
            cancellationToken);
        var deployment = await deployments.GetByIdAsync(deploymentId, cancellationToken);
        var revision = await revisions.GetAsync(deploymentId, deploymentRevision, cancellationToken);
        var connection = deployment is null
            ? null
            : await connections.GetByIdAsync(deployment.InfrastructureConnectionId, cancellationToken);
        var instance = await managedInstances.GetByDeploymentIdAsync(deploymentId, cancellationToken);
        if (preview is null
            || profile is null
            || deployment is null
            || revision is null
            || connection is null
            || profile.Status != CustomerProvisioningProfileRevisionStatus.Approved
            || profile.Id != preview.ProfileRevisionId
            || !string.Equals(profile.ProfileHash, preview.ProfileHash, StringComparison.Ordinal)
            || !string.Equals(profile.ProfileHash, order.ProfileHash, StringComparison.Ordinal)
            || preview.DeploymentId != deployment.Id
            || preview.DeploymentRevisionId != revision.Id
            || preview.DeploymentRevision != revision.Revision
            || !string.Equals(preview.RequestHash, order.RequestHash, StringComparison.Ordinal)
            || !string.Equals(preview.SpecificationHash, revision.SpecificationHash, StringComparison.Ordinal)
            || !string.Equals(preview.DeploymentPreviewHash, revision.PreviewHash, StringComparison.Ordinal)
            || !string.Equals(preview.PreviewHash, order.PreviewHash, StringComparison.Ordinal)
            || revision.Status != EventDeploymentRevisionStatus.Approved
            || revision.HasBlockedSteps
            || deployment.Status == EventDeploymentStatus.Archived
            || deployment.CustomerAccountId != order.CustomerAccountId
            || deployment.DesiredStateVersion != revision.Revision
            || deployment.InfrastructureConnectionId != preview.InfrastructureConnectionId
            || connection.PartnerAccountId != order.PartnerAccountId
            || !string.Equals(
                ClientOnboardingDedicatedEvidence.ComputeCapabilityHash(connection),
                preview.CapabilityEvidenceHash,
                StringComparison.Ordinal)
            || !string.Equals(
                deployment.DesiredState.TargetServerUuid,
                preview.TargetServerUuid,
                StringComparison.Ordinal)
            || !ClientOnboardingDedicatedEvidence.MatchesProfile(profile.Profile, deployment.DesiredState)
            || (operation.CurrentStep is ProvisioningOperationSteps.DispatchClientOnboarding
                    or ProvisioningOperationSteps.PrepareDedicatedRegistration
                ? ActivePartnerDeploymentAccess.EnsureProvisionable(connection, deployment.DesiredState)
                : ActivePartnerDeploymentAccess.EnsureReconcilable(connection)) is not null
            || instance?.Id != order.PreparedManagedInstanceId)
        {
            return DedicatedContextFailed(
                "dedicated_onboarding_execution_binding_stale",
                "The approved profile, deployment revision, target, capability evidence, or request changed.");
        }

        var (_, currentSpecificationHash) = canonicalizer.CanonicalizeSpecification(deployment.DesiredState);
        return string.Equals(currentSpecificationHash, preview.SpecificationHash, StringComparison.Ordinal)
            ? CommandResult<DedicatedOnboardingContext>.Succeeded(new(
                preview,
                profile,
                deployment,
                revision,
                connection,
                instance))
            : DedicatedContextFailed(
                "dedicated_onboarding_execution_binding_stale",
                "The deployment desired state changed after onboarding approval.");
    }

    private async Task PrepareDedicatedInstanceAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        DedicatedOnboardingContext context,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        if (context.Instance is not null || order.PreparedManagedInstanceId is not null)
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "dedicated_instance_identity_conflict",
                    ApplicationErrorCategory.Conflict,
                    "The dedicated deployment already has a managed instance identity."),
                cancellationToken);
            return;
        }

        var partnerAccountId = order.PartnerAccountId;
        var customerAccountId = order.CustomerAccountId;
        var orderId = order.Id;
        var operationId = operation.Id;
        var deploymentId = context.Deployment.Id;
        var preparationError = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                if (partnerAccounts is null || customerAccounts is null || capacity is null)
                {
                    return new ApplicationError(
                        "dedicated_capacity_services_unavailable",
                        ApplicationErrorCategory.Unexpected,
                        "Dedicated managed-instance capacity services are unavailable.");
                }

                await capacity.AcquireLockAsync(partnerAccountId, transactionCancellationToken);
                var partner = await partnerAccounts.ReloadAsync(
                    partnerAccountId,
                    transactionCancellationToken);
                var customer = await customerAccounts.ReloadAsync(
                    customerAccountId,
                    transactionCancellationToken);
                var lockedOrder = await onboardingOrders!.ReloadAsync(
                    partnerAccountId,
                    orderId,
                    transactionCancellationToken);
                var lockedOperation = await operationRepository.ReloadAsync(
                    operationId,
                    transactionCancellationToken);
                var deployment = await deployments.ReloadAsync(
                    deploymentId,
                    transactionCancellationToken);
                if (partner is null
                    || partner.Status != AccountStatus.Active
                    || customer is null
                    || customer.PartnerAccountId != partner.Id
                    || customer.Status != AccountStatus.Active
                    || lockedOrder is null
                    || lockedOrder.CustomerAccountId != customer.Id
                    || lockedOrder.FulfillmentMode != ClientFulfillmentMode.DedicatedInstance
                    || lockedOrder.CurrentOperationId != operationId
                    || lockedOrder.PreparedManagedInstanceId is not null
                    || lockedOperation is null
                    || lockedOperation.ClientOnboardingOrderId != lockedOrder.Id
                    || lockedOperation.Status is not (
                        ProvisioningOperationStatus.Pending or ProvisioningOperationStatus.Running)
                    || deployment is null
                    || deployment.Id != lockedOrder.DedicatedDeploymentId
                    || deployment.CustomerAccountId != customer.Id
                    || deployment.Status == EventDeploymentStatus.Archived)
                {
                    return new ApplicationError(
                        "dedicated_instance_reservation_stale",
                        ApplicationErrorCategory.Conflict,
                        "The dedicated reservation, customer, operation, or deployment changed before materialization.");
                }

                var capacityError = await capacity.CheckManagedInstanceMaterializationCapacityAsync(
                    partner,
                    customer.Id,
                    lockedOrder.Id,
                    lockedOperation.Id,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    return capacityError;
                }

                if (await managedInstances.GetByDeploymentIdAsync(
                        deployment.Id,
                        transactionCancellationToken) is not null)
                {
                    return new ApplicationError(
                        "dedicated_instance_identity_conflict",
                        ApplicationErrorCategory.Conflict,
                        "The dedicated deployment already has a managed instance identity.");
                }

                var now = clock.UtcNow;
                var instance = ManagedEventInstance.CreatePendingProvisioned(
                    uuidGenerator.New(),
                    customer.Id,
                    deployment.Id,
                    deployment.DisplayName,
                    EventDeploymentMode.SingleTenant,
                    ManagedEventEnvironment.Production,
                    deployment.DesiredState.Domains.PublicBaseUri,
                    now);
                var challengeId = uuidGenerator.New();
                var attemptId = uuidGenerator.New();
                lockedOperation.StartAttempt(
                    attemptId,
                    ProvisioningOperationSteps.DispatchClientOnboarding,
                    leaseOwner,
                    now);
                await managedInstances.AddAsync(instance, transactionCancellationToken);
                lockedOrder.PrepareDedicatedExecution(instance.Id, challengeId, now);
                lockedOperation.CompleteAttempt(attemptId, leaseOwner, true, null, null, null, now);
                lockedOperation.AdvanceStep(
                    leaseOwner,
                    ProvisioningOperationSteps.DispatchClientOnboarding,
                    ProvisioningOperationSteps.PrepareDedicatedRegistration,
                    now);
                lockedOperation.ReleaseLease(leaseOwner, now);
                await AppendDedicatedAuditAsync(
                    lockedOperation,
                    lockedOrder,
                    "client-onboarding.dedicated-instance-prepared",
                    AuditOutcome.Succeeded,
                    instance.Id.ToString("D"),
                    now,
                    transactionCancellationToken);

                return null;
            },
            cancellationToken);

        if (preparationError is not null)
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                preparationError,
                cancellationToken);
        }
    }

    private async Task PrepareDedicatedRegistrationAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        DedicatedOnboardingContext context,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        if (order.PreparedManagedInstanceId is not { } instanceId
            || order.RegistrationChallengeId is not { } challengeId
            || context.Instance?.Id != instanceId)
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "dedicated_registration_contract_invalid",
                    ApplicationErrorCategory.Conflict,
                    "The prepared registration identities are invalid."),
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
                    ProvisioningOperationSteps.PrepareDedicatedRegistration,
                    leaseOwner,
                    startedAt);
                return lockedOperation;
            },
            cancellationToken);

        try
        {
            await registrationBootstrapSecrets!.UseOrCreateAsync(
                challengeId,
                async (token, callbackCancellationToken) =>
                {
                    var tokenBytes = new byte[Encoding.UTF8.GetByteCount(token.Span)];
                    Encoding.UTF8.GetBytes(token.Span, tokenBytes);
                    var tokenHash = SHA256.HashData(tokenBytes);
                    CryptographicOperations.ZeroMemory(tokenBytes);
                    try
                    {
                        await CommitDedicatedRegistrationAsync(
                            operation,
                            order,
                            context,
                            attemptId,
                            challengeId,
                            tokenHash,
                            leaseOwner,
                            callbackCancellationToken);
                    }
                    finally
                    {
                        CryptographicOperations.ZeroMemory(tokenHash);
                    }

                    return true;
                },
                cancellationToken);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or CryptographicException
            or KeyNotFoundException)
        {
            await CompleteDedicatedAttemptFailureAsync(
                operation,
                order,
                attemptId,
                leaseOwner,
                new ApplicationError(
                    "dedicated_registration_secret_unavailable",
                    ApplicationErrorCategory.Dependency,
                    "The ephemeral registration secret store is unavailable."),
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            await CompleteDedicatedAttemptFailureAsync(
                operation,
                order,
                attemptId,
                leaseOwner,
                new ApplicationError(
                    "dedicated_registration_binding_conflict",
                    ApplicationErrorCategory.Conflict,
                    "The registration or deployment operation binding conflicts with persisted evidence."),
                cancellationToken);
        }
    }

    private async Task CommitDedicatedRegistrationAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        DedicatedOnboardingContext context,
        Guid attemptId,
        Guid challengeId,
        byte[] tokenHash,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var completedAt = clock.UtcNow;
        var operationId = operation.Id;
        var partnerAccountId = order.PartnerAccountId;
        var orderId = order.Id;
        var deploymentId = context.Deployment.Id;
        var deploymentRevision = context.Revision.Revision;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                var lockedOrder = await ReloadRequiredOnboardingOrderAsync(
                    partnerAccountId,
                    orderId,
                    transactionCancellationToken);
                var lockedDeployment = await deployments.ReloadAsync(
                    deploymentId,
                    transactionCancellationToken)
                    ?? throw new InvalidOperationException("The dedicated deployment no longer exists.");
                var lockedRevision = await revisions.ReloadAsync(
                    deploymentId,
                    deploymentRevision,
                    transactionCancellationToken)
                    ?? throw new InvalidOperationException("The dedicated deployment revision no longer exists.");
                var challenge = await registrationChallenges!.GetByIdAsync(
                    challengeId,
                    transactionCancellationToken);
                if (challenge is null)
                {
                    challenge = RegistrationChallenge.CreateSha256(
                        challengeId,
                        lockedDeployment.Id,
                        lockedOrder.PreparedManagedInstanceId!.Value,
                        tokenHash,
                        maximumAttempts: 5,
                        completedAt,
                        completedAt.Add(RegistrationChallenge.MaximumLifetime));
                    await registrationChallenges.AddAsync(challenge, transactionCancellationToken);
                }
                else if (challenge.ManagedEventInstanceId != lockedOrder.PreparedManagedInstanceId
                    || challenge.DeploymentId != lockedDeployment.Id
                    || !CryptographicOperations.FixedTimeEquals(challenge.ChallengeHash, tokenHash))
                {
                    throw new InvalidOperationException("The persisted registration challenge conflicts with its bootstrap secret.");
                }

                var child = lockedOrder.EventDeploymentProvisioningOperationId is { } childId
                    ? await operationsByIdAsync(childId, transactionCancellationToken)
                    : null;
                if (child is null
                    && await FindDeploymentOperationAsync(
                        lockedDeployment.Id,
                        lockedRevision.Revision,
                        transactionCancellationToken) is not null)
                {
                    throw new InvalidOperationException(
                        "The approved deployment revision already belongs to another provisioning operation.");
                }

                if (child is null)
                {
                    child = ProvisioningOperation.CreateInternalProvision(
                        uuidGenerator.New(),
                        lockedDeployment.Id,
                        lockedDeployment.DesiredStateVersion,
                        lockedRevision.Revision,
                        lockedRevision.SpecificationHash,
                        lockedRevision.PreviewHash,
                        lockedOperation.CorrelationId ?? lockedOperation.Id.ToString("N"),
                        completedAt);
                    await AddOperationAsync(child, transactionCancellationToken);
                }

                EnsureChildDeploymentOperation(lockedDeployment, lockedRevision, child);
                lockedOrder.RecordEventDeploymentProvisioningOperation(child.Id, completedAt);
                lockedOrder.WaitForProvider(completedAt);
                lockedOrder.AppendEvent(
                    uuidGenerator.New(),
                    ClientOnboardingOrderEventKind.WaitingForProvider,
                    "provisioning-operation-runner",
                    lockedOperation.CorrelationId ?? lockedOperation.Id.ToString("N"),
                    lockedOperation.Id,
                    null,
                    completedAt);
                await webhookPublications!.EnqueueAsync(
                        lockedOrder,
                        lockedOrder.Events[^1],
                        transactionCancellationToken);
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    true,
                    null,
                    null,
                    child.Id.ToString("D"),
                    completedAt);
                lockedOperation.AdvanceStep(
                    leaseOwner,
                    ProvisioningOperationSteps.PrepareDedicatedRegistration,
                    ProvisioningOperationSteps.WaitForDedicatedProvisioning,
                    completedAt);
                lockedOperation.ReleaseLease(leaseOwner, completedAt);
                await AppendDedicatedAuditAsync(
                    lockedOperation,
                    lockedOrder,
                    "client-onboarding.dedicated-provisioning-scheduled",
                    AuditOutcome.Succeeded,
                    child.Id.ToString("D"),
                    completedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private Task<ProvisioningOperation?> operationsByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        operationRepository.GetByIdAsync(id, cancellationToken);

    private Task AddOperationAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken) =>
        operationRepository.AddAsync(operation, cancellationToken);

    private Task<ProvisioningOperation?> FindDeploymentOperationAsync(
        Guid deploymentId,
        long deploymentRevision,
        CancellationToken cancellationToken) =>
        operationRepository.GetByDeploymentRevisionAsync(
            deploymentId,
            deploymentRevision,
            cancellationToken);

    private static void EnsureChildDeploymentOperation(
        EventDeployment deployment,
        EventDeploymentRevision revision,
        ProvisioningOperation child)
    {
        if (child.Kind != ProvisioningOperationKind.Provision
            || child.DeploymentId != deployment.Id
            || child.ApprovedRevision != revision.Revision
            || child.DesiredStateVersion != deployment.DesiredStateVersion
            || !string.Equals(child.SpecificationHash, revision.SpecificationHash, StringComparison.Ordinal)
            || !string.Equals(child.DesiredStateHash, revision.PreviewHash, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The deployment operation conflicts with dedicated onboarding evidence.");
        }
    }

    private async Task WaitForDedicatedProvisioningAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var child = order.EventDeploymentProvisioningOperationId is { } childId
            ? await operationRepository.GetByIdAsync(childId, cancellationToken)
            : null;
        if (child is null)
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "dedicated_deployment_operation_missing",
                    ApplicationErrorCategory.Conflict,
                    "The deployment provisioning operation is missing."),
                cancellationToken);
            return;
        }

        if (child.Status is ProvisioningOperationStatus.Pending or ProvisioningOperationStatus.Running)
        {
            await DeferDedicatedPollAsync(operation, leaseOwner, cancellationToken);
            return;
        }

        if (child.Status != ProvisioningOperationStatus.Succeeded)
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    child.ReconciliationStatus == OperationReconciliationStatus.Drifted
                        ? "dedicated_provider_manual_reconciliation_required"
                        : child.TerminalErrorCode ?? "dedicated_provider_provisioning_failed",
                    ApplicationErrorCategory.Dependency,
                    "The dedicated provider operation did not complete safely."),
                cancellationToken,
                markDrifted: child.ReconciliationStatus == OperationReconciliationStatus.Drifted);
            return;
        }

        var completedAt = clock.UtcNow;
        var operationId = operation.Id;
        var partnerAccountId = order.PartnerAccountId;
        var orderId = order.Id;
        var completedChildId = child.Id;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                var lockedOrder = await ReloadRequiredOnboardingOrderAsync(
                    partnerAccountId,
                    orderId,
                    transactionCancellationToken);
                CompleteDedicatedStep(
                    lockedOperation,
                    leaseOwner,
                    ProvisioningOperationSteps.WaitForDedicatedProvisioning,
                    ProvisioningOperationSteps.WaitForDedicatedRegistration,
                    completedChildId.ToString("D"),
                    completedAt);
                lockedOrder.WaitForEventRegistration(completedAt);
                lockedOrder.AppendEvent(
                    uuidGenerator.New(),
                    ClientOnboardingOrderEventKind.WaitingForEventRegistration,
                    "provisioning-operation-runner",
                    lockedOperation.CorrelationId ?? lockedOperation.Id.ToString("N"),
                    lockedOperation.Id,
                    null,
                    completedAt);
                await webhookPublications!.EnqueueAsync(
                        lockedOrder,
                        lockedOrder.Events[^1],
                        transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task WaitForDedicatedRegistrationAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        DedicatedOnboardingContext context,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var instance = context.Instance!;
        if (instance.RegistrationState == InstanceRegistrationState.Pending)
        {
            var challenge = order.RegistrationChallengeId is { } challengeId
                ? await registrationChallenges!.GetByIdAsync(challengeId, cancellationToken)
                : null;
            if (challenge is not null && clock.UtcNow >= challenge.ExpiresAt)
            {
                if (!await registrationChallengeCleanup!.TryCleanupAsync(
                        challenge.Id,
                        RegistrationChallengeCleanupReason.Expired,
                        cancellationToken))
                {
                    await DeferDedicatedPollAsync(operation, leaseOwner, cancellationToken);
                    return;
                }

                await FailDedicatedOnboardingAsync(
                    operation,
                    order,
                    leaseOwner,
                    new ApplicationError(
                        "dedicated_registration_expired",
                        ApplicationErrorCategory.Dependency,
                        "The Event registration challenge expired."),
                    cancellationToken);
                return;
            }

            await DeferDedicatedPollAsync(operation, leaseOwner, cancellationToken);
            return;
        }

        if (instance.RegistrationState != InstanceRegistrationState.Registered
            || instance.TrustState != InstanceTrustState.Trusted
            || instance.EventDeploymentMode != EventDeploymentMode.SingleTenant)
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "dedicated_registration_contract_mismatch",
                    ApplicationErrorCategory.Conflict,
                    "The registered Event identity does not match the dedicated contract."),
                cancellationToken);
            return;
        }

        if (!await registrationChallengeCleanup!.TryCleanupAsync(
                order.RegistrationChallengeId!.Value,
                RegistrationChallengeCleanupReason.Consumed,
                cancellationToken))
        {
            await DeferDedicatedPollAsync(operation, leaseOwner, cancellationToken);
            return;
        }

        await AdvanceDedicatedReadStepAsync(
            operation,
            leaseOwner,
            ProvisioningOperationSteps.WaitForDedicatedRegistration,
            ProvisioningOperationSteps.VerifyDedicatedHealth,
            instance.EventInstanceId!.Value.ToString("D"),
            cancellationToken);
    }

    private async Task VerifyDedicatedHealthAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        DedicatedOnboardingContext context,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var credential = await GetDedicatedCredentialAsync(context.Instance!, cancellationToken);
        if (!credential.IsSuccess)
        {
            await DeferOrFailDedicatedReadAsync(
                operation,
                order,
                leaseOwner,
                credential.Error!,
                cancellationToken);
            return;
        }

        var result = await eventManagementClient!.GetStatusAsync(
            context.Instance!,
            credential.Value!,
            cancellationToken);
        if (!result.IsSuccess)
        {
            await DeferOrFailDedicatedReadAsync(
                operation,
                order,
                leaseOwner,
                result.Error!,
                cancellationToken);
            return;
        }

        var status = result.Value!;
        if (status.EventInstanceId != context.Instance!.EventInstanceId
            || status.DeploymentMode != EventDeploymentMode.SingleTenant
            || !string.Equals(status.EventVersion, context.Deployment.DesiredState.EventVersion, StringComparison.Ordinal)
            || !string.Equals(status.ManagementApiVersion, EventManagementContract.ApiVersion, StringComparison.Ordinal)
            || !string.Equals(status.RegistrationState, "Registered", StringComparison.OrdinalIgnoreCase))
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "dedicated_health_identity_mismatch",
                    ApplicationErrorCategory.Conflict,
                    "The Event health identity does not match the approved deployment."),
                cancellationToken);
            return;
        }

        if (status.HealthState != InstanceHealthState.Healthy
            || status.ObservedAt > clock.UtcNow
            || clock.UtcNow - status.ObservedAt > TimeSpan.FromMinutes(1))
        {
            await DeferDedicatedPollAsync(operation, leaseOwner, cancellationToken);
            return;
        }

        var receivedAt = clock.UtcNow;
        var operationId = operation.Id;
        var managedInstanceId = context.Instance.Id;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                await instanceSnapshots!.AddAsync(
                    InstanceSnapshot.Create(
                        uuidGenerator.New(),
                        managedInstanceId,
                        status.HealthState,
                        InstanceCompatibilityState.Compatible,
                        status.EventVersion,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["source"] = "dedicated-onboarding"
                        },
                        status.ObservedAt,
                        receivedAt),
                    transactionCancellationToken);
                CompleteDedicatedStep(
                    lockedOperation,
                    leaseOwner,
                    ProvisioningOperationSteps.VerifyDedicatedHealth,
                    ProvisioningOperationSteps.VerifyDedicatedPostflight,
                    status.EventInstanceId.ToString("D"),
                    receivedAt);
            },
            cancellationToken);
    }

    private async Task VerifyDedicatedPostflightAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        DedicatedOnboardingContext context,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var credential = await GetDedicatedCredentialAsync(context.Instance!, cancellationToken);
        if (!credential.IsSuccess)
        {
            await DeferOrFailDedicatedReadAsync(
                operation,
                order,
                leaseOwner,
                credential.Error!,
                cancellationToken);
            return;
        }

        var result = await eventManagementClient!.GetUpgradePostflightAsync(
            context.Instance!,
            credential.Value!,
            context.Deployment.DesiredState.EventVersion,
            EventManagementContract.ApiVersion,
            cancellationToken);
        if (!result.IsSuccess)
        {
            await DeferOrFailDedicatedReadAsync(
                operation,
                order,
                leaseOwner,
                result.Error!,
                cancellationToken);
            return;
        }

        var postflight = result.Value!;
        if (postflight.ManagedInstanceId != context.Instance!.Id
            || postflight.EventInstanceId != context.Instance.EventInstanceId
            || postflight.DeploymentMode != EventDeploymentMode.SingleTenant
            || !string.Equals(postflight.CurrentEventVersion, context.Deployment.DesiredState.EventVersion, StringComparison.Ordinal)
            || !string.Equals(postflight.ExpectedEventVersion, context.Deployment.DesiredState.EventVersion, StringComparison.Ordinal)
            || !string.Equals(postflight.CurrentManagementApiVersion, EventManagementContract.ApiVersion, StringComparison.Ordinal)
            || !string.Equals(postflight.ExpectedManagementApiVersion, EventManagementContract.ApiVersion, StringComparison.Ordinal)
            || !string.Equals(postflight.RegistrationState, "Registered", StringComparison.OrdinalIgnoreCase)
            || postflight.HealthState != InstanceHealthState.Healthy
            || postflight.ObservedAt > clock.UtcNow
            || clock.UtcNow - postflight.ObservedAt > TimeSpan.FromMinutes(1)
            || !postflight.Verified
            || postflight.Blockers.Count != 0)
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "dedicated_postflight_failed",
                    ApplicationErrorCategory.Conflict,
                    "The Event postflight did not verify the approved deployment."),
                cancellationToken);
            return;
        }

        await CompleteDedicatedOnboardingAsync(
            operation,
            order,
            context,
            leaseOwner,
            cancellationToken);
    }

    private async Task CompleteDedicatedOnboardingAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        DedicatedOnboardingContext context,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        if (context.Instance!.DeploymentId != context.Deployment.Id)
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "dedicated_provider_bindings_mismatch",
                    ApplicationErrorCategory.Conflict,
                    "The managed instance deployment binding requires manual reconciliation."),
                cancellationToken,
                markDrifted: true);
            return;
        }

        var deploymentId = context.Deployment.Id;
        var managedInstanceId = context.Instance.Id;
        var expectedInfrastructureConnectionId = context.Connection.Id;
        var expectedTargetServerUuid = context.Deployment.DesiredState.TargetServerUuid;
        var deploymentResources = await resources.ListByDeploymentAsync(
            deploymentId,
            cancellationToken);
        var expectedKinds = new[]
        {
            DeploymentProviderResourceKind.Project,
            DeploymentProviderResourceKind.Environment,
            DeploymentProviderResourceKind.Service
        };
        if (deploymentResources.Count != expectedKinds.Length
            || expectedKinds.Any(kind => deploymentResources.Count(resource => resource.Kind == kind) != 1))
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "dedicated_provider_bindings_incomplete",
                    ApplicationErrorCategory.Conflict,
                    "The dedicated provider resource evidence is incomplete."),
                cancellationToken);
            return;
        }

        var expectedBindings = BuildDedicatedProviderBindingExpectations(
            deploymentId,
            managedInstanceId,
            expectedInfrastructureConnectionId,
            expectedTargetServerUuid,
            deploymentResources);

        var currentBindings = await managedInstanceBindings.ListByInstanceAsync(
            context.Instance.Id,
            cancellationToken);
        if (currentBindings.Count != 0
            && !HasExactDedicatedProviderBindings(
                context.Instance,
                context.Deployment.Id,
                expectedBindings,
                currentBindings))
        {
            await FailDedicatedOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "dedicated_provider_bindings_mismatch",
                    ApplicationErrorCategory.Conflict,
                    "The managed instance provider bindings require manual reconciliation."),
                cancellationToken,
                markDrifted: true);
            return;
        }

        var completedAt = clock.UtcNow;
        var operationId = operation.Id;
        var partnerAccountId = order.PartnerAccountId;
        var orderId = order.Id;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                var lockedOrder = await ReloadRequiredOnboardingOrderAsync(
                    partnerAccountId,
                    orderId,
                    transactionCancellationToken);
                var lockedInstance = await ReloadRequiredManagedInstanceAsync(
                    managedInstanceId,
                    transactionCancellationToken);
                var lockedDeployment = await deployments.ReloadAsync(
                    deploymentId,
                    transactionCancellationToken);
                if (lockedDeployment is null
                    || lockedInstance.DeploymentId != lockedDeployment.Id
                    || lockedDeployment.InfrastructureConnectionId != expectedInfrastructureConnectionId)
                {
                    throw new InvalidOperationException(
                        "The managed instance deployment evidence changed before completion.");
                }

                var attemptResources = await resources.ListByDeploymentAsync(
                    deploymentId,
                    transactionCancellationToken);
                if (attemptResources.Count != expectedKinds.Length
                    || expectedKinds.Any(
                        kind => attemptResources.Count(resource => resource.Kind == kind) != 1))
                {
                    throw new InvalidOperationException(
                        "The deployment provider resources changed before completion.");
                }

                var attemptExpectedBindings = BuildDedicatedProviderBindingExpectations(
                    deploymentId,
                    managedInstanceId,
                    lockedDeployment.InfrastructureConnectionId,
                    lockedDeployment.DesiredState.TargetServerUuid,
                    attemptResources);
                var lockedBindings = await managedInstanceBindings.ListByInstanceAsync(
                    managedInstanceId,
                    transactionCancellationToken);
                if (lockedBindings.Count != 0
                    && !HasExactDedicatedProviderBindings(
                        lockedInstance,
                        deploymentId,
                        attemptExpectedBindings,
                        lockedBindings))
                {
                    throw new InvalidOperationException(
                        "The managed instance provider bindings changed before completion.");
                }

                if (lockedBindings.Count == 0)
                {
                    foreach (var expected in attemptExpectedBindings)
                    {
                        await managedInstanceBindings.AddAsync(
                            ManagedInstanceProviderResourceBinding.Create(
                                uuidGenerator.New(),
                                expected.ManagedEventInstanceId,
                                expected.InfrastructureConnectionId,
                                expected.Kind,
                                expected.Role,
                                expected.ExternalReference,
                                expected.Ownership,
                                expected.CreatedByOperationId,
                                completedAt),
                            transactionCancellationToken);
                    }
                }

                var attemptId = uuidGenerator.New();
                lockedOperation.StartAttempt(
                    attemptId,
                    ProvisioningOperationSteps.VerifyDedicatedPostflight,
                    leaseOwner,
                    completedAt);
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    true,
                    null,
                    null,
                    lockedInstance.EventInstanceId!.Value.ToString("D"),
                    completedAt);
                lockedOrder.CompleteWithManagedInstance(lockedInstance.Id, completedAt);
                lockedOrder.AppendEvent(
                    uuidGenerator.New(),
                    ClientOnboardingOrderEventKind.Completed,
                    "provisioning-operation-runner",
                    lockedOperation.CorrelationId ?? lockedOperation.Id.ToString("N"),
                    lockedOperation.Id,
                    null,
                    completedAt);
                await webhookPublications!.EnqueueAsync(
                        lockedOrder,
                        lockedOrder.Events[^1],
                        transactionCancellationToken);
                lockedOperation.MarkSucceeded(
                    leaseOwner,
                    lockedOperation.DesiredStateVersion,
                    lockedOperation.DesiredStateHash!,
                    completedAt);
                await AppendCommercialFactAsync(
                    $"managed-event-instance:{lockedInstance.Id:D}:dedicated-completed",
                    "managed-instance.dedicated-completed",
                    lockedOrder.PartnerAccountId,
                    lockedOrder.CustomerAccountId,
                    lockedInstance.Id,
                    deploymentId,
                    lockedOperation.CorrelationId ?? lockedOperation.Id.ToString("N"),
                    completedAt,
                    transactionCancellationToken);
                await AppendDedicatedAuditAsync(
                    lockedOperation,
                    lockedOrder,
                    "client-onboarding.dedicated-completed",
                    AuditOutcome.Succeeded,
                    lockedInstance.Id.ToString("D"),
                    completedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private static bool HasExactDedicatedProviderBindings(
        ManagedEventInstance instance,
        Guid deploymentId,
        IReadOnlyList<DedicatedProviderBindingExpectation> expectedBindings,
        IReadOnlyList<ManagedInstanceProviderResourceBinding> currentBindings) =>
        instance.DeploymentId == deploymentId
        && currentBindings.Count == expectedBindings.Count
        && expectedBindings.All(expected =>
            expected.DeploymentId == deploymentId
            && currentBindings.Count(expected.Matches) == 1)
        && currentBindings.All(current =>
            expectedBindings.Count(expected => expected.Matches(current)) == 1);

    private static IReadOnlyList<DedicatedProviderBindingExpectation>
        BuildDedicatedProviderBindingExpectations(
            Guid deploymentId,
            Guid managedInstanceId,
            Guid infrastructureConnectionId,
            string targetServerUuid,
            IReadOnlyList<DeploymentProviderResource> deploymentResources)
    {
        var expectations = new List<DedicatedProviderBindingExpectation>
        {
            new(
                deploymentId,
                managedInstanceId,
                infrastructureConnectionId,
                ManagedInstanceProviderResourceKind.Server,
                ManagedInstanceProviderResourceRole.Placement,
                targetServerUuid,
                ProviderResourceOwnership.PreExisting,
                null)
        };
        foreach (var resource in deploymentResources)
        {
            var (kind, role) = resource.Kind switch
            {
                DeploymentProviderResourceKind.Project => (
                    ManagedInstanceProviderResourceKind.Project,
                    ManagedInstanceProviderResourceRole.Placement),
                DeploymentProviderResourceKind.Environment => (
                    ManagedInstanceProviderResourceKind.Environment,
                    ManagedInstanceProviderResourceRole.Placement),
                DeploymentProviderResourceKind.Service => (
                    ManagedInstanceProviderResourceKind.Service,
                    ManagedInstanceProviderResourceRole.Runtime),
                _ => throw new InvalidOperationException("Unexpected dedicated provider resource kind.")
            };
            expectations.Add(new(
                deploymentId,
                managedInstanceId,
                resource.InfrastructureConnectionId,
                kind,
                role,
                resource.ExternalReference,
                resource.Ownership,
                resource.CreatedByOperationId));
        }

        return expectations;
    }

    private sealed record DedicatedProviderBindingExpectation(
        Guid DeploymentId,
        Guid ManagedEventInstanceId,
        Guid InfrastructureConnectionId,
        ManagedInstanceProviderResourceKind Kind,
        ManagedInstanceProviderResourceRole Role,
        string ExternalReference,
        ProviderResourceOwnership Ownership,
        Guid? CreatedByOperationId)
    {
        public bool Matches(ManagedInstanceProviderResourceBinding current) =>
            current.ManagedEventInstanceId == ManagedEventInstanceId
            && current.InfrastructureConnectionId == InfrastructureConnectionId
            && current.Kind == Kind
            && current.Role == Role
            && string.Equals(current.ExternalReference, ExternalReference, StringComparison.Ordinal)
            && current.Ownership == Ownership
            && current.CreatedByOperationId == CreatedByOperationId;
    }

    private async Task<CommandResult<EventMachineCredential>> GetDedicatedCredentialAsync(
        ManagedEventInstance instance,
        CancellationToken cancellationToken)
    {
        var credential = await machineCredentials!.GetActiveByDirectionAsync(
            instance.Id,
            MachineCredentialDirection.ControlPlaneToEvent,
            clock.UtcNow,
            cancellationToken);
        return credential is not null
            && credential.Scopes.Contains(EventManagementContract.ControlPlaneReadScope, StringComparer.Ordinal)
            && credential.Scopes.Contains(EventManagementContract.ControlPlaneWriteScope, StringComparer.Ordinal)
                ? CommandResult<EventMachineCredential>.Succeeded(new(
                    credential.KeyId,
                    new MachineCredentialReference(credential.CredentialReference)))
                : CommandResult<EventMachineCredential>.Failed(new ApplicationError(
                    "event_management_credential_unavailable",
                    ApplicationErrorCategory.Dependency,
                    "An active directional Event credential is required."));
    }

    private async Task DeferOrFailDedicatedReadAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string leaseOwner,
        ApplicationError error,
        CancellationToken cancellationToken)
    {
        if (error.Category == ApplicationErrorCategory.Dependency)
        {
            await DeferDedicatedPollAsync(operation, leaseOwner, cancellationToken);
            return;
        }

        await FailDedicatedOnboardingAsync(
            operation,
            order,
            leaseOwner,
            error,
            cancellationToken);
    }

    private async Task AdvanceDedicatedReadStepAsync(
        ProvisioningOperation operation,
        string leaseOwner,
        string completedStep,
        string nextStep,
        string externalReference,
        CancellationToken cancellationToken)
    {
        var completedAt = clock.UtcNow;
        var operationId = operation.Id;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                CompleteDedicatedStep(
                    lockedOperation,
                    leaseOwner,
                    completedStep,
                    nextStep,
                    externalReference,
                    completedAt);
            },
            cancellationToken);
    }

    private void CompleteDedicatedStep(
        ProvisioningOperation operation,
        string leaseOwner,
        string completedStep,
        string nextStep,
        string externalReference,
        DateTimeOffset completedAt)
    {
        var attemptId = uuidGenerator.New();
        operation.StartAttempt(attemptId, completedStep, leaseOwner, completedAt);
        operation.CompleteAttempt(
            attemptId,
            leaseOwner,
            true,
            null,
            null,
            externalReference,
            completedAt);
        operation.AdvanceStep(leaseOwner, completedStep, nextStep, completedAt);
        operation.ReleaseLease(leaseOwner, completedAt);
    }

    private async Task DeferDedicatedPollAsync(
        ProvisioningOperation operation,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var deferredAt = clock.UtcNow;
        var operationId = operation.Id;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                lockedOperation.DeferWithoutAttempt(
                    leaseOwner,
                    deferredAt.Add(DedicatedPollDelay),
                    deferredAt);
            },
            cancellationToken);
    }

    private async Task CompleteDedicatedAttemptFailureAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        Guid attemptId,
        string leaseOwner,
        ApplicationError error,
        CancellationToken cancellationToken)
    {
        var failedAt = clock.UtcNow;
        var operationId = operation.Id;
        var partnerAccountId = order.PartnerAccountId;
        var orderId = order.Id;
        var registrationChallengeId = order.RegistrationChallengeId;
        operation = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                var lockedOrder = await ReloadRequiredOnboardingOrderAsync(
                    partnerAccountId,
                    orderId,
                    transactionCancellationToken);
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    false,
                    error.Code,
                    error.RedactedMessage,
                    null,
                    failedAt);
                if (error.Category == ApplicationErrorCategory.Dependency
                    && lockedOperation.Attempts.Count < ProvisioningOperation.MaximumAttempts)
                {
                    lockedOperation.ScheduleRetry(
                        leaseOwner,
                        failedAt.Add(DedicatedPollDelay),
                        failedAt);
                    return lockedOperation;
                }

                await MarkDedicatedFailedAsync(
                    lockedOperation,
                    lockedOrder,
                    leaseOwner,
                    error,
                    failedAt,
                    transactionCancellationToken,
                    markDrifted: false);
                return lockedOperation;
            },
            cancellationToken);
        if (operation.Status == ProvisioningOperationStatus.Failed)
        {
            await TryCleanupTerminalRegistrationSecretAsync(
                registrationChallengeId,
                cancellationToken);
        }
    }

    private async Task FailDedicatedOnboardingAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder? order,
        string leaseOwner,
        ApplicationError error,
        CancellationToken cancellationToken,
        bool markDrifted = false)
    {
        var failedAt = clock.UtcNow;
        var operationId = operation.Id;
        var partnerAccountId = order?.PartnerAccountId;
        var orderId = order?.Id;
        var registrationChallengeId = order?.RegistrationChallengeId;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                var lockedOrder = partnerAccountId is { } partnerId && orderId is { } id
                    ? await ReloadRequiredOnboardingOrderAsync(
                        partnerId,
                        id,
                        transactionCancellationToken)
                    : null;
                await MarkDedicatedFailedAsync(
                    lockedOperation,
                    lockedOrder,
                    leaseOwner,
                    error,
                    failedAt,
                    transactionCancellationToken,
                    markDrifted);
            },
            cancellationToken);
        await TryCleanupTerminalRegistrationSecretAsync(
            registrationChallengeId,
            cancellationToken);
    }

    private async Task MarkDedicatedFailedAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder? order,
        string leaseOwner,
        ApplicationError error,
        DateTimeOffset failedAt,
        CancellationToken cancellationToken,
        bool markDrifted)
    {
        if (markDrifted)
        {
            operation.MarkDrifted(leaseOwner, error.Code, failedAt);
        }
        else
        {
            operation.MarkFailed(leaseOwner, error.Code, failedAt);
        }

        if (order is not null && order.State is not (
            ClientOnboardingOrderState.Completed
            or ClientOnboardingOrderState.Failed
            or ClientOnboardingOrderState.Cancelled))
        {
            order.Fail(failedAt);
            order.AppendEvent(
                uuidGenerator.New(),
                ClientOnboardingOrderEventKind.Failed,
                "provisioning-operation-runner",
                operation.CorrelationId ?? operation.Id.ToString("N"),
                operation.Id,
                error.Code,
                failedAt);
            if (webhookPublications is not null)
            {
                await webhookPublications.EnqueueAsync(order, order.Events[^1], cancellationToken);
            }
        }

        if (order?.RegistrationChallengeId is { } registrationChallengeId)
        {
            var challenge = await registrationChallenges!.GetByIdAsync(
                registrationChallengeId,
                cancellationToken);
            challenge?.RequestBootstrapSecretCleanup(
                RegistrationChallengeCleanupReason.ParentTerminated,
                failedAt);
        }

        if (order is not null)
        {
            await AppendDedicatedAuditAsync(
                operation,
                order,
                "client-onboarding.dedicated-failed",
                AuditOutcome.Failed,
                error.Code,
                failedAt,
                cancellationToken);
        }
    }

    private async Task CancelDedicatedOnboardingAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var cancelledAt = clock.UtcNow;
        var operationId = operation.Id;
        var partnerAccountId = order.PartnerAccountId;
        var orderId = order.Id;
        var registrationChallengeId = order.RegistrationChallengeId;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                var lockedOrder = await ReloadRequiredOnboardingOrderAsync(
                    partnerAccountId,
                    orderId,
                    transactionCancellationToken);
                if (lockedOrder.EventDeploymentProvisioningOperationId is { } childId)
                {
                    var child = await operationRepository.GetByIdAsync(childId, transactionCancellationToken);
                    if (child is not null && child.Status is ProvisioningOperationStatus.Pending or ProvisioningOperationStatus.Running)
                    {
                        child.RequestCancellation(cancelledAt);
                    }
                }

                if (lockedOrder.RegistrationChallengeId is { } lockedChallengeId)
                {
                    var challenge = await registrationChallenges!.GetByIdAsync(
                        lockedChallengeId,
                        transactionCancellationToken);
                    challenge?.RequestBootstrapSecretCleanup(
                        RegistrationChallengeCleanupReason.ParentTerminated,
                        cancelledAt);
                }

                lockedOperation.AcknowledgeCancellation(leaseOwner, cancelledAt);
                lockedOrder.Cancel(cancelledAt);
                lockedOrder.AppendEvent(
                    uuidGenerator.New(),
                    ClientOnboardingOrderEventKind.Cancelled,
                    "provisioning-operation-runner",
                    lockedOperation.CorrelationId ?? lockedOperation.Id.ToString("N"),
                    lockedOperation.Id,
                    null,
                    cancelledAt);
                await webhookPublications!.EnqueueAsync(
                        lockedOrder,
                        lockedOrder.Events[^1],
                        transactionCancellationToken);
                await AppendDedicatedAuditAsync(
                    lockedOperation,
                    lockedOrder,
                    "client-onboarding.dedicated-cancelled",
                    AuditOutcome.Succeeded,
                    null,
                    cancelledAt,
                    transactionCancellationToken);
            },
            cancellationToken);
        await TryCleanupTerminalRegistrationSecretAsync(
            registrationChallengeId,
            cancellationToken);
    }

    private async Task TryCleanupTerminalRegistrationSecretAsync(
        Guid? challengeId,
        CancellationToken cancellationToken)
    {
        if (challengeId is null || registrationChallengeCleanup is null)
        {
            return;
        }

        await registrationChallengeCleanup.TryCleanupAsync(
            challengeId.Value,
            RegistrationChallengeCleanupReason.ParentTerminated,
            cancellationToken);
    }

    private Task AppendDedicatedAuditAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string action,
        AuditOutcome outcome,
        string? externalReference,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["operationId"] = operation.Id.ToString("D"),
            ["deploymentId"] = order.DedicatedDeploymentId?.ToString("D") ?? "none",
            ["managedInstanceId"] = order.PreparedManagedInstanceId?.ToString("D") ?? "none",
            ["step"] = operation.CurrentStep,
            ["state"] = order.State.ToString()
        };
        if (externalReference is not null)
        {
            metadata["externalReference"] = externalReference;
        }

        return auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Service,
                "provisioning-operation-runner",
                action,
                "client-onboarding-order",
                order.Id.ToString("D"),
                outcome,
                operation.CorrelationId ?? operation.Id.ToString("N"),
                metadata,
                occurredAt),
            cancellationToken);
    }

    private static CommandResult<DedicatedOnboardingContext> DedicatedContextFailed(
        string code,
        string message) =>
        CommandResult<DedicatedOnboardingContext>.Failed(new ApplicationError(
            code,
            ApplicationErrorCategory.Conflict,
            message));

    private sealed record DedicatedOnboardingContext(
        ClientOnboardingDedicatedPreview Preview,
        CustomerProvisioningProfileRevision Profile,
        EventDeployment Deployment,
        EventDeploymentRevision Revision,
        InfrastructureConnection Connection,
        ManagedEventInstance? Instance);
}

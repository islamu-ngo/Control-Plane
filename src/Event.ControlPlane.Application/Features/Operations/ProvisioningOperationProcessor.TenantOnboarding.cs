// ABOUTME: Executes tenant-in-existing onboarding exclusively through the registered Event management API.
// ABOUTME: Revalidates exact preview evidence and commits one reference-only binding after confirmed completion.

using System.Text.Json;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;

namespace Event.ControlPlane.Application.Features.Operations;

public sealed partial class ProvisioningOperationProcessor
{
    private static readonly TimeSpan TenantStatusPollDelay = TimeSpan.FromSeconds(5);

    private async Task ProcessTenantOnboardingAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        if (ClientOnboardingExecutionSafety.HasUnknownTenantScheduleEffect(order, operation))
        {
            await MarkTenantScheduleEffectAmbiguousAsync(
                operation,
                order,
                leaseOwner,
                cancellationToken);
            return;
        }

        var context = await LoadTenantOnboardingContextAsync(operation, order, cancellationToken);
        if (!context.IsSuccess)
        {
            await FailTenantOnboardingAsync(
                operation,
                order,
                leaseOwner,
                context.Error!,
                cancellationToken);
            return;
        }

        if (operation.CancellationRequestedAt is not null)
        {
            await CancelTenantOnboardingAsync(
                operation,
                order,
                context.Value!,
                leaseOwner,
                cancellationToken);
            return;
        }

        switch (operation.CurrentStep)
        {
            case ProvisioningOperationSteps.RevalidateTenantPreflight:
                await RevalidateTenantPreflightAsync(
                    operation,
                    order,
                    context.Value!,
                    leaseOwner,
                    cancellationToken);
                return;
            case ProvisioningOperationSteps.ScheduleTenantProvisioning:
                await ScheduleEventTenantAsync(
                    operation,
                    order,
                    context.Value!,
                    leaseOwner,
                    cancellationToken);
                return;
            case ProvisioningOperationSteps.WaitForTenantProvisioning:
                await ObserveEventTenantAsync(
                    operation,
                    order,
                    context.Value!,
                    leaseOwner,
                    cancellationToken);
                return;
            default:
                await FailTenantOnboardingAsync(
                    operation,
                    order,
                    leaseOwner,
                    new ApplicationError(
                        "tenant_onboarding_step_invalid",
                        ApplicationErrorCategory.Conflict,
                        "The tenant onboarding operation step is invalid."),
                    cancellationToken);
                return;
        }
    }

    private async Task<CommandResult<TenantOnboardingExecutionContext>> LoadTenantOnboardingContextAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        CancellationToken cancellationToken)
    {
        if (tenantPreviews is null
            || customerProfiles is null
            || managedTenantBindings is null
            || machineCredentials is null
            || instanceSnapshots is null
            || eventManagementClient is null
            || tenantProvisioning is null
            || webhookPublications is null
            || order.TargetManagedInstanceId is not { } targetId
            || order.ClientOnboardingPreviewId is not { } previewId
            || operation.ApprovedRevision is null
            || operation.SpecificationHash is null
            || operation.DesiredStateHash is null)
        {
            return TenantContextFailed(
                "tenant_onboarding_contract_invalid",
                "The durable tenant onboarding contract is incomplete.");
        }

        var preview = await tenantPreviews.GetAsync(order.PartnerAccountId, previewId, cancellationToken);
        var profile = await customerProfiles.GetByIdAsync(
            order.PartnerAccountId,
            order.CustomerAccountId,
            order.RequestedProfileRevisionId,
            cancellationToken);
        var instance = await managedInstances.GetByIdAsync(targetId, cancellationToken);
        if (preview is null
            || profile is null
            || instance is null
            || profile.Revision != operation.ApprovedRevision
            || profile.Status != CustomerProvisioningProfileRevisionStatus.Approved
            || profile.Profile.FulfillmentMode != ClientFulfillmentMode.TenantInExistingInstance
            || !string.Equals(profile.ProfileHash, order.ProfileHash, StringComparison.Ordinal)
            || !string.Equals(preview.ProfileHash, order.ProfileHash, StringComparison.Ordinal)
            || !string.Equals(preview.PreflightHash, order.PreflightHash, StringComparison.Ordinal)
            || !string.Equals(preview.PreviewHash, order.PreviewHash, StringComparison.Ordinal)
            || !string.Equals(preview.RequestHash, order.RequestHash, StringComparison.Ordinal)
            || !string.Equals(operation.SpecificationHash, order.RequestHash, StringComparison.Ordinal)
            || !string.Equals(operation.DesiredStateHash, order.PreviewHash, StringComparison.Ordinal)
            || preview.TargetManagedInstanceId != instance.Id
            || preview.EventInstanceId != instance.EventInstanceId
            || instance.EventDeploymentMode != EventDeploymentMode.MultiTenant
            || instance.RegistrationState != InstanceRegistrationState.Registered
            || instance.TrustState != InstanceTrustState.Trusted
            || instance.CompatibilityState != InstanceCompatibilityState.Compatible
            || !string.Equals(instance.ManagementApiVersion, preview.ManagementApiVersion, StringComparison.Ordinal)
            || !string.Equals(instance.EventVersion, preview.EventVersion, StringComparison.Ordinal))
        {
            return TenantContextFailed(
                "tenant_onboarding_execution_binding_stale",
                "The approved profile, request, preview, or Event target no longer matches the operation.");
        }

        var now = clock.UtcNow;
        if (operation.CurrentStep != ProvisioningOperationSteps.WaitForTenantProvisioning)
        {
            var snapshot = await instanceSnapshots.GetLatestAsync(instance.Id, cancellationToken);
            if (snapshot is null
                || snapshot.ObservedAt > now
                || snapshot.HealthState != InstanceHealthState.Healthy
                || snapshot.CompatibilityState != InstanceCompatibilityState.Compatible
                || !snapshot.IsFreshAt(now, ClientOnboardingTenantProvisioning.MaximumSnapshotAge))
            {
                return TenantContextFailed(
                    "managed_event_instance_health_stale",
                    "A fresh healthy compatible Event instance observation is required before scheduling.");
            }
        }

        var credential = await machineCredentials.GetActiveByDirectionAsync(
            instance.Id,
            MachineCredentialDirection.ControlPlaneToEvent,
            now,
            cancellationToken);
        if (credential is null
            || !credential.Scopes.Contains(EventManagementContract.ControlPlaneReadScope, StringComparer.Ordinal)
            || !credential.Scopes.Contains(EventManagementContract.ControlPlaneWriteScope, StringComparer.Ordinal))
        {
            return TenantContextFailed(
                "event_management_credential_unavailable",
                "An active directional Event read/write credential is required.");
        }

        try
        {
            var tenant = tenantProvisioning.ReadTenantIntent(preview.TenantIntentJson);
            var request = tenantProvisioning.BuildRequest(
                order.CustomerAccountId,
                profile,
                tenant,
                order.RequestHash);
            return CommandResult<TenantOnboardingExecutionContext>.Succeeded(new(
                preview,
                profile,
                instance,
                new EventMachineCredential(
                    credential.KeyId,
                    new MachineCredentialReference(credential.CredentialReference)),
                request));
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return TenantContextFailed(
                "tenant_onboarding_intent_invalid",
                "The persisted tenant onboarding intent is invalid.");
        }
    }

    private async Task RevalidateTenantPreflightAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        TenantOnboardingExecutionContext context,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var attemptId = await StartTenantAttemptAsync(operation, leaseOwner, cancellationToken);
        var result = await eventManagementClient!.EvaluateTenantProvisioningPreflightAsync(
            context.Instance,
            context.Credential,
            context.Request,
            cancellationToken);
        if (!result.IsSuccess)
        {
            await CompleteTenantAttemptFailureAsync(
                operation,
                order,
                attemptId,
                leaseOwner,
                result.Error!,
                cancellationToken);
            return;
        }

        var preflight = result.Value!;
        var error = tenantProvisioning!.ValidateReady(
            context.Instance,
            context.Profile,
            context.Request,
            preflight);
        var evidence = error is null
            ? tenantProvisioning.Canonicalize(
                context.Instance.Id,
                order.RequestHash,
                context.Profile.ProfileHash,
                preflight)
            : null;
        if (error is not null
            || evidence is null
            || !string.Equals(
                evidence.PolicyEvidenceHash,
                context.Preview.PolicyEvidenceHash,
                StringComparison.Ordinal)
            || preflight.AssessedAt > clock.UtcNow
            || clock.UtcNow - preflight.AssessedAt > TimeSpan.FromMinutes(1))
        {
            await CompleteTenantAttemptFailureAsync(
                operation,
                order,
                attemptId,
                leaseOwner,
                error ?? new ApplicationError(
                    "tenant_onboarding_preflight_changed",
                    ApplicationErrorCategory.Conflict,
                    "The Event preflight policy changed after preview approval."),
                cancellationToken);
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
                lockedOrder.RecordExecutionPreflight(
                    evidence.PreflightHash,
                    preflight.AssessedAt,
                    completedAt);
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    true,
                    null,
                    null,
                    null,
                    completedAt);
                lockedOperation.AdvanceStep(
                    leaseOwner,
                    ProvisioningOperationSteps.RevalidateTenantPreflight,
                    ProvisioningOperationSteps.ScheduleTenantProvisioning,
                    completedAt);
                lockedOperation.ReleaseLease(leaseOwner, completedAt);
            },
            cancellationToken);
    }

    private async Task ScheduleEventTenantAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        TenantOnboardingExecutionContext context,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var attemptId = await StartTenantAttemptAsync(operation, leaseOwner, cancellationToken);
        var result = await eventManagementClient!.ProvisionTenantAsync(
            context.Instance,
            context.Credential,
            context.Request,
            cancellationToken);
        if (!result.IsSuccess)
        {
            await CompleteTenantAttemptFailureAsync(
                operation,
                order,
                attemptId,
                leaseOwner,
                result.Error!,
                cancellationToken);
            return;
        }

        var observed = result.Value!;
        if (!MatchesEventOperation(context.Request, observed))
        {
            await CompleteTenantAttemptFailureAsync(
                operation,
                order,
                attemptId,
                leaseOwner,
                new ApplicationError(
                    "event_tenant_operation_identity_mismatch",
                    ApplicationErrorCategory.Dependency,
                    "The Event tenant operation does not match the scheduled onboarding request."),
                cancellationToken);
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
                lockedOrder.RecordEventTenantProvisioningOperation(observed.OperationId, completedAt);
                if (lockedOrder.State == ClientOnboardingOrderState.Executing)
                {
                    lockedOrder.WaitForTenantProvisioning(completedAt);
                    lockedOrder.AppendEvent(
                        uuidGenerator.New(),
                        ClientOnboardingOrderEventKind.WaitingForTenantProvisioning,
                        "provisioning-operation-runner",
                        lockedOperation.CorrelationId ?? lockedOperation.Id.ToString("N"),
                        lockedOperation.Id,
                        null,
                        completedAt);
                    await webhookPublications!.EnqueueAsync(
                                lockedOrder,
                                lockedOrder.Events[^1],
                                transactionCancellationToken);
                }

                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    true,
                    null,
                    null,
                    observed.OperationId.ToString("D"),
                    completedAt);
                lockedOperation.AdvanceStep(
                    leaseOwner,
                    ProvisioningOperationSteps.ScheduleTenantProvisioning,
                    ProvisioningOperationSteps.WaitForTenantProvisioning,
                    completedAt);
                lockedOperation.ReleaseLease(leaseOwner, completedAt);
                await AppendTenantAuditAsync(
                    lockedOperation,
                    lockedOrder,
                    "client-onboarding.tenant-scheduled",
                    AuditOutcome.Succeeded,
                    observed.OperationId.ToString("D"),
                    completedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task ObserveEventTenantAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        TenantOnboardingExecutionContext context,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        if (order.EventTenantProvisioningOperationId is not { } eventOperationId)
        {
            await FailTenantOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "event_tenant_operation_missing",
                    ApplicationErrorCategory.Conflict,
                    "The Event tenant operation reference is missing."),
                cancellationToken);
            return;
        }

        var result = await eventManagementClient!.GetTenantProvisioningOperationAsync(
            context.Instance,
            context.Credential,
            eventOperationId,
            cancellationToken);
        if (!result.IsSuccess)
        {
            if (result.Error!.Category == ApplicationErrorCategory.Dependency)
            {
                await RetryTenantStatusReadAsync(
                    operation,
                    order,
                    result.Error,
                    leaseOwner,
                    cancellationToken);
                return;
            }

            await FailTenantOnboardingAsync(
                operation,
                order,
                leaseOwner,
                result.Error,
                cancellationToken);
            return;
        }

        if (!MatchesEventOperation(context.Request, result.Value))
        {
            await FailTenantOnboardingAsync(
                operation,
                order,
                leaseOwner,
                new ApplicationError(
                    "event_tenant_operation_identity_mismatch",
                    ApplicationErrorCategory.Dependency,
                    "The Event tenant operation status does not match the onboarding request."),
                cancellationToken);
            return;
        }

        var observed = result.Value!;
        if (observed.Status is EventTenantProvisioningStatus.Pending
            or EventTenantProvisioningStatus.Processing)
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
                        deferredAt.Add(TenantStatusPollDelay),
                        deferredAt);
                },
                cancellationToken);
            return;
        }

        switch (observed.Status)
        {
            case EventTenantProvisioningStatus.Succeeded:
                await CompleteTenantBindingAsync(
                    operation,
                    order,
                    context,
                    observed,
                    leaseOwner,
                    cancellationToken);
                return;
            case EventTenantProvisioningStatus.Cancelled:
                await CompleteTenantCancellationAsync(
                    operation,
                    order,
                    leaseOwner,
                    cancellationToken);
                return;
            default:
                await FailTenantOnboardingAsync(
                    operation,
                    order,
                    leaseOwner,
                    new ApplicationError(
                        observed.FailureCode ?? "event_tenant_provisioning_failed",
                        ApplicationErrorCategory.Dependency,
                        "Event reported that tenant provisioning failed."),
                    cancellationToken);
                return;
        }
    }

    private async Task CompleteTenantBindingAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        TenantOnboardingExecutionContext context,
        EventTenantProvisioningOperation observed,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var completedAt = clock.UtcNow;
        var operationId = operation.Id;
        var partnerAccountId = order.PartnerAccountId;
        var orderId = order.Id;
        var managedInstanceId = context.Instance.Id;
        var deploymentId = context.Instance.DeploymentId;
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
                var attemptId = uuidGenerator.New();
                lockedOperation.StartAttempt(
                    attemptId,
                    ProvisioningOperationSteps.WaitForTenantProvisioning,
                    leaseOwner,
                    completedAt);
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    true,
                    null,
                    null,
                    observed.OperationId.ToString("D"),
                    completedAt);
                var binding = await managedTenantBindings!.GetByProvisioningOperationAsync(
                    lockedOperation.Id,
                    transactionCancellationToken);
                if (binding is null)
                {
                    binding = ManagedTenantBinding.Create(
                        uuidGenerator.New(),
                        lockedOrder.PartnerAccountId,
                        lockedOrder.CustomerAccountId,
                        managedInstanceId,
                        observed.TenantId!.Value,
                        observed.TenantSlug,
                        lockedOperation.Id,
                        completedAt);
                    await managedTenantBindings.AddAsync(binding, transactionCancellationToken);
                }
                else if (binding.ManagedEventInstanceId != managedInstanceId
                    || binding.EventTenantId != observed.TenantId
                    || !string.Equals(binding.TenantSlug, observed.TenantSlug, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The persisted tenant binding conflicts with Event completion.");
                }

                if (lockedOrder.State != ClientOnboardingOrderState.Completed)
                {
                    lockedOrder.CompleteWithTenantBinding(binding.Id, completedAt);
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
                }

                lockedOperation.MarkSucceeded(
                    leaseOwner,
                    lockedOperation.DesiredStateVersion,
                    lockedOperation.DesiredStateHash!,
                    completedAt);
                await AppendCommercialFactAsync(
                    $"managed-tenant-binding:{binding.Id:D}:completed",
                    "managed-tenant-binding.completed",
                    lockedOrder.PartnerAccountId,
                    lockedOrder.CustomerAccountId,
                    managedInstanceId,
                    deploymentId,
                    lockedOperation.CorrelationId ?? lockedOperation.Id.ToString("N"),
                    completedAt,
                    transactionCancellationToken);
                await AppendTenantAuditAsync(
                    lockedOperation,
                    lockedOrder,
                    "client-onboarding.tenant-completed",
                    AuditOutcome.Succeeded,
                    observed.TenantId.Value.ToString("D"),
                    completedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task RetryTenantStatusReadAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        ApplicationError error,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var attemptId = await StartTenantAttemptAsync(operation, leaseOwner, cancellationToken);
        var failedAt = clock.UtcNow;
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
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    false,
                    error.Code,
                    error.RedactedMessage,
                    null,
                    failedAt);
                if (lockedOperation.Attempts.Count >= ProvisioningOperation.MaximumAttempts)
                {
                    await MarkTenantFailedAsync(
                        lockedOperation,
                        lockedOrder,
                        leaseOwner,
                        new ApplicationError(
                            "event_tenant_status_exhausted",
                            ApplicationErrorCategory.Dependency,
                            "Event tenant operation status remained unavailable."),
                        failedAt,
                        transactionCancellationToken);
                    return;
                }

                lockedOperation.ScheduleRetry(
                    leaseOwner,
                    failedAt.Add(TenantStatusPollDelay),
                    failedAt);
            },
            cancellationToken);
    }

    private async Task CancelTenantOnboardingAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        TenantOnboardingExecutionContext context,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        if (order.EventTenantProvisioningOperationId is null)
        {
            await CompleteTenantCancellationAsync(operation, order, leaseOwner, cancellationToken);
            return;
        }

        var attemptId = await StartTenantAttemptAsync(operation, leaseOwner, cancellationToken);
        var result = await eventManagementClient!.CancelTenantProvisioningOperationAsync(
            context.Instance,
            context.Credential,
            order.EventTenantProvisioningOperationId.Value,
            cancellationToken);
        if (!result.IsSuccess || !MatchesEventOperation(context.Request, result.Value))
        {
            await CompleteTenantAttemptFailureAsync(
                operation,
                order,
                attemptId,
                leaseOwner,
                result.Error ?? new ApplicationError(
                    "event_tenant_cancellation_rejected",
                    ApplicationErrorCategory.Dependency,
                    "Event rejected tenant provisioning cancellation."),
                cancellationToken);
            return;
        }

        var cancelledAt = clock.UtcNow;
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
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    false,
                    "cancelled_by_request",
                    null,
                    result.Value!.OperationId.ToString("D"),
                    cancelledAt);
                lockedOperation.AcknowledgeCancellation(leaseOwner, cancelledAt);
                await CompleteOrderCancellationAsync(
                    lockedOperation,
                    lockedOrder,
                    cancelledAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task CompleteTenantCancellationAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var cancelledAt = clock.UtcNow;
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
                if (lockedOperation.CancellationRequestedAt is not null)
                {
                    lockedOperation.AcknowledgeCancellation(leaseOwner, cancelledAt);
                }
                else
                {
                    lockedOperation.Cancel(cancelledAt);
                }

                await CompleteOrderCancellationAsync(
                    lockedOperation,
                    lockedOrder,
                    cancelledAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task CompleteOrderCancellationAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        DateTimeOffset cancelledAt,
        CancellationToken cancellationToken)
    {
        if (order.State != ClientOnboardingOrderState.Cancelled)
        {
            order.Cancel(cancelledAt);
            order.AppendEvent(
                uuidGenerator.New(),
                ClientOnboardingOrderEventKind.Cancelled,
                "provisioning-operation-runner",
                operation.CorrelationId ?? operation.Id.ToString("N"),
                operation.Id,
                null,
                cancelledAt);
            await webhookPublications!.EnqueueAsync(order, order.Events[^1], cancellationToken);
        }

        await AppendTenantAuditAsync(
            operation,
            order,
            "client-onboarding.tenant-cancelled",
            AuditOutcome.Succeeded,
            null,
            cancelledAt,
            cancellationToken);
    }

    private async Task<Guid> StartTenantAttemptAsync(
        ProvisioningOperation operation,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var attemptId = uuidGenerator.New();
        var startedAt = clock.UtcNow;
        var operationId = operation.Id;
        await unitOfWork.ExecuteInTransactionAsync(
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
            },
            cancellationToken);
        return attemptId;
    }

    private async Task CompleteTenantAttemptFailureAsync(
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
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    false,
                    error.Code,
                    error.RedactedMessage,
                    null,
                    failedAt);
                await MarkTenantFailedAsync(
                    lockedOperation,
                    lockedOrder,
                    leaseOwner,
                    error,
                    failedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task FailTenantOnboardingAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string leaseOwner,
        ApplicationError error,
        CancellationToken cancellationToken)
    {
        var attemptId = await StartTenantAttemptAsync(operation, leaseOwner, cancellationToken);
        await CompleteTenantAttemptFailureAsync(
            operation,
            order,
            attemptId,
            leaseOwner,
            error,
            cancellationToken);
    }

    private async Task MarkTenantFailedAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string leaseOwner,
        ApplicationError error,
        DateTimeOffset failedAt,
        CancellationToken cancellationToken)
    {
        operation.MarkFailed(leaseOwner, error.Code, failedAt);
        if (order.State is not (ClientOnboardingOrderState.Completed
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
            await webhookPublications!.EnqueueAsync(order, order.Events[^1], cancellationToken);
        }

        await AppendTenantAuditAsync(
            operation,
            order,
            "client-onboarding.tenant-failed",
            AuditOutcome.Failed,
            error.Code,
            failedAt,
            cancellationToken);
    }

    private async Task MarkTenantScheduleEffectAmbiguousAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        var failedAt = clock.UtcNow;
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
                lockedOperation.MarkDrifted(
                    leaseOwner,
                    ClientOnboardingExecutionSafety.TenantScheduleEffectAmbiguousCode,
                    failedAt);
                if (lockedOrder.State is not (ClientOnboardingOrderState.Completed
                    or ClientOnboardingOrderState.Failed
                    or ClientOnboardingOrderState.Cancelled))
                {
                    lockedOrder.Fail(failedAt);
                    lockedOrder.AppendEvent(
                        uuidGenerator.New(),
                        ClientOnboardingOrderEventKind.Failed,
                        "provisioning-operation-runner",
                        lockedOperation.CorrelationId ?? lockedOperation.Id.ToString("N"),
                        lockedOperation.Id,
                        ClientOnboardingExecutionSafety.TenantScheduleEffectAmbiguousCode,
                        failedAt);
                    await webhookPublications!.EnqueueAsync(
                                lockedOrder,
                                lockedOrder.Events[^1],
                                transactionCancellationToken);
                }

                await AppendTenantAuditAsync(
                    lockedOperation,
                    lockedOrder,
                    "client-onboarding.tenant-schedule-manual-reconciliation-required",
                    AuditOutcome.Failed,
                    ClientOnboardingExecutionSafety.TenantScheduleEffectAmbiguousCode,
                    failedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private Task AppendTenantAuditAsync(
        ProvisioningOperation operation,
        ClientOnboardingOrder order,
        string action,
        AuditOutcome outcome,
        string? externalReference,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Service,
                "provisioning-operation-runner",
                action,
                "client-onboarding-order",
                order.Id.ToString("D"),
                outcome,
                operation.CorrelationId ?? operation.Id.ToString("N"),
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["operationId"] = operation.Id.ToString("D"),
                    ["targetManagedInstanceId"] = order.TargetManagedInstanceId!.Value.ToString("D"),
                    ["externalReference"] = externalReference ?? "none"
                },
                occurredAt),
            cancellationToken);

    private static bool MatchesEventOperation(
        EventTenantProvisioningRequest request,
        EventTenantProvisioningOperation? observed) =>
        observed is not null
        && string.Equals(observed.ExternalRequestId, request.ExternalRequestId, StringComparison.Ordinal)
        && string.Equals(
            observed.ExternalCustomerReference,
            request.ExternalCustomerReference,
            StringComparison.Ordinal)
        && string.Equals(observed.TenantSlug, request.TenantSlug, StringComparison.Ordinal)
        && string.Equals(observed.CorrelationId, request.Callback?.CorrelationId, StringComparison.Ordinal);

    private static CommandResult<TenantOnboardingExecutionContext> TenantContextFailed(
        string code,
        string message) =>
        CommandResult<TenantOnboardingExecutionContext>.Failed(new ApplicationError(
            code,
            ApplicationErrorCategory.Conflict,
            message));

    private sealed record TenantOnboardingExecutionContext(
        ClientOnboardingTenantPreview Preview,
        CustomerProvisioningProfileRevision Profile,
        ManagedEventInstance Instance,
        EventMachineCredential Credential,
        EventTenantProvisioningRequest Request);
}

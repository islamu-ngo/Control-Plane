// ABOUTME: Implements partner-scoped onboarding preview, durable order lifecycle, and async scheduling.
// ABOUTME: Persists order state, timeline, audit, and idempotency together without calling Event or Coolify.

using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Registration;
using FluentValidation;
using FluentValidation.Results;
using MediatR;

namespace Event.ControlPlane.Application.Features.Onboarding;

internal sealed record ClientOnboardingCreateContext(
    PartnerAccount Partner,
    CustomerAccount Customer,
    CustomerProvisioningProfileRevision ProfileRevision,
    ClientFulfillmentSelection Fulfillment,
    ManagedEventInstance? TargetInstance);

internal sealed record ClientOnboardingOrderContext(
    PartnerAccount Partner,
    CustomerAccount Customer,
    CustomerProvisioningProfileRevision ProfileRevision,
    ClientOnboardingOrder Order);

internal sealed record ClientOnboardingEvaluatedTenantPreview(
    ClientOnboardingTenantPreview Preview,
    ClientOnboardingPreviewView View);

internal sealed record ClientOnboardingEvaluatedDedicatedPreview(
    ClientOnboardingDedicatedPreview Preview,
    ClientOnboardingPreviewView View);

public sealed class ClientOnboardingHandler(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    ICustomerProvisioningProfileRevisionRepository profileRevisions,
    IManagedEventInstanceRepository managedInstances,
    IClientOnboardingOrderRepository onboardingOrders,
    ICallbackSubscriptionRepository callbackSubscriptions,
    IClientOnboardingCallbackDeliveryRepository callbackDeliveries,
    IProvisioningOperationRepository operations,
    ControlPlaneCapacityPolicyService capacity,
    IdempotencyService idempotency,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ClientOnboardingRequestCanonicalizer canonicalizer,
    ClientOnboardingCallbackEnqueuer callbackEnqueuer,
    IClientOnboardingTenantPreviewRepository? tenantPreviews = null,
    IMachineCredentialMetadataRepository? machineCredentials = null,
    IInstanceSnapshotRepository? instanceSnapshots = null,
    IEventManagementClient? eventManagementClient = null,
    ClientOnboardingTenantProvisioning? tenantProvisioning = null,
    IClientOnboardingDedicatedPreviewRepository? dedicatedPreviews = null,
    IEventDeploymentRepository? eventDeployments = null,
    IEventDeploymentRevisionRepository? deploymentRevisions = null,
    IInfrastructureConnectionRepository? infrastructureConnections = null,
    DeploymentSpecificationCanonicalizer? deploymentCanonicalizer = null)
    : IRequestHandler<PreviewClientOnboardingCommand, CommandResult<ClientOnboardingPreviewView>>,
      IRequestHandler<CreateClientOnboardingCommand, CommandResult<ClientOnboardingOrderView>>,
      IRequestHandler<GetClientOnboardingOrderQuery, CommandResult<ClientOnboardingOrderView>>,
      IRequestHandler<GetClientOnboardingEventsQuery, CommandResult<ClientOnboardingEventCollectionView>>,
      IRequestHandler<GetClientOnboardingOperationQuery, CommandResult<ClientOnboardingOperationView>>,
      IRequestHandler<ApproveClientOnboardingCommand, CommandResult<ClientOnboardingOrderView>>,
      IRequestHandler<ExecuteClientOnboardingCommand, CommandResult<ClientOnboardingOrderView>>,
      IRequestHandler<CancelClientOnboardingCommand, CommandResult<ClientOnboardingOrderView>>,
      IRequestHandler<RetryClientOnboardingCommand, CommandResult<ClientOnboardingOrderView>>
{
    private static readonly TimeSpan IdempotencyRetention = TimeSpan.FromHours(24);

    public async Task<CommandResult<ClientOnboardingPreviewView>> Handle(
        PreviewClientOnboardingCommand request,
        CancellationToken cancellationToken)
    {
        await ValidateRequestAsync(request.Request, request.IdempotencyKey, isPreview: true, cancellationToken);
        var canonical = canonicalizer.Canonicalize(request.Request!);
        var context = await ResolveCreateContextAsync(canonical.Request, cancellationToken);
        if (!context.IsSuccess)
        {
            return CommandResult<ClientOnboardingPreviewView>.Failed(context.Error!);
        }

        ClientOnboardingTenantPreview? tenantPreview = null;
        ClientOnboardingDedicatedPreview? dedicatedPreview = null;
        ClientOnboardingPreviewView preview;
        if (canonical.Request.FulfillmentMode == ClientFulfillmentMode.TenantInExistingInstance)
        {
            var evaluated = await EvaluateTenantPreviewAsync(
                context.Value!,
                canonical,
                cancellationToken);
            if (!evaluated.IsSuccess)
            {
                return CommandResult<ClientOnboardingPreviewView>.Failed(evaluated.Error!);
            }

            tenantPreview = evaluated.Value!.Preview;
            preview = evaluated.Value.View;
        }
        else
        {
            var evaluated = await EvaluateDedicatedPreviewAsync(
                context.Value!,
                canonical,
                cancellationToken);
            if (!evaluated.IsSuccess)
            {
                return CommandResult<ClientOnboardingPreviewView>.Failed(evaluated.Error!);
            }

            dedicatedPreview = evaluated.Value!.Preview;
            preview = evaluated.Value.View;
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var decision = await BeginAsync(
                    "client-onboarding.preview",
                    context.Value!.Partner.Id,
                    request.IdempotencyKey,
                    canonical.HashBytes,
                    transactionCancellationToken);
                var replay = ResolvePreview(decision);
                if (replay is not null)
                {
                    return replay;
                }

                if (tenantPreview is not null)
                {
                    await tenantPreviews!.AddAsync(tenantPreview, transactionCancellationToken);
                }

                if (dedicatedPreview is not null)
                {
                    await dedicatedPreviews!.AddAsync(dedicatedPreview, transactionCancellationToken);
                }

                var now = clock.UtcNow;
                await auditWriter.AppendAsync(
                    AuditEntry.Create(
                        uuidGenerator.New(),
                        AuditActorKind.Machine,
                        currentActor.Subject!,
                        "client-onboarding.previewed",
                        "client-onboarding-preview",
                        canonical.Hash,
                        AuditOutcome.Succeeded,
                        requestContext.CorrelationId,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["customerAccountId"] = context.Value.Customer.Id.ToString("D"),
                            ["profileRevisionId"] = context.Value.ProfileRevision.Id.ToString("D"),
                            ["fulfillmentMode"] = context.Value.Fulfillment.FulfillmentMode.ToString(),
                            ["previewId"] = (tenantPreview?.Id ?? dedicatedPreview?.Id)?.ToString("D") ?? "none",
                            ["previewHash"] = tenantPreview?.PreviewHash ?? dedicatedPreview?.PreviewHash ?? "none"
                        },
                        now),
                    transactionCancellationToken);
                if (!await idempotency.CompleteAsync(
                        decision.RecordId,
                        200,
                        JsonSerializer.Serialize(preview),
                        transactionCancellationToken))
                {
                    throw new InvalidOperationException(
                        "The onboarding preview idempotency result could not be recorded.");
                }

                return CommandResult<ClientOnboardingPreviewView>.Succeeded(preview);
            },
            cancellationToken);
    }

    public async Task<CommandResult<ClientOnboardingOrderView>> Handle(
        CreateClientOnboardingCommand request,
        CancellationToken cancellationToken)
    {
        await ValidateRequestAsync(request.Request, request.IdempotencyKey, isPreview: false, cancellationToken);
        var canonical = canonicalizer.Canonicalize(request.Request!);
        var context = await ResolveCreateContextAsync(canonical.Request, cancellationToken);
        if (!context.IsSuccess)
        {
            return Failed(context.Error!);
        }

        ClientOnboardingExecutionBinding? executionBinding = null;
        if (canonical.Request.FulfillmentMode == ClientFulfillmentMode.TenantInExistingInstance)
        {
            var binding = await ResolveExecutionBindingAsync(
                context.Value!,
                canonical.Request,
                canonical.Hash,
                cancellationToken);
            if (!binding.IsSuccess)
            {
                return Failed(binding.Error!);
            }

            executionBinding = binding.Value;
        }
        else
        {
            var binding = await ResolveDedicatedExecutionBindingAsync(
                context.Value!,
                canonical.Request,
                canonical.Hash,
                cancellationToken);
            if (!binding.IsSuccess)
            {
                return Failed(binding.Error!);
            }

            executionBinding = binding.Value;
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var decision = await BeginAsync(
                    "client-onboarding.create",
                    context.Value!.Partner.Id,
                    request.IdempotencyKey,
                    canonical.HashBytes,
                    transactionCancellationToken);
                var replay = await ResolveWriteAsync(
                    decision,
                    context.Value.Partner.Id,
                    transactionCancellationToken);
                if (replay is not null)
                {
                    return replay;
                }

                await capacity.AcquireLockAsync(
                    context.Value.Partner,
                    transactionCancellationToken);

                var lockedContext = await ReloadCreateContextAsync(
                    context.Value,
                    canonical.Request,
                    transactionCancellationToken);
                if (!lockedContext.IsSuccess)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        Guid.Empty,
                        lockedContext.Error!.Code,
                        lockedContext.Error.RedactedMessage,
                        transactionCancellationToken);
                }

                var lockedBinding = canonical.Request.FulfillmentMode
                    == ClientFulfillmentMode.TenantInExistingInstance
                    ? await ResolveExecutionBindingAsync(
                        lockedContext.Value!,
                        canonical.Request,
                        canonical.Hash,
                        transactionCancellationToken)
                    : await ResolveDedicatedExecutionBindingAsync(
                        lockedContext.Value!,
                        canonical.Request,
                        canonical.Hash,
                        transactionCancellationToken);
                if (!lockedBinding.IsSuccess)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        Guid.Empty,
                        lockedBinding.Error!.Code,
                        lockedBinding.Error.RedactedMessage,
                        transactionCancellationToken);
                }

                var existing = await onboardingOrders.GetByExternalReferenceAsync(
                    lockedContext.Value!.Partner.Id,
                    canonical.Request.ExternalSource,
                    canonical.Request.ExternalReference,
                    transactionCancellationToken);
                if (existing is not null)
                {
                    return await ResolveExternalReferenceAsync(
                        decision.RecordId,
                        existing,
                        lockedContext.Value.ProfileRevision,
                        canonical.Hash,
                        transactionCancellationToken);
                }

                var capacityError = await capacity.CheckOnboardingCapacityAsync(
                    lockedContext.Value.Partner,
                    lockedContext.Value.Customer.Id,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        Guid.Empty,
                        capacityError.Code,
                        capacityError.RedactedMessage,
                        transactionCancellationToken);
                }

                var now = clock.UtcNow;
                var order = ClientOnboardingOrder.Create(
                    uuidGenerator.New(),
                    lockedContext.Value.Partner.Id,
                    lockedContext.Value.Customer.Id,
                    canonical.Request.ExternalSource,
                    canonical.Request.ExternalReference,
                    lockedContext.Value.Fulfillment,
                    lockedContext.Value.ProfileRevision.Id,
                    lockedBinding.Value,
                    canonical.Request.CallbackSubscriptionId,
                    canonical.Hash,
                    currentActor.Subject!,
                    now);
                order.AppendEvent(
                    uuidGenerator.New(),
                    ClientOnboardingOrderEventKind.Created,
                    currentActor.Subject!,
                    requestContext.CorrelationId,
                    null,
                    null,
                    now);
                order.MarkPreviewed(now);
                order.AwaitApproval(now);
                order.AppendEvent(
                    uuidGenerator.New(),
                    ClientOnboardingOrderEventKind.AwaitingApproval,
                    currentActor.Subject!,
                    requestContext.CorrelationId,
                    null,
                    null,
                    now);
                await callbackEnqueuer.EnqueueAsync(
                    order,
                    order.Events[^1],
                    transactionCancellationToken);

                if (!await onboardingOrders.TryAddAsync(order, transactionCancellationToken))
                {
                    existing = await onboardingOrders.GetByExternalReferenceAsync(
                        lockedContext.Value.Partner.Id,
                        canonical.Request.ExternalSource,
                        canonical.Request.ExternalReference,
                        transactionCancellationToken);
                    if (existing is null)
                    {
                        throw new InvalidOperationException(
                            "The competing onboarding order could not be loaded.");
                    }

                    return await ResolveExternalReferenceAsync(
                        decision.RecordId,
                        existing,
                        lockedContext.Value.ProfileRevision,
                        canonical.Hash,
                        transactionCancellationToken);
                }

                await AppendAuditAsync(
                    order,
                    "client-onboarding.created",
                    AuditOutcome.Succeeded,
                    null,
                    now,
                    transactionCancellationToken);
                await CompleteWriteAsync(decision.RecordId, order.Id, transactionCancellationToken);
                return await SucceededAsync(
                    order,
                    context.Value.ProfileRevision,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    public async Task<CommandResult<ClientOnboardingOrderView>> Handle(
        GetClientOnboardingOrderQuery request,
        CancellationToken cancellationToken)
    {
        ValidateOrderId(request.OnboardingOrderId);
        var context = await LoadOwnedAsync(request.OnboardingOrderId, cancellationToken);
        return context.IsSuccess
            ? await SucceededAsync(
                context.Value!.Order,
                context.Value.ProfileRevision,
                cancellationToken)
            : Failed(context.Error!);
    }

    public async Task<CommandResult<ClientOnboardingEventCollectionView>> Handle(
        GetClientOnboardingEventsQuery request,
        CancellationToken cancellationToken)
    {
        ValidateOrderId(request.OnboardingOrderId);
        var context = await LoadOwnedAsync(request.OnboardingOrderId, cancellationToken);
        return context.IsSuccess
            ? CommandResult<ClientOnboardingEventCollectionView>.Succeeded(new(
                context.Value!.Order.Id,
                context.Value.Order.Events
                    .OrderBy(orderEvent => orderEvent.OccurredAt)
                    .ThenBy(orderEvent => orderEvent.Id)
                    .Take(ClientOnboardingOrder.MaximumEvents)
                    .Select(ClientOnboardingOrderEventView.From)
                    .ToArray(),
                requestContext.CorrelationId))
            : CommandResult<ClientOnboardingEventCollectionView>.Failed(context.Error!);
    }

    public async Task<CommandResult<ClientOnboardingOperationView>> Handle(
        GetClientOnboardingOperationQuery request,
        CancellationToken cancellationToken)
    {
        ValidateOrderId(request.OnboardingOrderId);
        var context = await LoadOwnedAsync(request.OnboardingOrderId, cancellationToken);
        if (!context.IsSuccess)
        {
            return CommandResult<ClientOnboardingOperationView>.Failed(context.Error!);
        }

        var operation = context.Value!.Order.CurrentOperationId is { } operationId
            ? await operations.GetByIdAsync(operationId, cancellationToken)
            : null;
        return operation is null
            || operation.ClientOnboardingOrderId != context.Value.Order.Id
            ? CommandResult<ClientOnboardingOperationView>.Failed(new ApplicationError(
                "client_onboarding_operation_not_found",
                ApplicationErrorCategory.NotFound,
                "The client onboarding operation was not found."))
            : CommandResult<ClientOnboardingOperationView>.Succeeded(
                ClientOnboardingOperationView.From(operation, requestContext.CorrelationId));
    }

    public async Task<CommandResult<ClientOnboardingOrderView>> Handle(
        ApproveClientOnboardingCommand request,
        CancellationToken cancellationToken)
    {
        ValidateOrderWrite(request.OnboardingOrderId, request.IdempotencyKey);
        return await MutateAsync(
            request.OnboardingOrderId,
            request.IdempotencyKey,
            "client-onboarding.approve",
            async (context, decision, transactionCancellationToken) =>
            {
                if (context.Order.State != ClientOnboardingOrderState.AwaitingApproval)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        context.Order.Id,
                        "onboarding_order_not_awaiting_approval",
                        "The onboarding order is not awaiting approval.",
                        transactionCancellationToken);
                }

                var evidenceError = await EnsureExecutionEvidenceCurrentAsync(
                    context,
                    requireFreshPreview: true,
                    transactionCancellationToken);
                if (evidenceError is not null)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        context.Order.Id,
                        evidenceError.Code,
                        evidenceError.RedactedMessage,
                        transactionCancellationToken);
                }

                var now = clock.UtcNow;
                context.Order.Approve(now);
                context.Order.AppendEvent(
                    uuidGenerator.New(),
                    ClientOnboardingOrderEventKind.Approved,
                    currentActor.Subject!,
                    requestContext.CorrelationId,
                    null,
                    null,
                    now);
                await callbackEnqueuer.EnqueueAsync(
                    context.Order,
                    context.Order.Events[^1],
                    transactionCancellationToken);
                await AppendAuditAsync(
                    context.Order,
                    "client-onboarding.approved",
                    AuditOutcome.Succeeded,
                    null,
                    now,
                    transactionCancellationToken);
                await CompleteWriteAsync(decision.RecordId, context.Order.Id, transactionCancellationToken);
                return await SucceededAsync(
                    context.Order,
                    context.ProfileRevision,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    public Task<CommandResult<ClientOnboardingOrderView>> Handle(
        ExecuteClientOnboardingCommand request,
        CancellationToken cancellationToken) =>
        ScheduleExecutionAsync(
            request.OnboardingOrderId,
            request.IdempotencyKey,
            "client-onboarding.execute",
            retry: false,
            cancellationToken);

    public async Task<CommandResult<ClientOnboardingOrderView>> Handle(
        CancelClientOnboardingCommand request,
        CancellationToken cancellationToken)
    {
        ValidateOrderWrite(request.OnboardingOrderId, request.IdempotencyKey);
        return await MutateAsync(
            request.OnboardingOrderId,
            request.IdempotencyKey,
            "client-onboarding.cancel",
            async (context, decision, transactionCancellationToken) =>
            {
                if (!CanCancel(context.Order.State))
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        context.Order.Id,
                        "onboarding_order_not_cancellable",
                        "The onboarding order cannot be cancelled in its current state.",
                        transactionCancellationToken);
                }

                var now = clock.UtcNow;
                if (context.Order.State is ClientOnboardingOrderState.Executing
                    or ClientOnboardingOrderState.WaitingForProvider
                    or ClientOnboardingOrderState.WaitingForEventRegistration
                    or ClientOnboardingOrderState.WaitingForTenantProvisioning)
                {
                    var operation = context.Order.CurrentOperationId is { } operationId
                        ? await operations.GetByIdAsync(operationId, transactionCancellationToken)
                        : null;
                    if (operation is null
                        || operation.ClientOnboardingOrderId != context.Order.Id
                        || operation.Status is ProvisioningOperationStatus.Succeeded
                            or ProvisioningOperationStatus.Failed
                            or ProvisioningOperationStatus.Cancelled)
                    {
                        return await FailWriteAsync(
                            decision.RecordId,
                            context.Order.Id,
                            "onboarding_operation_not_cancellable",
                            "The onboarding operation cannot be cancelled in its current state.",
                            transactionCancellationToken);
                    }

                    if (ClientOnboardingExecutionSafety.HasUnknownTenantScheduleEffect(
                            context.Order,
                            operation))
                    {
                        return await FailWriteAsync(
                            decision.RecordId,
                            context.Order.Id,
                            "onboarding_manual_reconciliation_required",
                            "The tenant schedule effect is unknown and requires manual reconciliation.",
                            transactionCancellationToken);
                    }

                    operation.RequestCancellation(now);
                    await AppendAuditAsync(
                        context.Order,
                        "client-onboarding.cancellation-requested",
                        AuditOutcome.Succeeded,
                        operation.Id,
                        now,
                        transactionCancellationToken);
                    await CompleteWriteAsync(
                        decision.RecordId,
                        context.Order.Id,
                        transactionCancellationToken);
                    return await SucceededAsync(
                        context.Order,
                        context.ProfileRevision,
                        transactionCancellationToken);
                }

                context.Order.Cancel(now);
                context.Order.AppendEvent(
                    uuidGenerator.New(),
                    ClientOnboardingOrderEventKind.Cancelled,
                    currentActor.Subject!,
                    requestContext.CorrelationId,
                    context.Order.CurrentOperationId,
                    null,
                    now);
                await callbackEnqueuer.EnqueueAsync(
                    context.Order,
                    context.Order.Events[^1],
                    transactionCancellationToken);
                await AppendAuditAsync(
                    context.Order,
                    "client-onboarding.cancelled",
                    AuditOutcome.Succeeded,
                    context.Order.CurrentOperationId,
                    now,
                    transactionCancellationToken);
                await CompleteWriteAsync(decision.RecordId, context.Order.Id, transactionCancellationToken);
                return await SucceededAsync(
                    context.Order,
                    context.ProfileRevision,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    public Task<CommandResult<ClientOnboardingOrderView>> Handle(
        RetryClientOnboardingCommand request,
        CancellationToken cancellationToken) =>
        ScheduleExecutionAsync(
            request.OnboardingOrderId,
            request.IdempotencyKey,
            "client-onboarding.retry",
            retry: true,
            cancellationToken);

    private async Task<CommandResult<ClientOnboardingOrderView>> ScheduleExecutionAsync(
        Guid orderId,
        string idempotencyKey,
        string route,
        bool retry,
        CancellationToken cancellationToken)
    {
        ValidateOrderWrite(orderId, idempotencyKey);
        return await MutateAsync(
            orderId,
            idempotencyKey,
            route,
            async (context, decision, transactionCancellationToken) =>
            {
                if (context.Customer.Status != AccountStatus.Active)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        context.Order.Id,
                        "customer_archived",
                        "An archived customer cannot schedule onboarding operations.",
                        transactionCancellationToken);
                }

                var targetInstance = context.Order.TargetManagedInstanceId is { } targetInstanceId
                    ? await managedInstances.ReloadAsync(targetInstanceId, transactionCancellationToken)
                    : null;
                var capacityDeploymentId = context.Order.DedicatedDeploymentId
                    ?? targetInstance?.DeploymentId;
                var operationCapacityError = await capacity.CheckOperationCapacityAsync(
                    context.Partner,
                    capacityDeploymentId,
                    transactionCancellationToken);
                if (operationCapacityError is null
                    && context.Order.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance)
                {
                    operationCapacityError = await capacity.CheckManagedInstanceCapacityAsync(
                        context.Partner,
                        context.Customer.Id,
                        transactionCancellationToken);
                }
                if (operationCapacityError is not null)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        context.Order.Id,
                        operationCapacityError.Code,
                        operationCapacityError.RedactedMessage,
                        transactionCancellationToken);
                }

                var requiredState = retry
                    ? ClientOnboardingOrderState.Failed
                    : ClientOnboardingOrderState.Approved;
                if (context.Order.State != requiredState)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        context.Order.Id,
                        retry
                            ? "onboarding_order_not_retryable"
                            : "onboarding_order_not_approved",
                        retry
                            ? "The onboarding order is not retryable."
                            : "The onboarding order must be approved before execution.",
                        transactionCancellationToken);
                }

                if (retry && context.Order.CurrentOperationId is { } previousOperationId)
                {
                    var previousOperation = await operations.GetByIdAsync(
                        previousOperationId,
                        transactionCancellationToken);
                    if (ClientOnboardingExecutionSafety.RequiresManualReconciliation(previousOperation)
                        || ClientOnboardingExecutionSafety.HasUnknownTenantScheduleEffect(
                            context.Order,
                            previousOperation))
                    {
                        return await FailWriteAsync(
                            decision.RecordId,
                            context.Order.Id,
                            "onboarding_manual_reconciliation_required",
                            "The tenant schedule effect is unknown and requires manual reconciliation.",
                            transactionCancellationToken);
                    }
                }

                if (retry
                    && context.Order.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance
                    && context.Order.PreparedManagedInstanceId is not null)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        context.Order.Id,
                        "onboarding_manual_reconciliation_required",
                        "A prepared dedicated instance requires operator reconciliation before another execution.",
                        transactionCancellationToken);
                }

                if (await operations.GetActiveByClientOnboardingOrderAsync(
                        context.Order.Id,
                        transactionCancellationToken) is not null)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        context.Order.Id,
                        "onboarding_operation_in_progress",
                        "An onboarding operation is already active.",
                        transactionCancellationToken);
                }

                var evidenceError = await EnsureExecutionEvidenceCurrentAsync(
                    context,
                    requireFreshPreview: !retry,
                    transactionCancellationToken);
                if (evidenceError is not null)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        context.Order.Id,
                        evidenceError.Code,
                        evidenceError.RedactedMessage,
                        transactionCancellationToken);
                }

                var now = clock.UtcNow;
                var operation = context.Order.FulfillmentMode
                    == ClientFulfillmentMode.TenantInExistingInstance
                    ? ProvisioningOperation.CreateTenantOnboarding(
                        uuidGenerator.New(),
                        context.Order.Id,
                        context.ProfileRevision.Revision,
                        context.Order.RequestHash,
                        context.Order.PreviewHash!,
                        decision.RecordId,
                        requestContext.CorrelationId,
                        now)
                    : ProvisioningOperation.CreateDedicatedOnboarding(
                        uuidGenerator.New(),
                        context.Order.Id,
                        context.Order.DedicatedDeploymentRevision!.Value,
                        context.Order.DeploymentSpecificationHash!,
                        context.Order.DeploymentPreviewHash!,
                        decision.RecordId,
                        requestContext.CorrelationId,
                        now);
                await operations.AddAsync(operation, transactionCancellationToken);
                if (retry)
                {
                    context.Order.RetryExecution(operation.Id, now);
                }
                else
                {
                    context.Order.StartExecution(operation.Id, now);
                }

                context.Order.AppendEvent(
                    uuidGenerator.New(),
                    retry
                        ? ClientOnboardingOrderEventKind.RetryScheduled
                        : ClientOnboardingOrderEventKind.ExecutionScheduled,
                    currentActor.Subject!,
                    requestContext.CorrelationId,
                    operation.Id,
                    null,
                    now);
                await callbackEnqueuer.EnqueueAsync(
                    context.Order,
                    context.Order.Events[^1],
                    transactionCancellationToken);
                await AppendAuditAsync(
                    context.Order,
                    retry
                        ? "client-onboarding.retry-scheduled"
                        : "client-onboarding.execution-scheduled",
                    AuditOutcome.Succeeded,
                    operation.Id,
                    now,
                    transactionCancellationToken);
                await CompleteWriteAsync(decision.RecordId, context.Order.Id, transactionCancellationToken);
                return await SucceededAsync(
                    context.Order,
                    context.ProfileRevision,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task<CommandResult<ClientOnboardingOrderView>> MutateAsync(
        Guid orderId,
        string idempotencyKey,
        string route,
        Func<
            ClientOnboardingOrderContext,
            IdempotencyDecisionResult,
            CancellationToken,
            Task<CommandResult<ClientOnboardingOrderView>>> mutate,
        CancellationToken cancellationToken)
    {
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var context = await LoadOwnedAsync(orderId, transactionCancellationToken);
                if (!context.IsSuccess)
                {
                    return Failed(context.Error!);
                }

                var decision = await BeginAsync(
                    route,
                    context.Value!.Partner.Id,
                    idempotencyKey,
                    ClientOnboardingRequestCanonicalizer.HashMutation(route, orderId),
                    transactionCancellationToken);
                var replay = await ResolveWriteAsync(
                    decision,
                    context.Value.Partner.Id,
                    transactionCancellationToken);
                if (replay is not null)
                {
                    return replay;
                }

                await capacity.AcquireLockAsync(context.Value.Partner, transactionCancellationToken);
                var lockedContext = await ReloadOrderContextAsync(
                    context.Value,
                    transactionCancellationToken);
                if (!lockedContext.IsSuccess)
                {
                    return await FailWriteAsync(
                        decision.RecordId,
                        orderId,
                        lockedContext.Error!.Code,
                        lockedContext.Error.RedactedMessage,
                        transactionCancellationToken);
                }

                return await mutate(lockedContext.Value!, decision, transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task<CommandResult<ClientOnboardingEvaluatedDedicatedPreview>> EvaluateDedicatedPreviewAsync(
        ClientOnboardingCreateContext context,
        CanonicalClientOnboardingRequest canonical,
        CancellationToken cancellationToken)
    {
        if (dedicatedPreviews is null
            || eventDeployments is null
            || deploymentRevisions is null
            || infrastructureConnections is null
            || deploymentCanonicalizer is null
            || canonical.Request.DedicatedDeploymentId is not { } deploymentId)
        {
            return DedicatedPreviewFailed(
                "dedicated_onboarding_services_unavailable",
                ApplicationErrorCategory.Unexpected,
                "Dedicated onboarding services are unavailable.");
        }

        var deployment = await eventDeployments.GetByIdAsync(deploymentId, cancellationToken);
        var revision = deployment is null
            ? null
            : await deploymentRevisions.GetLatestAsync(deployment.Id, cancellationToken);
        var connection = deployment is null
            ? null
            : await infrastructureConnections.GetByIdAsync(
                deployment.InfrastructureConnectionId,
                cancellationToken);
        var existingInstance = deployment is null
            ? null
            : await managedInstances.GetByDeploymentIdAsync(deployment.Id, cancellationToken);
        var existingDeploymentOperation = revision is null
            ? null
            : await operations.GetByDeploymentRevisionAsync(
                revision.DeploymentId,
                revision.Revision,
                cancellationToken);
        if (deployment is null
            || deployment.CustomerAccountId != context.Customer.Id
            || deployment.Status == EventDeploymentStatus.Archived
            || revision is null
            || revision.Status != EventDeploymentRevisionStatus.Approved
            || revision.HasBlockedSteps
            || revision.Revision != deployment.DesiredStateVersion
            || connection is null
            || connection.PartnerAccountId != context.Partner.Id
            || existingInstance is not null
            || existingDeploymentOperation is not null)
        {
            return DedicatedPreviewFailed(
                "dedicated_deployment_not_ready",
                ApplicationErrorCategory.Conflict,
                "The dedicated Event deployment is unavailable, already provisioned, or not exactly approved.");
        }

        var specification = deployment.DesiredState;
        var (_, currentSpecificationHash) = deploymentCanonicalizer.CanonicalizeSpecification(specification);
        if (!string.Equals(currentSpecificationHash, revision.SpecificationHash, StringComparison.Ordinal)
            || !ClientOnboardingDedicatedEvidence.MatchesProfile(
                context.ProfileRevision.Profile,
                specification))
        {
            return DedicatedPreviewFailed(
                "dedicated_deployment_profile_mismatch",
                ApplicationErrorCategory.Conflict,
                "The approved deployment revision does not match the approved dedicated profile.");
        }

        var capabilityError = ActivePartnerDeploymentAccess.EnsureProvisionable(connection, specification);
        if (capabilityError is not null)
        {
            return CommandResult<ClientOnboardingEvaluatedDedicatedPreview>.Failed(capabilityError);
        }

        var capabilityEvidenceHash = ClientOnboardingDedicatedEvidence.ComputeCapabilityHash(connection);
        var previewHash = ComputeDedicatedPreviewHash(
            context,
            canonical.Hash,
            deployment,
            revision,
            capabilityEvidenceHash,
            specification.TargetServerUuid);
        var now = clock.UtcNow;
        var preview = ClientOnboardingDedicatedPreview.Create(
            uuidGenerator.New(),
            context.Partner.Id,
            context.Customer.Id,
            context.ProfileRevision.Id,
            context.ProfileRevision.ProfileHash,
            deployment.Id,
            revision.Id,
            revision.Revision,
            canonical.Hash,
            revision.SpecificationHash,
            revision.PreviewHash,
            connection.Id,
            capabilityEvidenceHash,
            specification.TargetServerUuid,
            previewHash,
            now,
            now.Add(ClientOnboardingDedicatedPreview.MaximumLifetime),
            now);
        var view = new ClientOnboardingPreviewView(
            preview.Id,
            context.Customer.Id,
            context.ProfileRevision.Id,
            context.ProfileRevision.Revision,
            context.ProfileRevision.ProfileHash,
            ClientFulfillmentMode.DedicatedInstance,
            EventDeploymentMode.SingleTenant,
            specification.InfrastructurePlacement,
            null,
            canonical.Request.CallbackSubscriptionId,
            canonical.Hash,
            null,
            revision.SpecificationHash,
            capabilityEvidenceHash,
            preview.PreviewHash,
            specification.EventVersion,
            EventManagementContract.ApiVersion,
            null,
            null,
            preview.AssessedAt,
            preview.ExpiresAt,
            true,
            requestContext.CorrelationId,
            deployment.Id,
            revision.Id,
            revision.Revision,
            revision.SpecificationHash,
            revision.PreviewHash,
            connection.Id,
            capabilityEvidenceHash,
            specification.TargetServerUuid);
        return CommandResult<ClientOnboardingEvaluatedDedicatedPreview>.Succeeded(new(preview, view));
    }

    private async Task<CommandResult<ClientOnboardingExecutionBinding>> ResolveDedicatedExecutionBindingAsync(
        ClientOnboardingCreateContext context,
        ClientOnboardingRequestInput request,
        string requestHash,
        CancellationToken cancellationToken)
    {
        var preview = request.PreviewId is { } previewId && dedicatedPreviews is not null
            ? await dedicatedPreviews.GetAsync(context.Partner.Id, previewId, cancellationToken)
            : null;
        if (preview is null
            || preview.CustomerAccountId != context.Customer.Id
            || preview.ProfileRevisionId != context.ProfileRevision.Id
            || preview.DeploymentId != request.DedicatedDeploymentId
            || !string.Equals(preview.ProfileHash, context.ProfileRevision.ProfileHash, StringComparison.Ordinal)
            || !string.Equals(preview.RequestHash, requestHash, StringComparison.Ordinal)
            || !string.Equals(preview.PreviewHash, request.ExpectedPreviewHash, StringComparison.Ordinal)
            || !preview.IsUsableAt(clock.UtcNow))
        {
            return DedicatedBindingFailed();
        }

        var currentError = await ValidateDedicatedPreviewCurrentAsync(
            context.Partner,
            context.Customer,
            context.ProfileRevision,
            preview,
            expectedPreparedInstanceId: null,
            cancellationToken);
        if (currentError is not null)
        {
            return CommandResult<ClientOnboardingExecutionBinding>.Failed(currentError);
        }

        return CommandResult<ClientOnboardingExecutionBinding>.Succeeded(new(
            preview.Id,
            preview.ProfileHash,
            preview.SpecificationHash,
            preview.PreviewHash,
            preview.DeploymentId,
            preview.DeploymentRevisionId,
            preview.DeploymentRevision,
            preview.SpecificationHash,
            preview.DeploymentPreviewHash));
    }

    private async Task<ApplicationError?> ValidateDedicatedPreviewCurrentAsync(
        PartnerAccount partner,
        CustomerAccount customer,
        CustomerProvisioningProfileRevision profile,
        ClientOnboardingDedicatedPreview preview,
        Guid? expectedPreparedInstanceId,
        CancellationToken cancellationToken)
    {
        if (eventDeployments is null
            || deploymentRevisions is null
            || infrastructureConnections is null
            || deploymentCanonicalizer is null)
        {
            return new ApplicationError(
                "dedicated_onboarding_services_unavailable",
                ApplicationErrorCategory.Unexpected,
                "Dedicated onboarding services are unavailable.");
        }

        var deployment = await eventDeployments.ReloadAsync(preview.DeploymentId, cancellationToken);
        var revision = deployment is null
            ? null
            : await deploymentRevisions.ReloadAsync(
                deployment.Id,
                preview.DeploymentRevision,
                cancellationToken);
        var connection = deployment is null
            ? null
            : await infrastructureConnections.ReloadAsync(
                deployment.InfrastructureConnectionId,
                cancellationToken);
        var instance = deployment is null
            ? null
            : await managedInstances.GetByDeploymentIdAsync(deployment.Id, cancellationToken);
        if (instance is not null)
        {
            instance = await managedInstances.ReloadAsync(instance.Id, cancellationToken);
        }
        var deploymentOperation = revision is null
            ? null
            : await operations.GetByDeploymentRevisionAsync(
                revision.DeploymentId,
                revision.Revision,
                cancellationToken);
        if (profile.Status != CustomerProvisioningProfileRevisionStatus.Approved
            || profile.Id != preview.ProfileRevisionId
            || !string.Equals(profile.ProfileHash, preview.ProfileHash, StringComparison.Ordinal)
            || deployment is null
            || deployment.CustomerAccountId != customer.Id
            || deployment.Status == EventDeploymentStatus.Archived
            || revision is null
            || revision.Id != preview.DeploymentRevisionId
            || revision.Status != EventDeploymentRevisionStatus.Approved
            || revision.HasBlockedSteps
            || revision.Revision != deployment.DesiredStateVersion
            || !string.Equals(revision.SpecificationHash, preview.SpecificationHash, StringComparison.Ordinal)
            || !string.Equals(revision.PreviewHash, preview.DeploymentPreviewHash, StringComparison.Ordinal)
            || connection is null
            || connection.Id != preview.InfrastructureConnectionId
            || connection.PartnerAccountId != partner.Id
            || !string.Equals(
                ClientOnboardingDedicatedEvidence.ComputeCapabilityHash(connection),
                preview.CapabilityEvidenceHash,
                StringComparison.Ordinal)
            || instance?.Id != expectedPreparedInstanceId
            || expectedPreparedInstanceId is null && deploymentOperation is not null)
        {
            return DedicatedBindingError();
        }

        var (_, currentSpecificationHash) = deploymentCanonicalizer.CanonicalizeSpecification(
            deployment.DesiredState);
        return !string.Equals(currentSpecificationHash, preview.SpecificationHash, StringComparison.Ordinal)
            || !string.Equals(
                deployment.DesiredState.TargetServerUuid,
                preview.TargetServerUuid,
                StringComparison.Ordinal)
            || !ClientOnboardingDedicatedEvidence.MatchesProfile(
                profile.Profile,
                deployment.DesiredState)
            || ActivePartnerDeploymentAccess.EnsureProvisionable(connection, deployment.DesiredState) is not null
                ? DedicatedBindingError()
                : null;
    }

    private static string ComputeDedicatedPreviewHash(
        ClientOnboardingCreateContext context,
        string requestHash,
        EventDeployment deployment,
        EventDeploymentRevision revision,
        string capabilityEvidenceHash,
        string targetServerUuid)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            writer.WriteString("partnerAccountId", context.Partner.Id);
            writer.WriteString("customerAccountId", context.Customer.Id);
            writer.WriteString("profileRevisionId", context.ProfileRevision.Id);
            writer.WriteString("profileHash", context.ProfileRevision.ProfileHash);
            writer.WriteString("requestHash", requestHash);
            writer.WriteString("deploymentId", deployment.Id);
            writer.WriteString("deploymentRevisionId", revision.Id);
            writer.WriteNumber("deploymentRevision", revision.Revision);
            writer.WriteString("specificationHash", revision.SpecificationHash);
            writer.WriteString("deploymentPreviewHash", revision.PreviewHash);
            writer.WriteString("infrastructureConnectionId", deployment.InfrastructureConnectionId);
            writer.WriteString("capabilityEvidenceHash", capabilityEvidenceHash);
            writer.WriteString("targetServerUuid", targetServerUuid);
            writer.WriteEndObject();
        }

        return Convert.ToHexString(SHA256.HashData(buffer.WrittenSpan)).ToLowerInvariant();
    }

    private static CommandResult<ClientOnboardingEvaluatedDedicatedPreview> DedicatedPreviewFailed(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<ClientOnboardingEvaluatedDedicatedPreview>.Failed(new(code, category, message));

    private static CommandResult<ClientOnboardingExecutionBinding> DedicatedBindingFailed() =>
        CommandResult<ClientOnboardingExecutionBinding>.Failed(DedicatedBindingError());

    private static ApplicationError DedicatedBindingError() =>
        new(
            "dedicated_onboarding_execution_binding_stale",
            ApplicationErrorCategory.Conflict,
            "The approved profile, deployment revision, target, capability evidence, request, or preview changed.");

    private async Task<CommandResult<ClientOnboardingEvaluatedTenantPreview>> EvaluateTenantPreviewAsync(
        ClientOnboardingCreateContext context,
        CanonicalClientOnboardingRequest canonical,
        CancellationToken cancellationToken)
    {
        if (tenantPreviews is null
            || machineCredentials is null
            || instanceSnapshots is null
            || eventManagementClient is null
            || tenantProvisioning is null)
        {
            return TenantPreviewFailed(
                "tenant_onboarding_services_unavailable",
                ApplicationErrorCategory.Unexpected,
                "Tenant onboarding services are unavailable.");
        }

        var instance = context.TargetInstance!;
        var now = clock.UtcNow;
        var snapshot = await instanceSnapshots!.GetLatestAsync(instance.Id, cancellationToken);
        if (snapshot is null
            || snapshot.ObservedAt > now
            || snapshot.HealthState != InstanceHealthState.Healthy
            || snapshot.CompatibilityState != InstanceCompatibilityState.Compatible
            || !snapshot.IsFreshAt(now, ClientOnboardingTenantProvisioning.MaximumSnapshotAge))
        {
            return TenantPreviewFailed(
                "managed_event_instance_health_stale",
                ApplicationErrorCategory.Conflict,
                "A fresh healthy compatible Event instance observation is required.");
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
            return TenantPreviewFailed(
                "event_management_credential_unavailable",
                ApplicationErrorCategory.Conflict,
                "An active directional Event read/write credential is required.");
        }

        var eventRequest = tenantProvisioning.BuildRequest(
            context.Customer.Id,
            context.ProfileRevision,
            canonical.Request.Tenant!,
            canonical.Hash);
        var result = await eventManagementClient.EvaluateTenantProvisioningPreflightAsync(
            instance,
            new EventMachineCredential(
                credential.KeyId,
                new MachineCredentialReference(credential.CredentialReference)),
            eventRequest,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return CommandResult<ClientOnboardingEvaluatedTenantPreview>.Failed(result.Error!);
        }

        var preflight = result.Value!;
        var policyError = tenantProvisioning.ValidateReady(
            instance,
            context.ProfileRevision,
            eventRequest,
            preflight);
        if (policyError is not null)
        {
            return CommandResult<ClientOnboardingEvaluatedTenantPreview>.Failed(policyError);
        }

        if (preflight.AssessedAt > now || now - preflight.AssessedAt > TimeSpan.FromMinutes(1))
        {
            return TenantPreviewFailed(
                "event_tenant_preflight_stale",
                ApplicationErrorCategory.Dependency,
                "The Event tenant preflight observation is stale or ahead of the Control Plane clock.");
        }

        var evidence = tenantProvisioning.Canonicalize(
            instance.Id,
            canonical.Hash,
            context.ProfileRevision.ProfileHash,
            preflight);
        var preview = ClientOnboardingTenantPreview.Create(
            uuidGenerator.New(),
            context.Partner.Id,
            context.Customer.Id,
            context.ProfileRevision.Id,
            context.ProfileRevision.ProfileHash,
            instance.Id,
            preflight.EventInstanceId!.Value,
            canonical.Hash,
            ClientOnboardingRequestCanonicalizer.CanonicalizeTenantIntent(canonical.Request.Tenant!),
            preflight.NormalizedRequestHash,
            evidence.Json,
            evidence.PreflightHash,
            evidence.PolicyEvidenceHash,
            evidence.PreviewHash,
            preflight.EventVersion,
            preflight.ManagementApiVersion,
            preflight.RegistrationState,
            preflight.CorrelationId!,
            preflight.AssessedAt,
            preflight.AssessedAt.Add(ClientOnboardingTenantProvisioning.PreviewLifetime),
            now);
        var view = new ClientOnboardingPreviewView(
            preview.Id,
            context.Customer.Id,
            context.ProfileRevision.Id,
            context.ProfileRevision.Revision,
            context.ProfileRevision.ProfileHash,
            context.Fulfillment.FulfillmentMode,
            context.Fulfillment.EventDeploymentMode,
            null,
            instance.Id,
            canonical.Request.CallbackSubscriptionId,
            canonical.Hash,
            preview.EventNormalizedRequestHash,
            preview.PreflightHash,
            preview.PolicyEvidenceHash,
            preview.PreviewHash,
            preview.EventVersion,
            preview.ManagementApiVersion,
            preview.EventInstanceId,
            preflight.Capacity,
            preview.AssessedAt,
            preview.ExpiresAt,
            true,
            requestContext.CorrelationId);
        return CommandResult<ClientOnboardingEvaluatedTenantPreview>.Succeeded(new(preview, view));
    }

    private async Task<CommandResult<ClientOnboardingExecutionBinding>> ResolveExecutionBindingAsync(
        ClientOnboardingCreateContext context,
        ClientOnboardingRequestInput request,
        string requestHash,
        CancellationToken cancellationToken)
    {
        var preview = request.PreviewId is { } previewId
            ? await tenantPreviews!.GetAsync(context.Partner.Id, previewId, cancellationToken)
            : null;
        if (preview is null
            || preview.CustomerAccountId != context.Customer.Id
            || preview.ProfileRevisionId != context.ProfileRevision.Id
            || preview.TargetManagedInstanceId != context.TargetInstance!.Id
            || preview.EventInstanceId != context.TargetInstance.EventInstanceId
            || !string.Equals(preview.ProfileHash, context.ProfileRevision.ProfileHash, StringComparison.Ordinal)
            || !string.Equals(preview.RequestHash, requestHash, StringComparison.Ordinal)
            || !string.Equals(preview.PreviewHash, request.ExpectedPreviewHash, StringComparison.Ordinal)
            || !preview.IsUsableAt(clock.UtcNow))
        {
            return CommandResult<ClientOnboardingExecutionBinding>.Failed(new ApplicationError(
                "client_onboarding_preview_stale",
                ApplicationErrorCategory.Conflict,
                "The exact tenant onboarding preview is missing, stale, or no longer matches the request."));
        }

        return CommandResult<ClientOnboardingExecutionBinding>.Succeeded(new(
            preview.Id,
            preview.ProfileHash,
            preview.PreflightHash,
            preview.PreviewHash));
    }

    private async Task<ApplicationError?> EnsureExecutionEvidenceCurrentAsync(
        ClientOnboardingOrderContext context,
        bool requireFreshPreview,
        CancellationToken cancellationToken)
    {
        if (context.Order.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance)
        {
            var dedicatedReceipt = context.Order.DedicatedOnboardingPreviewId is { } receiptId
                && dedicatedPreviews is not null
                    ? await dedicatedPreviews.GetAsync(context.Partner.Id, receiptId, cancellationToken)
                    : null;
            if (dedicatedReceipt is null
                || dedicatedReceipt.DeploymentId != context.Order.DedicatedDeploymentId
                || dedicatedReceipt.DeploymentRevisionId != context.Order.DedicatedDeploymentRevisionId
                || dedicatedReceipt.DeploymentRevision != context.Order.DedicatedDeploymentRevision
                || !string.Equals(dedicatedReceipt.ProfileHash, context.Order.ProfileHash, StringComparison.Ordinal)
                || !string.Equals(dedicatedReceipt.RequestHash, context.Order.RequestHash, StringComparison.Ordinal)
                || !string.Equals(dedicatedReceipt.SpecificationHash, context.Order.DeploymentSpecificationHash, StringComparison.Ordinal)
                || !string.Equals(dedicatedReceipt.DeploymentPreviewHash, context.Order.DeploymentPreviewHash, StringComparison.Ordinal)
                || !string.Equals(dedicatedReceipt.PreviewHash, context.Order.PreviewHash, StringComparison.Ordinal)
                || requireFreshPreview && !dedicatedReceipt.IsUsableAt(clock.UtcNow))
            {
                return DedicatedBindingError();
            }

            return await ValidateDedicatedPreviewCurrentAsync(
                context.Partner,
                context.Customer,
                context.ProfileRevision,
                dedicatedReceipt,
                context.Order.PreparedManagedInstanceId,
                cancellationToken);
        }

        var preview = context.Order.ClientOnboardingPreviewId is { } previewId
            ? await tenantPreviews!.GetAsync(context.Partner.Id, previewId, cancellationToken)
            : null;
        var instance = context.Order.TargetManagedInstanceId is { } instanceId
            ? await managedInstances.ReloadAsync(instanceId, cancellationToken)
            : null;
        if (preview is null
            || instance is null
            || context.ProfileRevision.Status != CustomerProvisioningProfileRevisionStatus.Approved
            || !string.Equals(context.ProfileRevision.ProfileHash, context.Order.ProfileHash, StringComparison.Ordinal)
            || !string.Equals(preview.ProfileHash, context.Order.ProfileHash, StringComparison.Ordinal)
            || !string.Equals(preview.PreflightHash, context.Order.PreflightHash, StringComparison.Ordinal)
            || !string.Equals(preview.PreviewHash, context.Order.PreviewHash, StringComparison.Ordinal)
            || !string.Equals(preview.RequestHash, context.Order.RequestHash, StringComparison.Ordinal)
            || preview.TargetManagedInstanceId != instance.Id
            || preview.EventInstanceId != instance.EventInstanceId
            || instance.EventDeploymentMode != EventDeploymentMode.MultiTenant
            || instance.RegistrationState != InstanceRegistrationState.Registered
            || instance.TrustState != InstanceTrustState.Trusted
            || instance.CompatibilityState != InstanceCompatibilityState.Compatible
            || requireFreshPreview && !preview.IsUsableAt(clock.UtcNow))
        {
            return new ApplicationError(
                "client_onboarding_execution_binding_stale",
                ApplicationErrorCategory.Conflict,
                "The approved profile, target instance, request, or preview evidence changed or expired.");
        }

        var snapshot = await instanceSnapshots!.GetLatestAsync(instance.Id, cancellationToken);
        return snapshot is null
            || snapshot.ObservedAt > clock.UtcNow
            || snapshot.HealthState != InstanceHealthState.Healthy
            || snapshot.CompatibilityState != InstanceCompatibilityState.Compatible
            || !snapshot.IsFreshAt(clock.UtcNow, ClientOnboardingTenantProvisioning.MaximumSnapshotAge)
            ? new ApplicationError(
                "managed_event_instance_health_stale",
                ApplicationErrorCategory.Conflict,
                "A fresh healthy compatible Event instance observation is required.")
            : null;
    }

    private async Task<CommandResult<ClientOnboardingCreateContext>> ResolveCreateContextAsync(
        ClientOnboardingRequestInput request,
        CancellationToken cancellationToken)
    {
        var partner = await LoadPartnerAsync(cancellationToken);
        if (!partner.IsSuccess)
        {
            return CommandResult<ClientOnboardingCreateContext>.Failed(partner.Error!);
        }

        var customer = await customerAccounts.GetByIdAsync(request.CustomerAccountId, cancellationToken);
        if (customer is null
            || customer.PartnerAccountId != partner.Value!.Id
            || customer.Status != AccountStatus.Active)
        {
            return CreateContextFailed(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found.");
        }

        var profile = await profileRevisions.GetAsync(
            partner.Value.Id,
            customer.Id,
            request.ProfileRevision,
            cancellationToken);
        if (profile is null)
        {
            return CreateContextFailed(
                "customer_profile_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer provisioning profile revision was not found.");
        }

        if (profile.Status != CustomerProvisioningProfileRevisionStatus.Approved
            || profile.Profile.SchemaVersion != CustomerProvisioningProfile.CurrentSchemaVersion
            || !string.Equals(profile.ProfileHash, request.ExpectedProfileHash, StringComparison.Ordinal))
        {
            return CreateContextFailed(
                "customer_profile_not_approved",
                ApplicationErrorCategory.Conflict,
                "The exact customer provisioning profile revision is not approved.");
        }

        if (profile.Profile.FulfillmentMode != request.FulfillmentMode
            || profile.Profile.EventDeploymentMode != request.EventDeploymentMode
            || profile.Profile.InfrastructurePlacement != request.InfrastructurePlacement)
        {
            return CreateContextFailed(
                "customer_profile_fulfillment_mismatch",
                ApplicationErrorCategory.Conflict,
                "The request fulfillment axes do not match the approved customer profile.");
        }

        if (request.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance
            && profile.Profile.EventDeploymentMode != EventDeploymentMode.SingleTenant)
        {
            return CreateContextFailed(
                "dedicated_onboarding_requires_single_tenant",
                ApplicationErrorCategory.Conflict,
                "Dedicated partner onboarding requires an approved SingleTenant profile.");
        }

        if (request.CallbackSubscriptionId is { } callbackSubscriptionId)
        {
            var callbackSubscription = await callbackSubscriptions.GetAsync(
                partner.Value.Id,
                callbackSubscriptionId,
                cancellationToken);
            if (callbackSubscription is null
                || callbackSubscription.CustomerAccountId != customer.Id)
            {
                return CreateContextFailed(
                    "callback_subscription_not_found",
                    ApplicationErrorCategory.NotFound,
                    "The callback subscription was not found.");
            }

            if (callbackSubscription.Status != CallbackSubscriptionStatus.Active)
            {
                return CreateContextFailed(
                    "callback_subscription_not_active",
                    ApplicationErrorCategory.Conflict,
                    "The callback subscription is not active.");
            }
        }

        var fulfillment = ClientFulfillmentSelection.Create(
            request.FulfillmentMode,
            request.EventDeploymentMode,
            request.InfrastructurePlacement,
            request.TargetManagedInstanceId);
        ManagedEventInstance? target = null;
        if (fulfillment.TargetManagedInstanceId is { } targetId)
        {
            target = await managedInstances.GetByIdAsync(targetId, cancellationToken);
            if (target is null)
            {
                return CreateContextFailed(
                    "managed_event_instance_not_found",
                    ApplicationErrorCategory.NotFound,
                    "The managed Event instance was not found.");
            }

            if (target.EventDeploymentMode != EventDeploymentMode.MultiTenant)
            {
                return CreateContextFailed(
                    "managed_event_instance_requires_multi_tenant",
                    ApplicationErrorCategory.Conflict,
                    "Tenant onboarding requires a MultiTenant managed Event instance.");
            }

            var targetCustomer = await customerAccounts.GetByIdAsync(
                target.CustomerAccountId,
                cancellationToken);
            if (targetCustomer is null || targetCustomer.PartnerAccountId != partner.Value.Id)
            {
                return CreateContextFailed(
                    "managed_event_instance_not_found",
                    ApplicationErrorCategory.NotFound,
                    "The managed Event instance was not found.");
            }

            if (target.RegistrationState != InstanceRegistrationState.Registered
                || target.TrustState != InstanceTrustState.Trusted
                || target.CompatibilityState != InstanceCompatibilityState.Compatible)
            {
                return CreateContextFailed(
                    "managed_event_instance_not_compatible",
                    ApplicationErrorCategory.Conflict,
                    "The target managed Event instance is not ready for tenant onboarding.");
            }
        }

        return CommandResult<ClientOnboardingCreateContext>.Succeeded(new(
            partner.Value,
            customer,
            profile,
            fulfillment,
            target));
    }

    private async Task<CommandResult<ClientOnboardingCreateContext>> ReloadCreateContextAsync(
        ClientOnboardingCreateContext context,
        ClientOnboardingRequestInput request,
        CancellationToken cancellationToken)
    {
        await partnerAccounts.ReloadAsync(context.Partner.Id, cancellationToken);
        await customerAccounts.ReloadAsync(context.Customer.Id, cancellationToken);
        await profileRevisions.ReloadAsync(
            context.Partner.Id,
            context.Customer.Id,
            context.ProfileRevision.Revision,
            cancellationToken);
        if (context.TargetInstance is not null)
        {
            await managedInstances.ReloadAsync(context.TargetInstance.Id, cancellationToken);
        }

        if (request.DedicatedDeploymentId is { } deploymentId && eventDeployments is not null)
        {
            var deployment = await eventDeployments.ReloadAsync(deploymentId, cancellationToken);
            if (deployment is not null)
            {
                if (infrastructureConnections is not null)
                {
                    await infrastructureConnections.ReloadAsync(
                        deployment.InfrastructureConnectionId,
                        cancellationToken);
                }

                if (deploymentRevisions is not null)
                {
                    var latest = await deploymentRevisions.GetLatestAsync(
                        deployment.Id,
                        cancellationToken);
                    if (latest is not null)
                    {
                        await deploymentRevisions.ReloadAsync(
                            deployment.Id,
                            latest.Revision,
                            cancellationToken);
                    }
                }
            }
        }

        return await ResolveCreateContextAsync(request, cancellationToken);
    }

    private async Task<CommandResult<ClientOnboardingOrderContext>> LoadOwnedAsync(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var partner = await LoadPartnerAsync(cancellationToken);
        if (!partner.IsSuccess)
        {
            return CommandResult<ClientOnboardingOrderContext>.Failed(partner.Error!);
        }

        var order = await onboardingOrders.GetAsync(partner.Value!.Id, orderId, cancellationToken);
        if (order is null)
        {
            return OrderNotFound();
        }

        var customer = await customerAccounts.GetByIdAsync(order.CustomerAccountId, cancellationToken);
        if (customer is null || customer.PartnerAccountId != partner.Value.Id)
        {
            return OrderNotFound();
        }

        var profile = await profileRevisions.GetByIdAsync(
            partner.Value.Id,
            customer.Id,
            order.RequestedProfileRevisionId,
            cancellationToken);
        return profile is null
            ? OrderNotFound()
            : CommandResult<ClientOnboardingOrderContext>.Succeeded(new(
                partner.Value,
                customer,
                profile,
                order));
    }

    private async Task<CommandResult<ClientOnboardingOrderContext>> ReloadOrderContextAsync(
        ClientOnboardingOrderContext context,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.ReloadAsync(context.Partner.Id, cancellationToken);
        var order = await onboardingOrders.ReloadAsync(
            context.Partner.Id,
            context.Order.Id,
            cancellationToken);
        var customer = order is null
            ? null
            : await customerAccounts.ReloadAsync(order.CustomerAccountId, cancellationToken);
        var profile = customer is null
            ? null
            : await profileRevisions.ReloadAsync(
                context.Partner.Id,
                customer.Id,
                context.ProfileRevision.Revision,
                cancellationToken);
        return partner is null
            || partner.Status != AccountStatus.Active
            || order is null
            || customer is null
            || customer.PartnerAccountId != partner.Id
            || profile is null
            || profile.Id != order.RequestedProfileRevisionId
            ? OrderNotFound()
            : CommandResult<ClientOnboardingOrderContext>.Succeeded(new(
                partner,
                customer,
                profile,
                order));
    }

    private async Task<CommandResult<PartnerAccount>> LoadPartnerAsync(
        CancellationToken cancellationToken)
    {
        var partner = currentActor.PartnerAccountId is { Version: 7 } partnerAccountId
            ? await partnerAccounts.GetByIdAsync(partnerAccountId, cancellationToken)
            : null;
        return partner is null || partner.Status != AccountStatus.Active
            ? CommandResult<PartnerAccount>.Failed(new ApplicationError(
                "partner_account_not_found",
                ApplicationErrorCategory.NotFound,
                "The partner account was not found."))
            : CommandResult<PartnerAccount>.Succeeded(partner);
    }

    private Task<IdempotencyDecisionResult> BeginAsync(
        string route,
        Guid partnerAccountId,
        string key,
        byte[] requestHash,
        CancellationToken cancellationToken) =>
        idempotency.BeginAsync(
            route,
            partnerAccountId.ToString("D"),
            key,
            requestHash,
            IdempotencyRetention,
            cancellationToken);

    private async Task<CommandResult<ClientOnboardingOrderView>?> ResolveWriteAsync(
        IdempotencyDecisionResult decision,
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        if (decision.Decision == IdempotencyDecision.Acquired)
        {
            return null;
        }

        if (decision.Decision == IdempotencyDecision.Replay)
        {
            var stored = ReadStoredWrite(decision.Result);
            if (stored?.ErrorCode is { } errorCode)
            {
                return Failed(Conflict(errorCode, "The idempotent onboarding write was rejected."));
            }

            var order = stored?.OrderId is { } orderId
                ? await onboardingOrders.GetAsync(partnerAccountId, orderId, cancellationToken)
                : null;
            if (order is not null)
            {
                var profile = await profileRevisions.GetByIdAsync(
                    partnerAccountId,
                    order.CustomerAccountId,
                    order.RequestedProfileRevisionId,
                    cancellationToken);
                if (profile is not null)
                {
                    return await SucceededAsync(order, profile, cancellationToken);
                }
            }
        }

        return decision.Decision switch
        {
            IdempotencyDecision.Conflict => Failed(Conflict(
                "idempotency_key_conflict",
                "The Idempotency-Key was already used for a different request.")),
            IdempotencyDecision.Expired => Failed(Conflict(
                "idempotency_key_expired",
                "The Idempotency-Key reservation has expired and cannot be reused.")),
            _ => Failed(Conflict(
                "idempotency_request_in_progress",
                "An identical onboarding request is still being committed."))
        };
    }

    private async Task<CommandResult<ClientOnboardingOrderView>> ResolveExternalReferenceAsync(
        Guid idempotencyRecordId,
        ClientOnboardingOrder existing,
        CustomerProvisioningProfileRevision profileRevision,
        string requestHash,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
        {
            return await FailWriteAsync(
                idempotencyRecordId,
                existing.Id,
                "onboarding_external_reference_conflict",
                "The external onboarding reference already identifies a different request.",
                cancellationToken);
        }

        await CompleteWriteAsync(idempotencyRecordId, existing.Id, cancellationToken);
        return await SucceededAsync(existing, profileRevision, cancellationToken);
    }

    private static CommandResult<ClientOnboardingPreviewView>? ResolvePreview(
        IdempotencyDecisionResult decision)
    {
        if (decision.Decision == IdempotencyDecision.Acquired)
        {
            return null;
        }

        if (decision.Decision == IdempotencyDecision.Replay)
        {
            try
            {
                var preview = JsonSerializer.Deserialize<ClientOnboardingPreviewView>(
                    decision.Result ?? string.Empty);
                if (preview is not null)
                {
                    return CommandResult<ClientOnboardingPreviewView>.Succeeded(preview);
                }
            }
            catch (JsonException)
            {
            }
        }

        var error = decision.Decision switch
        {
            IdempotencyDecision.Conflict => Conflict(
                "idempotency_key_conflict",
                "The Idempotency-Key was already used for a different request."),
            IdempotencyDecision.Expired => Conflict(
                "idempotency_key_expired",
                "The Idempotency-Key reservation has expired and cannot be reused."),
            _ => Conflict(
                "idempotency_request_in_progress",
                "An identical onboarding preview is still being committed.")
        };
        return CommandResult<ClientOnboardingPreviewView>.Failed(error);
    }

    private async Task<CommandResult<ClientOnboardingOrderView>> FailWriteAsync(
        Guid idempotencyRecordId,
        Guid orderId,
        string code,
        string message,
        CancellationToken cancellationToken)
    {
        var stored = JsonSerializer.Serialize(new StoredOnboardingWrite(orderId, code));
        if (!await idempotency.FailAsync(
                idempotencyRecordId,
                409,
                stored,
                cancellationToken))
        {
            throw new InvalidOperationException("The onboarding idempotency failure could not be recorded.");
        }

        return Failed(Conflict(code, message));
    }

    private async Task CompleteWriteAsync(
        Guid idempotencyRecordId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var stored = JsonSerializer.Serialize(new StoredOnboardingWrite(orderId, null));
        if (!await idempotency.CompleteAsync(
                idempotencyRecordId,
                202,
                stored,
                cancellationToken))
        {
            throw new InvalidOperationException("The onboarding idempotency result could not be recorded.");
        }
    }

    private Task AppendAuditAsync(
        ClientOnboardingOrder order,
        string action,
        AuditOutcome outcome,
        Guid? operationId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Machine,
                currentActor.Subject!,
                action,
                "client-onboarding-order",
                order.Id.ToString("D"),
                outcome,
                requestContext.CorrelationId,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["customerAccountId"] = order.CustomerAccountId.ToString("D"),
                    ["fulfillmentMode"] = order.FulfillmentMode.ToString(),
                    ["state"] = order.State.ToString(),
                    ["operationId"] = operationId?.ToString("D") ?? "none"
                },
                occurredAt),
            cancellationToken);

    private static StoredOnboardingWrite? ReadStoredWrite(string? value)
    {
        try
        {
            return JsonSerializer.Deserialize<StoredOnboardingWrite>(value ?? string.Empty);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool CanCancel(ClientOnboardingOrderState state) => state is
        ClientOnboardingOrderState.Draft
        or ClientOnboardingOrderState.Previewed
        or ClientOnboardingOrderState.AwaitingApproval
        or ClientOnboardingOrderState.Approved
        or ClientOnboardingOrderState.Executing
        or ClientOnboardingOrderState.WaitingForProvider
        or ClientOnboardingOrderState.WaitingForEventRegistration
        or ClientOnboardingOrderState.WaitingForTenantProvisioning;

    private async Task<CommandResult<ClientOnboardingOrderView>> SucceededAsync(
        ClientOnboardingOrder order,
        CustomerProvisioningProfileRevision profileRevision,
        CancellationToken cancellationToken)
    {
        var hasDeadLetter = order.CallbackSubscriptionId is not null
            && (await callbackDeliveries.ListByOrderAsync(
                order.PartnerAccountId,
                order.Id,
                ClientOnboardingCallbackDeliveryStatus.DeadLettered,
                1,
                cancellationToken)).Count > 0;
        var administrationInstanceId = order.ResultManagedInstanceId
            ?? (order.ResultManagedTenantBindingId is not null ? order.TargetManagedInstanceId : null);
        var instanceAdministrationEntryUrl = order.State == ClientOnboardingOrderState.Completed
            && administrationInstanceId is { } instanceId
                ? (await managedInstances.GetByIdAsync(instanceId, cancellationToken))?.PublicEndpoint
                : null;
        var operation = order.CurrentOperationId is { } operationId
            ? await operations.GetByIdAsync(operationId, cancellationToken)
            : null;
        var unknownTenantScheduleEffect =
            ClientOnboardingExecutionSafety.HasUnknownTenantScheduleEffect(order, operation);
        var requiresManualReconciliation =
            ClientOnboardingExecutionSafety.RequiresManualReconciliation(operation);
        var canCreate = PartnerMachineAuthorization.HasPermission(
            currentActor,
            PartnerMachinePermission.OnboardingCreate);
        return CommandResult<ClientOnboardingOrderView>.Succeeded(
            ClientOnboardingOrderView.From(
                order,
                profileRevision,
                hasDeadLetter,
                instanceAdministrationEntryUrl,
                PartnerMachineAuthorization.HasPermission(
                    currentActor,
                    PartnerMachinePermission.OnboardingRead),
                canCreate && order.State == ClientOnboardingOrderState.AwaitingApproval,
                canCreate && order.State == ClientOnboardingOrderState.Approved,
                PartnerMachineAuthorization.HasPermission(
                    currentActor,
                    PartnerMachinePermission.OnboardingCancel)
                    && CanCancel(order.State)
                    && !unknownTenantScheduleEffect
                    && !requiresManualReconciliation,
                canCreate
                    && order.State == ClientOnboardingOrderState.Failed
                    && (order.FulfillmentMode != ClientFulfillmentMode.DedicatedInstance
                        || order.PreparedManagedInstanceId is null)
                    && !unknownTenantScheduleEffect
                    && !requiresManualReconciliation,
                requestContext.CorrelationId));
    }

    private static CommandResult<ClientOnboardingOrderView> Failed(ApplicationError error) =>
        CommandResult<ClientOnboardingOrderView>.Failed(error);

    private static ApplicationError Conflict(string code, string message) =>
        new(code, ApplicationErrorCategory.Conflict, message);

    private static CommandResult<ClientOnboardingCreateContext> CreateContextFailed(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<ClientOnboardingCreateContext>.Failed(new(code, category, message));

    private static CommandResult<ClientOnboardingOrderContext> OrderNotFound() =>
        CommandResult<ClientOnboardingOrderContext>.Failed(new ApplicationError(
            "client_onboarding_order_not_found",
            ApplicationErrorCategory.NotFound,
            "The client onboarding order was not found."));

    private static async Task ValidateRequestAsync(
        ClientOnboardingRequestInput? request,
        string idempotencyKey,
        bool isPreview,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw new ValidationException([
                new ValidationFailure(nameof(request), "A client onboarding request is required.")
            ]);
        }

        await new ClientOnboardingRequestValidator().ValidateAndThrowAsync(request, cancellationToken);
        if (isPreview
            ? request.PreviewId is not null || request.ExpectedPreviewHash is not null
            : request.PreviewId is null || request.ExpectedPreviewHash is null)
        {
            throw new ValidationException([
                new ValidationFailure(
                    nameof(request.PreviewId),
                    isPreview
                        ? "A preview request cannot bind itself to an existing preview."
                        : "Creating onboarding requires the exact preview id and hash.")
            ]);
        }

        ValidateIdempotencyKey(idempotencyKey);
    }

    private static void ValidateOrderWrite(Guid orderId, string idempotencyKey)
    {
        ValidateOrderId(orderId);
        ValidateIdempotencyKey(idempotencyKey);
    }

    private static void ValidateOrderId(Guid orderId)
    {
        if (orderId.Version != 7)
        {
            throw new ValidationException([
                new ValidationFailure(nameof(orderId), "A UUIDv7 onboarding order identifier is required.")
            ]);
        }
    }

    private static void ValidateIdempotencyKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)
            || key.Length > 200
            || key.Any(character => character is < '!' or > '~'))
        {
            throw new ValidationException([
                new ValidationFailure(
                    "Idempotency-Key",
                    "A printable ASCII Idempotency-Key no longer than 200 characters is required.")
            ]);
        }
    }

    private sealed record StoredOnboardingWrite(Guid? OrderId, string? ErrorCode);

    private static CommandResult<ClientOnboardingEvaluatedTenantPreview> TenantPreviewFailed(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<ClientOnboardingEvaluatedTenantPreview>.Failed(new(code, category, message));
}

internal sealed class ClientOnboardingRequestValidator
    : AbstractValidator<ClientOnboardingRequestInput>
{
    public ClientOnboardingRequestValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.ExternalSource)
            .NotEmpty()
            .MaximumLength(100)
            .Must(IsBoundedIdentity);
        RuleFor(request => request.ExternalReference)
            .NotEmpty()
            .MaximumLength(200)
            .Must(IsBoundedIdentity);
        RuleFor(request => request.ProfileRevision).GreaterThan(0);
        RuleFor(request => request.ExpectedProfileHash).Must(IsSha256);
        RuleFor(request => request.FulfillmentMode).IsInEnum();
        RuleFor(request => request.EventDeploymentMode).IsInEnum();
        RuleFor(request => request.InfrastructurePlacement)
            .Must(value => value is null || Enum.IsDefined(value.Value));
        RuleFor(request => request.TargetManagedInstanceId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.CallbackSubscriptionId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.PreviewId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.ExpectedPreviewHash)
            .Must(value => value is null || IsSha256(value));
        RuleFor(request => request.DedicatedDeploymentId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request).Custom((request, context) =>
        {
            if (request.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance
                && (request.EventDeploymentMode != EventDeploymentMode.SingleTenant
                    || request.InfrastructurePlacement is null
                    || request.TargetManagedInstanceId is not null
                    || request.Tenant is not null
                    || request.DedicatedDeploymentId is null))
            {
                context.AddFailure(
                    nameof(request.FulfillmentMode),
                    "Dedicated fulfillment requires an approved deployment, SingleTenant mode, infrastructure placement, and no existing target.");
            }

            if (request.FulfillmentMode == ClientFulfillmentMode.TenantInExistingInstance
                && (request.EventDeploymentMode != EventDeploymentMode.MultiTenant
                    || request.InfrastructurePlacement is not null
                    || request.TargetManagedInstanceId is null
                    || request.Tenant is null
                    || request.DedicatedDeploymentId is not null))
            {
                context.AddFailure(
                    nameof(request.FulfillmentMode),
                    "Tenant fulfillment requires a MultiTenant target and no infrastructure placement.");
            }

            if (request.Tenant is { } tenant)
            {
                ValidateTenant(tenant, context);
            }
        });
    }

    private static bool IsBoundedIdentity(string? value) =>
        value is not null
        && value.Trim().Length > 0
        && value.All(character => character is >= ' ' and <= '~');

    private static bool IsSha256(string value) =>
        value is { Length: 64 }
        && value.All(character =>
            char.IsAsciiDigit(character) || character is >= 'a' and <= 'f');

    private static void ValidateTenant(
        ClientTenantProvisioningInput tenant,
        ValidationContext<ClientOnboardingRequestInput> context)
    {
        if (string.IsNullOrWhiteSpace(tenant.TenantName) || tenant.TenantName.Trim().Length > 200
            || !IsSlug(tenant.TenantSlug))
        {
            context.AddFailure(nameof(tenant), "A bounded tenant name and lowercase slug are required.");
        }

        var administrator = tenant.Administrator;
        if (administrator is null
            || (administrator.ExternalIdentity is null) == (administrator.Invitation is null))
        {
            context.AddFailure(nameof(tenant.Administrator), "Exactly one tenant administrator bootstrap is required.");
            return;
        }

        var email = administrator.ExternalIdentity?.Email ?? administrator.Invitation!.Email;
        if (!System.Net.Mail.MailAddress.TryCreate(email?.Trim(), out var address)
            || !string.Equals(address.Address, email?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            context.AddFailure(nameof(tenant.Administrator), "A valid administrator email is required.");
        }

        var firstName = administrator.ExternalIdentity?.FirstName ?? administrator.Invitation!.FirstName;
        var lastName = administrator.ExternalIdentity?.LastName ?? administrator.Invitation!.LastName;
        var displayName = administrator.ExternalIdentity?.DisplayName ?? administrator.Invitation!.DisplayName;
        if (string.IsNullOrWhiteSpace(firstName) || firstName.Trim().Length > 100
            || string.IsNullOrWhiteSpace(lastName) || lastName.Trim().Length > 100
            || displayName?.Trim().Length > 200)
        {
            context.AddFailure(nameof(tenant.Administrator), "Administrator names exceed the closed contract.");
        }

        if (administrator.ExternalIdentity is { } identity
            && (string.IsNullOrWhiteSpace(identity.IdentityProvider)
                || identity.IdentityProvider.Trim().Length > 100
                || string.IsNullOrWhiteSpace(identity.Subject)
                || identity.Subject.Trim().Length > 200))
        {
            context.AddFailure(nameof(tenant.Administrator), "External administrator identity is invalid.");
        }
    }

    private static bool IsSlug(string? value) =>
        value is { Length: > 0 and <= 100 }
        && value[0] != '-'
        && value[^1] != '-'
        && value.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-')
        && !value.Contains("--", StringComparison.Ordinal);
}

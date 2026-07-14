// ABOUTME: Models durable partner client onboarding orders and references to Event-owned tenant outcomes.
// ABOUTME: Stores orchestration identity and freshness only, never Event tenant settings, members, or content.

using System.Collections.ObjectModel;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Onboarding;

public enum ClientOnboardingOrderState
{
    Draft,
    Previewed,
    AwaitingApproval,
    Approved,
    Executing,
    WaitingForProvider,
    WaitingForEventRegistration,
    WaitingForTenantProvisioning,
    Completed,
    Failed,
    Cancelled
}

public enum ClientOnboardingOrderEventKind
{
    Created,
    AwaitingApproval,
    Approved,
    ExecutionScheduled,
    RetryScheduled,
    Cancelled,
    Failed,
    WaitingForProvider,
    WaitingForEventRegistration,
    WaitingForTenantProvisioning,
    Completed
}

public sealed class ClientOnboardingOrderEvent
{
    internal ClientOnboardingOrderEvent(
        Guid id,
        ClientOnboardingOrderEventKind kind,
        ClientOnboardingOrderState state,
        string actorId,
        string correlationId,
        Guid? operationId,
        string? code,
        DateTimeOffset occurredAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(state))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        Kind = kind;
        State = state;
        ActorId = DomainGuard.Required(actorId, 200, nameof(actorId));
        CorrelationId = DomainGuard.Required(correlationId, 200, nameof(correlationId));
        OperationId = operationId is null
            ? null
            : DomainIdentity.RequireVersion7(operationId.Value, nameof(operationId));
        Code = DomainGuard.Optional(code, 100, nameof(code));
        OccurredAt = UtcTime.Require(occurredAt, nameof(occurredAt));
    }

    public Guid Id { get; }
    public ClientOnboardingOrderEventKind Kind { get; }
    public ClientOnboardingOrderState State { get; }
    public string ActorId { get; }
    public string CorrelationId { get; }
    public Guid? OperationId { get; }
    public string? Code { get; }
    public DateTimeOffset OccurredAt { get; }
}

public sealed class ClientOnboardingOrder
{
    public const int MaximumEvents = 100;

    private readonly List<ClientOnboardingOrderEvent> _events = [];
    private readonly ReadOnlyCollection<ClientOnboardingOrderEvent> _readOnlyEvents;

    private ClientOnboardingOrder()
    {
        ExternalSource = null!;
        ExternalReference = null!;
        RequestHash = null!;
        CreatedByActorId = null!;
        _readOnlyEvents = _events.AsReadOnly();
    }

    private ClientOnboardingOrder(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        string externalSource,
        string externalReference,
        ClientFulfillmentSelection fulfillment,
        Guid requestedProfileRevisionId,
        ClientOnboardingExecutionBinding? executionBinding,
        Guid? callbackSubscriptionId,
        string requestHash,
        string createdByActorId,
        DateTimeOffset createdAt)
        : this()
    {
        ArgumentNullException.ThrowIfNull(fulfillment);
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        ExternalSource = DomainGuard.Required(externalSource, 100, nameof(externalSource));
        ExternalReference = DomainGuard.Required(externalReference, 200, nameof(externalReference));
        FulfillmentMode = fulfillment.FulfillmentMode;
        TargetManagedInstanceId = fulfillment.TargetManagedInstanceId;
        RequestedProfileRevisionId = DomainIdentity.RequireVersion7(
            requestedProfileRevisionId,
            nameof(requestedProfileRevisionId));
        if (executionBinding is null)
        {
            throw new ArgumentException(
                "Client onboarding requires an exact persisted preview binding.",
                nameof(executionBinding));
        }

        var previewId = DomainIdentity.RequireVersion7(executionBinding.PreviewId, nameof(executionBinding));
        ClientOnboardingPreviewId = fulfillment.FulfillmentMode
            == ClientFulfillmentMode.TenantInExistingInstance
            ? previewId
            : null;
        DedicatedOnboardingPreviewId = fulfillment.FulfillmentMode
            == ClientFulfillmentMode.DedicatedInstance
            ? previewId
            : null;
        ProfileHash = executionBinding is null
            ? null
            : DomainGuard.Sha256(executionBinding.ProfileHash, nameof(executionBinding));
        PreflightHash = executionBinding is null
            ? null
            : DomainGuard.Sha256(executionBinding.PreflightHash, nameof(executionBinding));
        PreviewHash = executionBinding is null
            ? null
            : DomainGuard.Sha256(executionBinding.PreviewHash, nameof(executionBinding));
        if (fulfillment.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance)
        {
            DedicatedDeploymentId = DomainIdentity.RequireVersion7(
                executionBinding.DedicatedDeploymentId
                    ?? throw new ArgumentException("A dedicated deployment binding is required.", nameof(executionBinding)),
                nameof(executionBinding));
            DedicatedDeploymentRevisionId = DomainIdentity.RequireVersion7(
                executionBinding.DedicatedDeploymentRevisionId
                    ?? throw new ArgumentException("A dedicated deployment revision is required.", nameof(executionBinding)),
                nameof(executionBinding));
            if (executionBinding.DedicatedDeploymentRevision is null or <= 0)
            {
                throw new ArgumentException("A positive dedicated deployment revision is required.", nameof(executionBinding));
            }

            DedicatedDeploymentRevision = executionBinding.DedicatedDeploymentRevision;
            DeploymentSpecificationHash = DomainGuard.Sha256(
                executionBinding.DeploymentSpecificationHash!,
                nameof(executionBinding));
            DeploymentPreviewHash = DomainGuard.Sha256(
                executionBinding.DeploymentPreviewHash!,
                nameof(executionBinding));
        }
        else if (executionBinding.DedicatedDeploymentId is not null
            || executionBinding.DedicatedDeploymentRevisionId is not null
            || executionBinding.DedicatedDeploymentRevision is not null
            || executionBinding.DeploymentSpecificationHash is not null
            || executionBinding.DeploymentPreviewHash is not null)
        {
            throw new ArgumentException("Tenant onboarding cannot bind a dedicated deployment.", nameof(executionBinding));
        }
        CallbackSubscriptionId = callbackSubscriptionId is null
            ? null
            : DomainIdentity.RequireVersion7(callbackSubscriptionId.Value, nameof(callbackSubscriptionId));
        RequestHash = DomainGuard.Sha256(requestHash, nameof(requestHash));
        CreatedByActorId = DomainGuard.Required(createdByActorId, 200, nameof(createdByActorId));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
        State = ClientOnboardingOrderState.Draft;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public string ExternalSource { get; }
    public string ExternalReference { get; }
    public ClientFulfillmentMode FulfillmentMode { get; }
    public Guid RequestedProfileRevisionId { get; }
    public Guid? ClientOnboardingPreviewId { get; }
    public Guid? DedicatedOnboardingPreviewId { get; }
    public string? ProfileHash { get; }
    public string? PreflightHash { get; }
    public string? PreviewHash { get; }
    public Guid? DedicatedDeploymentId { get; }
    public Guid? DedicatedDeploymentRevisionId { get; }
    public long? DedicatedDeploymentRevision { get; }
    public string? DeploymentSpecificationHash { get; }
    public string? DeploymentPreviewHash { get; }
    public Guid? TargetManagedInstanceId { get; }
    public ClientOnboardingOrderState State { get; private set; }
    public Guid? CurrentOperationId { get; private set; }
    public Guid? ResultManagedInstanceId { get; private set; }
    public Guid? ResultManagedTenantBindingId { get; private set; }
    public Guid? EventTenantProvisioningOperationId { get; private set; }
    public Guid? PreparedManagedInstanceId { get; private set; }
    public Guid? RegistrationChallengeId { get; private set; }
    public Guid? EventDeploymentProvisioningOperationId { get; private set; }
    public string? ExecutionPreflightHash { get; private set; }
    public DateTimeOffset? ExecutionPreflightAssessedAt { get; private set; }
    public Guid? CallbackSubscriptionId { get; }
    public string RequestHash { get; }
    public string CreatedByActorId { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? FailedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public IReadOnlyList<ClientOnboardingOrderEvent> Events => _readOnlyEvents;

    public static ClientOnboardingOrder Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        string externalSource,
        string externalReference,
        ClientFulfillmentSelection fulfillment,
        Guid requestedProfileRevisionId,
        ClientOnboardingExecutionBinding? executionBinding,
        Guid? callbackSubscriptionId,
        string requestHash,
        string createdByActorId,
        DateTimeOffset createdAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            externalSource,
            externalReference,
            fulfillment,
            requestedProfileRevisionId,
            executionBinding,
            callbackSubscriptionId,
            requestHash,
            createdByActorId,
            createdAt);

    public static ClientOnboardingOrder Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        string externalSource,
        string externalReference,
        ClientFulfillmentSelection fulfillment,
        Guid requestedProfileRevisionId,
        Guid? callbackSubscriptionId,
        string requestHash,
        string createdByActorId,
        DateTimeOffset createdAt) =>
        Create(
            id,
            partnerAccountId,
            customerAccountId,
            externalSource,
            externalReference,
            fulfillment,
            requestedProfileRevisionId,
            null,
            callbackSubscriptionId,
            requestHash,
            createdByActorId,
            createdAt);

    public void MarkPreviewed(DateTimeOffset changedAt) =>
        TransitionTo(ClientOnboardingOrderState.Previewed, changedAt, ClientOnboardingOrderState.Draft);

    public void AwaitApproval(DateTimeOffset changedAt) =>
        TransitionTo(
            ClientOnboardingOrderState.AwaitingApproval,
            changedAt,
            ClientOnboardingOrderState.Previewed);

    public void Approve(DateTimeOffset approvedAt)
    {
        TransitionTo(
            ClientOnboardingOrderState.Approved,
            approvedAt,
            ClientOnboardingOrderState.AwaitingApproval);
        ApprovedAt = approvedAt;
    }

    public void StartExecution(Guid operationId, DateTimeOffset changedAt)
    {
        var validatedOperationId = DomainIdentity.RequireVersion7(operationId, nameof(operationId));
        TransitionTo(
            ClientOnboardingOrderState.Executing,
            changedAt,
            ClientOnboardingOrderState.Approved);
        CurrentOperationId = validatedOperationId;
    }

    public void RetryExecution(Guid operationId, DateTimeOffset changedAt)
    {
        var validatedOperationId = DomainIdentity.RequireVersion7(operationId, nameof(operationId));
        TransitionTo(
            ClientOnboardingOrderState.Executing,
            changedAt,
            ClientOnboardingOrderState.Failed);
        FailedAt = null;
        CurrentOperationId = validatedOperationId;
    }

    public void WaitForProvider(DateTimeOffset changedAt) =>
        TransitionTo(
            ClientOnboardingOrderState.WaitingForProvider,
            changedAt,
            ClientOnboardingOrderState.Executing);

    public void WaitForEventRegistration(DateTimeOffset changedAt) =>
        TransitionTo(
            ClientOnboardingOrderState.WaitingForEventRegistration,
            changedAt,
            ClientOnboardingOrderState.Executing,
            ClientOnboardingOrderState.WaitingForProvider);

    public void PrepareDedicatedExecution(
        Guid managedInstanceId,
        Guid registrationChallengeId,
        DateTimeOffset preparedAt)
    {
        EnsureFulfillmentMode(ClientFulfillmentMode.DedicatedInstance);
        if (State != ClientOnboardingOrderState.Executing)
        {
            throw new InvalidOperationException("Dedicated preparation requires an executing order.");
        }

        var normalizedInstanceId = DomainIdentity.RequireVersion7(managedInstanceId, nameof(managedInstanceId));
        var normalizedChallengeId = DomainIdentity.RequireVersion7(
            registrationChallengeId,
            nameof(registrationChallengeId));
        if (PreparedManagedInstanceId is { } existingInstance && existingInstance != normalizedInstanceId
            || RegistrationChallengeId is { } existingChallenge && existingChallenge != normalizedChallengeId)
        {
            throw new InvalidOperationException("Dedicated preparation identities cannot be replaced.");
        }

        UtcTime.RequireNotBefore(preparedAt, UpdatedAt, nameof(preparedAt));
        PreparedManagedInstanceId = normalizedInstanceId;
        RegistrationChallengeId = normalizedChallengeId;
        UpdatedAt = preparedAt;
    }

    public void RecordEventDeploymentProvisioningOperation(
        Guid provisioningOperationId,
        DateTimeOffset recordedAt)
    {
        EnsureFulfillmentMode(ClientFulfillmentMode.DedicatedInstance);
        if (State is not (ClientOnboardingOrderState.Executing or ClientOnboardingOrderState.WaitingForProvider))
        {
            throw new InvalidOperationException("The deployment operation requires an executing dedicated order.");
        }

        var normalized = DomainIdentity.RequireVersion7(
            provisioningOperationId,
            nameof(provisioningOperationId));
        if (EventDeploymentProvisioningOperationId is { } existing && existing != normalized)
        {
            throw new InvalidOperationException("The deployment provisioning operation cannot be replaced.");
        }

        UtcTime.RequireNotBefore(recordedAt, UpdatedAt, nameof(recordedAt));
        EventDeploymentProvisioningOperationId = normalized;
        UpdatedAt = recordedAt;
    }

    public void WaitForTenantProvisioning(DateTimeOffset changedAt)
    {
        EnsureFulfillmentMode(ClientFulfillmentMode.TenantInExistingInstance);
        TransitionTo(
            ClientOnboardingOrderState.WaitingForTenantProvisioning,
            changedAt,
            ClientOnboardingOrderState.Executing);
    }

    public void RecordExecutionPreflight(
        string preflightHash,
        DateTimeOffset assessedAt,
        DateTimeOffset recordedAt)
    {
        EnsureFulfillmentMode(ClientFulfillmentMode.TenantInExistingInstance);
        if (State != ClientOnboardingOrderState.Executing)
        {
            throw new InvalidOperationException("Execution preflight requires an executing order.");
        }

        UtcTime.RequireNotBefore(assessedAt, CreatedAt, nameof(assessedAt));
        UtcTime.RequireNotBefore(recordedAt, assessedAt, nameof(recordedAt));
        ExecutionPreflightHash = DomainGuard.Sha256(preflightHash, nameof(preflightHash));
        ExecutionPreflightAssessedAt = assessedAt;
        UpdatedAt = recordedAt;
    }

    public void RecordEventTenantProvisioningOperation(
        Guid eventOperationId,
        DateTimeOffset recordedAt)
    {
        EnsureFulfillmentMode(ClientFulfillmentMode.TenantInExistingInstance);
        if (State is not (ClientOnboardingOrderState.Executing
            or ClientOnboardingOrderState.WaitingForTenantProvisioning))
        {
            throw new InvalidOperationException("The Event operation requires an executing tenant order.");
        }

        var normalized = DomainIdentity.RequireVersion7(eventOperationId, nameof(eventOperationId));
        if (EventTenantProvisioningOperationId is { } existing && existing != normalized)
        {
            throw new InvalidOperationException("The Event tenant operation identity cannot be replaced.");
        }

        UtcTime.RequireNotBefore(recordedAt, UpdatedAt, nameof(recordedAt));
        EventTenantProvisioningOperationId = normalized;
        UpdatedAt = recordedAt;
    }

    public void CompleteWithManagedInstance(Guid managedInstanceId, DateTimeOffset completedAt)
    {
        EnsureFulfillmentMode(ClientFulfillmentMode.DedicatedInstance);
        var validatedInstanceId = DomainIdentity.RequireVersion7(managedInstanceId, nameof(managedInstanceId));
        Complete(completedAt, ClientOnboardingOrderState.WaitingForEventRegistration);
        ResultManagedInstanceId = validatedInstanceId;
    }

    public void CompleteWithTenantBinding(Guid managedTenantBindingId, DateTimeOffset completedAt)
    {
        EnsureFulfillmentMode(ClientFulfillmentMode.TenantInExistingInstance);
        var validatedBindingId = DomainIdentity.RequireVersion7(
            managedTenantBindingId,
            nameof(managedTenantBindingId));
        Complete(completedAt, ClientOnboardingOrderState.WaitingForTenantProvisioning);
        ResultManagedTenantBindingId = validatedBindingId;
    }

    public void Fail(DateTimeOffset failedAt)
    {
        EnsureNotTerminal();
        MoveTo(ClientOnboardingOrderState.Failed, failedAt);
        FailedAt = failedAt;
    }

    public void Cancel(DateTimeOffset cancelledAt)
    {
        EnsureNotTerminal();
        MoveTo(ClientOnboardingOrderState.Cancelled, cancelledAt);
        CancelledAt = cancelledAt;
    }

    public void AppendEvent(
        Guid eventId,
        ClientOnboardingOrderEventKind kind,
        string actorId,
        string correlationId,
        Guid? operationId,
        string? code,
        DateTimeOffset occurredAt)
    {
        UtcTime.RequireNotBefore(occurredAt, CreatedAt, nameof(occurredAt));
        if (_events.Count >= MaximumEvents)
        {
            EvictOldestEvent();
        }

        if (_events.Count > 0)
        {
            UtcTime.RequireNotBefore(occurredAt, _events[^1].OccurredAt, nameof(occurredAt));
        }

        _events.Add(new ClientOnboardingOrderEvent(
            eventId,
            kind,
            State,
            actorId,
            correlationId,
            operationId,
            code,
            occurredAt));
    }

    private void EvictOldestEvent()
    {
        var index = _events.FindIndex(orderEvent =>
            orderEvent.Kind != ClientOnboardingOrderEventKind.Created
            && orderEvent.Kind is not (
                ClientOnboardingOrderEventKind.Completed
                or ClientOnboardingOrderEventKind.Cancelled
                or ClientOnboardingOrderEventKind.Failed));
        if (index < 0)
        {
            index = _events.Count > 1 ? 1 : 0;
        }

        _events.RemoveAt(index);
    }

    private void Complete(DateTimeOffset completedAt, ClientOnboardingOrderState requiredState)
    {
        TransitionTo(ClientOnboardingOrderState.Completed, completedAt, requiredState);
        CompletedAt = completedAt;
    }

    private void TransitionTo(
        ClientOnboardingOrderState next,
        DateTimeOffset changedAt,
        params ClientOnboardingOrderState[] allowedStates)
    {
        if (!allowedStates.Contains(State))
        {
            throw new InvalidOperationException($"Cannot move onboarding order from {State} to {next}.");
        }

        MoveTo(next, changedAt);
    }

    private void MoveTo(ClientOnboardingOrderState next, DateTimeOffset changedAt)
    {
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));
        State = next;
        UpdatedAt = changedAt;
    }

    private void EnsureFulfillmentMode(ClientFulfillmentMode required)
    {
        if (FulfillmentMode != required)
        {
            throw new InvalidOperationException($"This result requires {required} fulfillment.");
        }
    }

    private void EnsureNotTerminal()
    {
        if (State is ClientOnboardingOrderState.Completed
            or ClientOnboardingOrderState.Failed
            or ClientOnboardingOrderState.Cancelled)
        {
            throw new InvalidOperationException("The onboarding order is already terminal.");
        }
    }

}

public enum ManagedTenantBindingStatus
{
    Active,
    Unavailable,
    Revoked
}

public sealed class ManagedTenantBinding
{
    private ManagedTenantBinding()
    {
        TenantSlug = null!;
    }

    private ManagedTenantBinding(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        Guid eventTenantId,
        string tenantSlug,
        Guid provisioningOperationId,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        EventTenantId = DomainIdentity.RequireVersion7(eventTenantId, nameof(eventTenantId));
        TenantSlug = DomainGuard.Required(tenantSlug, 100, nameof(tenantSlug));
        ProvisioningOperationId = DomainIdentity.RequireVersion7(
            provisioningOperationId,
            nameof(provisioningOperationId));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        LastObservedAt = CreatedAt;
        Status = ManagedTenantBindingStatus.Active;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Guid ManagedEventInstanceId { get; }
    public Guid EventTenantId { get; }
    public string TenantSlug { get; }
    public Guid ProvisioningOperationId { get; }
    public ManagedTenantBindingStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset LastObservedAt { get; private set; }

    public static ManagedTenantBinding Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        Guid eventTenantId,
        string tenantSlug,
        Guid provisioningOperationId,
        DateTimeOffset createdAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            managedEventInstanceId,
            eventTenantId,
            tenantSlug,
            provisioningOperationId,
            createdAt);

    public void RecordObservation(ManagedTenantBindingStatus status, DateTimeOffset observedAt)
    {
        if (!Enum.IsDefined(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }

        if (Status == ManagedTenantBindingStatus.Revoked || status == ManagedTenantBindingStatus.Revoked)
        {
            throw new InvalidOperationException("Revocation is an explicit terminal transition.");
        }

        UtcTime.RequireNotBefore(observedAt, LastObservedAt, nameof(observedAt));
        Status = status;
        LastObservedAt = observedAt;
    }

    public void Revoke(DateTimeOffset revokedAt)
    {
        if (Status == ManagedTenantBindingStatus.Revoked)
        {
            throw new InvalidOperationException("The tenant binding is already revoked.");
        }

        UtcTime.RequireNotBefore(revokedAt, LastObservedAt, nameof(revokedAt));
        Status = ManagedTenantBindingStatus.Revoked;
        LastObservedAt = revokedAt;
    }
}

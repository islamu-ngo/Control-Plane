// ABOUTME: Records immutable lifecycle evidence appended by one client onboarding order.
// ABOUTME: Captures the order-state snapshot, actor, correlation, operation, and bounded result code.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Onboarding;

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

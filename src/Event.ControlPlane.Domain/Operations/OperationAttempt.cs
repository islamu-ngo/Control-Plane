// ABOUTME: Models one ordered lease-owned execution attempt within a provisioning operation.
// ABOUTME: Preserves bounded redacted failure evidence and irreversible completion state.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Operations;

public enum OperationAttemptStatus
{
    Running,
    Succeeded,
    Failed,
    Abandoned
}

public sealed class OperationAttempt
{
    internal OperationAttempt(
        Guid id,
        int number,
        string step,
        string leaseOwner,
        DateTimeOffset startedAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        if (number <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(number));
        }

        Number = number;
        Step = DomainGuard.Required(step, 100, nameof(step));
        LeaseOwner = DomainGuard.Required(leaseOwner, 200, nameof(leaseOwner));
        StartedAt = UtcTime.Require(startedAt, nameof(startedAt));
        Status = OperationAttemptStatus.Running;
    }

    public Guid Id { get; }
    public int Number { get; }
    public string Step { get; }
    public string LeaseOwner { get; }
    public OperationAttemptStatus Status { get; private set; }
    public DateTimeOffset StartedAt { get; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public string? ErrorCode { get; private set; }
    public string? RedactedError { get; private set; }
    public string? ExternalCorrelationReference { get; private set; }

    internal void Succeed(string? externalCorrelationReference, DateTimeOffset completedAt)
    {
        EnsureRunning(completedAt);
        ExternalCorrelationReference = DomainGuard.Optional(
            externalCorrelationReference,
            200,
            nameof(externalCorrelationReference));
        Status = OperationAttemptStatus.Succeeded;
        CompletedAt = completedAt;
    }

    internal void Fail(
        string errorCode,
        string? redactedError,
        string? externalCorrelationReference,
        DateTimeOffset completedAt)
    {
        EnsureRunning(completedAt);
        ErrorCode = DomainGuard.Required(errorCode, 100, nameof(errorCode));
        RedactedError = DomainGuard.Optional(redactedError, 500, nameof(redactedError));
        ExternalCorrelationReference = DomainGuard.Optional(
            externalCorrelationReference,
            200,
            nameof(externalCorrelationReference));
        Status = OperationAttemptStatus.Failed;
        CompletedAt = completedAt;
    }

    internal void Abandon(DateTimeOffset abandonedAt)
    {
        EnsureRunning(abandonedAt);
        ErrorCode = "lease_expired";
        Status = OperationAttemptStatus.Abandoned;
        CompletedAt = abandonedAt;
    }

    private void EnsureRunning(DateTimeOffset completedAt)
    {
        UtcTime.RequireNotBefore(completedAt, StartedAt, nameof(completedAt));
        if (Status != OperationAttemptStatus.Running)
        {
            throw new InvalidOperationException("The attempt is already complete.");
        }
    }
}

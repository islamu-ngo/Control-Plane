// ABOUTME: Models restart-safe provisioning operations, exclusive leases, and ordered execution attempts.
// ABOUTME: Keeps terminal operation states immutable and records only bounded redacted execution evidence.

using System.Collections.ObjectModel;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Operations;

public enum ProvisioningOperationKind
{
    Provision,
    ClientOnboarding,
    Reconcile,
    Restart,
    Redeploy,
    Upgrade,
    Backup
}

public enum ProvisioningOperationStatus
{
    Pending,
    Running,
    Succeeded,
    Failed,
    Cancelled
}

public enum OperationAttemptStatus
{
    Running,
    Succeeded,
    Failed,
    Abandoned
}

public enum OperationReconciliationStatus
{
    NotStarted,
    Pending,
    InSync,
    Drifted,
    Unobservable
}

public static class ProvisioningOperationSteps
{
    public const string Initialize = "initialize";
    public const string ReconcileProject = "project.reconcile";
    public const string ReconcileEnvironment = "environment.reconcile";
    public const string ReconcileEventStack = "event-stack.reconcile";
    public const string ConfigureEventStack = "event-stack.configure";
    public const string StartEventStack = "event-stack.start";
    public const string RestartEventStack = "event-stack.restart";
    public const string RedeployEventStack = "event-stack.redeploy";
    public const string ReconcileObservedState = "state.reconcile";
    public const string DispatchClientOnboarding = "client-onboarding.dispatch";
    public const string PrepareDedicatedRegistration = "dedicated.registration.prepare";
    public const string WaitForDedicatedProvisioning = "dedicated.provision.wait";
    public const string WaitForDedicatedRegistration = "dedicated.registration.wait";
    public const string VerifyDedicatedHealth = "dedicated.health.verify";
    public const string VerifyDedicatedPostflight = "dedicated.postflight.verify";
    public const string RevalidateTenantPreflight = "tenant.preflight.revalidate";
    public const string ScheduleTenantProvisioning = "tenant.provision.schedule";
    public const string WaitForTenantProvisioning = "tenant.provision.wait";
    public const string Completed = "completed";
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

public sealed class ProvisioningOperation
{
    public const int MaximumAttempts = 10;
    public static readonly TimeSpan MaximumLeaseDuration = TimeSpan.FromMinutes(15);

    private readonly List<OperationAttempt> _attempts = [];
    private readonly ReadOnlyCollection<OperationAttempt> _readOnlyAttempts;

    private ProvisioningOperation(
        Guid id,
        Guid? deploymentId,
        Guid? managedEventInstanceId,
        Guid? clientOnboardingOrderId,
        ProvisioningOperationKind kind,
        long desiredStateVersion,
        DateTimeOffset createdAt,
        long? approvedRevision = null,
        string? specificationHash = null,
        string? desiredStateHash = null,
        Guid? idempotencyRecordId = null,
        string? correlationId = null,
        string currentStep = ProvisioningOperationSteps.Initialize)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        if ((deploymentId.HasValue ? 1 : 0)
            + (managedEventInstanceId.HasValue ? 1 : 0)
            + (clientOnboardingOrderId.HasValue ? 1 : 0) != 1)
        {
            throw new ArgumentException(
                "An operation must target exactly one deployment, managed instance, or onboarding order.");
        }

        if ((kind == ProvisioningOperationKind.ClientOnboarding) != clientOnboardingOrderId.HasValue)
        {
            throw new ArgumentException(
                "Only a client-onboarding operation may target an onboarding order.");
        }

        DeploymentId = deploymentId is null
            ? null
            : DomainIdentity.RequireVersion7(deploymentId.Value, nameof(deploymentId));
        ManagedEventInstanceId = managedEventInstanceId is null
            ? null
            : DomainIdentity.RequireVersion7(
                managedEventInstanceId.Value,
                nameof(managedEventInstanceId));
        ClientOnboardingOrderId = clientOnboardingOrderId is null
            ? null
            : DomainIdentity.RequireVersion7(
                clientOnboardingOrderId.Value,
                nameof(clientOnboardingOrderId));
        if (desiredStateVersion <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(desiredStateVersion));
        }

        Kind = kind;
        DesiredStateVersion = desiredStateVersion;
        ApprovedRevision = approvedRevision;
        SpecificationHash = RequireOptionalSha256(specificationHash, nameof(specificationHash));
        DesiredStateHash = RequireOptionalSha256(desiredStateHash, nameof(desiredStateHash));
        IdempotencyRecordId = idempotencyRecordId is null
            ? null
            : DomainIdentity.RequireVersion7(idempotencyRecordId.Value, nameof(idempotencyRecordId));
        CorrelationId = DomainGuard.Optional(correlationId, 200, nameof(correlationId));
        CurrentStep = DomainGuard.Required(currentStep, 100, nameof(currentStep));
        OperationSchemaVersion = 1;
        ReconciliationStatus = OperationReconciliationStatus.NotStarted;
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
        Status = ProvisioningOperationStatus.Pending;
        _readOnlyAttempts = _attempts.AsReadOnly();
    }

    public Guid Id { get; }
    public Guid? DeploymentId { get; }
    public Guid? ManagedEventInstanceId { get; }
    public Guid? ClientOnboardingOrderId { get; }
    public ProvisioningOperationKind Kind { get; }
    public int OperationSchemaVersion { get; }
    public long DesiredStateVersion { get; }
    public long? ApprovedRevision { get; }
    public string? SpecificationHash { get; }
    public string? DesiredStateHash { get; }
    public Guid? IdempotencyRecordId { get; }
    public string? CorrelationId { get; }
    public long? ObservedStateVersion { get; private set; }
    public string? ObservedStateHash { get; private set; }
    public string CurrentStep { get; private set; }
    public ProvisioningOperationStatus Status { get; private set; }
    public OperationReconciliationStatus ReconciliationStatus { get; private set; }
    public string? LeaseOwner { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }
    public DateTimeOffset? HeartbeatAt { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public DateTimeOffset? CancellationRequestedAt { get; private set; }
    public string? TerminalErrorCode { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<OperationAttempt> Attempts => _readOnlyAttempts;

    public static ProvisioningOperation Create(
        Guid id,
        Guid deploymentId,
        ProvisioningOperationKind kind,
        long desiredStateVersion,
        DateTimeOffset createdAt) =>
        new(id, deploymentId, null, null, kind, desiredStateVersion, createdAt);

    public static ProvisioningOperation CreateProvision(
        Guid id,
        Guid deploymentId,
        long desiredStateVersion,
        long approvedRevision,
        string specificationHash,
        string desiredStateHash,
        Guid idempotencyRecordId,
        string correlationId,
        DateTimeOffset createdAt)
    {
        if (approvedRevision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(approvedRevision));
        }

        return new ProvisioningOperation(
            id,
            deploymentId,
            null,
            null,
            ProvisioningOperationKind.Provision,
            desiredStateVersion,
            createdAt,
            approvedRevision,
            RequireSha256(specificationHash, nameof(specificationHash)),
            RequireSha256(desiredStateHash, nameof(desiredStateHash)),
            idempotencyRecordId,
            correlationId,
            ProvisioningOperationSteps.ReconcileProject);
    }

    public static ProvisioningOperation CreateManagedInstanceRedeploy(
        Guid id,
        Guid managedEventInstanceId,
        Guid idempotencyRecordId,
        string correlationId,
        DateTimeOffset createdAt) =>
        new(
            id,
            null,
            managedEventInstanceId,
            null,
            ProvisioningOperationKind.Redeploy,
            desiredStateVersion: 1,
            createdAt,
            idempotencyRecordId: idempotencyRecordId,
            correlationId: correlationId,
            currentStep: ProvisioningOperationSteps.RedeployEventStack);

    public static ProvisioningOperation CreateManagedInstanceRestart(
        Guid id,
        Guid managedEventInstanceId,
        Guid idempotencyRecordId,
        string correlationId,
        DateTimeOffset createdAt) =>
        new(
            id,
            null,
            managedEventInstanceId,
            null,
            ProvisioningOperationKind.Restart,
            desiredStateVersion: 1,
            createdAt,
            idempotencyRecordId: idempotencyRecordId,
            correlationId: correlationId,
            currentStep: ProvisioningOperationSteps.RestartEventStack);

    public static ProvisioningOperation CreateClientOnboarding(
        Guid id,
        Guid clientOnboardingOrderId,
        Guid idempotencyRecordId,
        string correlationId,
        DateTimeOffset createdAt) =>
        new(
            id,
            null,
            null,
            clientOnboardingOrderId,
            ProvisioningOperationKind.ClientOnboarding,
            desiredStateVersion: 1,
            createdAt,
            idempotencyRecordId: idempotencyRecordId,
            correlationId: correlationId,
            currentStep: ProvisioningOperationSteps.DispatchClientOnboarding);

    public static ProvisioningOperation CreateDedicatedOnboarding(
        Guid id,
        Guid clientOnboardingOrderId,
        long approvedDeploymentRevision,
        string specificationHash,
        string deploymentPreviewHash,
        Guid idempotencyRecordId,
        string correlationId,
        DateTimeOffset createdAt)
    {
        if (approvedDeploymentRevision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(approvedDeploymentRevision));
        }

        return new(
            id,
            null,
            null,
            clientOnboardingOrderId,
            ProvisioningOperationKind.ClientOnboarding,
            desiredStateVersion: 1,
            createdAt,
            approvedRevision: approvedDeploymentRevision,
            specificationHash: RequireSha256(specificationHash, nameof(specificationHash)),
            desiredStateHash: RequireSha256(deploymentPreviewHash, nameof(deploymentPreviewHash)),
            idempotencyRecordId: idempotencyRecordId,
            correlationId: correlationId,
            currentStep: ProvisioningOperationSteps.DispatchClientOnboarding);
    }

    public static ProvisioningOperation CreateInternalProvision(
        Guid id,
        Guid deploymentId,
        long desiredStateVersion,
        long approvedRevision,
        string specificationHash,
        string desiredStateHash,
        string correlationId,
        DateTimeOffset createdAt)
    {
        if (approvedRevision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(approvedRevision));
        }

        return new(
            id,
            deploymentId,
            null,
            null,
            ProvisioningOperationKind.Provision,
            desiredStateVersion,
            createdAt,
            approvedRevision,
            RequireSha256(specificationHash, nameof(specificationHash)),
            RequireSha256(desiredStateHash, nameof(desiredStateHash)),
            idempotencyRecordId: null,
            correlationId,
            ProvisioningOperationSteps.ReconcileProject);
    }

    public static ProvisioningOperation CreateTenantOnboarding(
        Guid id,
        Guid clientOnboardingOrderId,
        long approvedProfileRevision,
        string requestHash,
        string previewHash,
        Guid idempotencyRecordId,
        string correlationId,
        DateTimeOffset createdAt)
    {
        if (approvedProfileRevision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(approvedProfileRevision));
        }

        return new(
            id,
            null,
            null,
            clientOnboardingOrderId,
            ProvisioningOperationKind.ClientOnboarding,
            desiredStateVersion: 1,
            createdAt,
            approvedRevision: approvedProfileRevision,
            specificationHash: RequireSha256(requestHash, nameof(requestHash)),
            desiredStateHash: RequireSha256(previewHash, nameof(previewHash)),
            idempotencyRecordId: idempotencyRecordId,
            correlationId: correlationId,
            currentStep: ProvisioningOperationSteps.RevalidateTenantPreflight);
    }

    public void AcquireLease(string leaseOwner, DateTimeOffset acquiredAt, TimeSpan duration)
    {
        EnsureNotTerminal();
        UtcTime.RequireNotBefore(acquiredAt, UpdatedAt, nameof(acquiredAt));
        if (duration <= TimeSpan.Zero || duration > MaximumLeaseDuration)
        {
            throw new ArgumentOutOfRangeException(nameof(duration));
        }

        if (LeaseExpiresAt > acquiredAt)
        {
            throw new InvalidOperationException("The operation already has an active lease.");
        }

        if (NextAttemptAt > acquiredAt)
        {
            throw new InvalidOperationException("The operation is not due for another attempt.");
        }

        CurrentAttempt()?.Abandon(acquiredAt);
        LeaseOwner = DomainGuard.Required(leaseOwner, 200, nameof(leaseOwner));
        LeaseExpiresAt = acquiredAt.Add(duration);
        HeartbeatAt = acquiredAt;
        NextAttemptAt = null;
        Status = ProvisioningOperationStatus.Running;
        UpdatedAt = acquiredAt;
    }

    public void RenewLease(string leaseOwner, DateTimeOffset renewedAt, TimeSpan duration)
    {
        EnsureLease(leaseOwner, renewedAt);
        if (duration <= TimeSpan.Zero || duration > MaximumLeaseDuration)
        {
            throw new ArgumentOutOfRangeException(nameof(duration));
        }

        LeaseExpiresAt = renewedAt.Add(duration);
        HeartbeatAt = renewedAt;
        UpdatedAt = renewedAt;
    }

    public void ReleaseLease(string leaseOwner, DateTimeOffset releasedAt)
    {
        EnsureLease(leaseOwner, releasedAt);
        CurrentAttempt()?.Abandon(releasedAt);
        Status = ProvisioningOperationStatus.Pending;
        ClearLease();
        UpdatedAt = releasedAt;
    }

    public OperationAttempt StartAttempt(
        Guid attemptId,
        string step,
        string leaseOwner,
        DateTimeOffset startedAt)
    {
        EnsureLease(leaseOwner, startedAt);
        if (_attempts.Count >= MaximumAttempts)
        {
            throw new InvalidOperationException("The operation has reached its attempt limit.");
        }

        if (CurrentAttempt() is not null)
        {
            throw new InvalidOperationException("An attempt is already running.");
        }

        var attempt = new OperationAttempt(attemptId, _attempts.Count + 1, step, leaseOwner, startedAt);
        if (!string.Equals(CurrentStep, attempt.Step, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The attempt must execute the operation's current typed step.");
        }

        _attempts.Add(attempt);
        UpdatedAt = startedAt;
        return attempt;
    }

    public void CompleteAttempt(
        Guid attemptId,
        string leaseOwner,
        bool succeeded,
        string? errorCode,
        string? redactedError,
        string? externalCorrelationReference,
        DateTimeOffset completedAt)
    {
        EnsureLease(leaseOwner, completedAt);
        var attempt = CurrentAttempt();
        if (attempt is null || attempt.Id != attemptId)
        {
            throw new InvalidOperationException("The attempt is not the active attempt.");
        }

        if (succeeded)
        {
            if (errorCode is not null || redactedError is not null)
            {
                throw new ArgumentException("A successful attempt cannot contain an error.", nameof(errorCode));
            }

            attempt.Succeed(externalCorrelationReference, completedAt);
        }
        else
        {
            attempt.Fail(
                DomainGuard.Required(errorCode, 100, nameof(errorCode)),
                redactedError,
                externalCorrelationReference,
                completedAt);
        }

        UpdatedAt = completedAt;
    }

    public void AdvanceStep(
        string leaseOwner,
        string completedStep,
        string nextStep,
        DateTimeOffset advancedAt)
    {
        EnsureLease(leaseOwner, advancedAt);
        if (CurrentAttempt() is not null)
        {
            throw new InvalidOperationException("The active attempt must be completed first.");
        }

        var normalizedCompletedStep = DomainGuard.Required(completedStep, 100, nameof(completedStep));
        var normalizedNextStep = DomainGuard.Required(nextStep, 100, nameof(nextStep));
        if (!string.Equals(CurrentStep, normalizedCompletedStep, StringComparison.Ordinal)
            || _attempts.LastOrDefault()?.Status != OperationAttemptStatus.Succeeded
            || !string.Equals(_attempts[^1].Step, normalizedCompletedStep, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Only a successfully completed current step can advance.");
        }

        CurrentStep = normalizedNextStep;
        ReconciliationStatus = normalizedNextStep == ProvisioningOperationSteps.ReconcileObservedState
            ? OperationReconciliationStatus.Pending
            : ReconciliationStatus;
        UpdatedAt = advancedAt;
    }

    public void ScheduleRetry(
        string leaseOwner,
        DateTimeOffset nextAttemptAt,
        DateTimeOffset scheduledAt)
    {
        EnsureLease(leaseOwner, scheduledAt);
        if (CurrentAttempt() is not null || _attempts.LastOrDefault()?.Status != OperationAttemptStatus.Failed)
        {
            throw new InvalidOperationException("A retry requires a completed failed attempt.");
        }

        UtcTime.RequireNotBefore(nextAttemptAt, scheduledAt, nameof(nextAttemptAt));
        if (_attempts.Count >= MaximumAttempts)
        {
            throw new InvalidOperationException("The operation has reached its attempt limit.");
        }

        Status = ProvisioningOperationStatus.Pending;
        NextAttemptAt = nextAttemptAt;
        ClearLease();
        UpdatedAt = scheduledAt;
    }

    public void DeferWithoutAttempt(
        string leaseOwner,
        DateTimeOffset nextAttemptAt,
        DateTimeOffset deferredAt)
    {
        EnsureLease(leaseOwner, deferredAt);
        if (CurrentAttempt() is not null)
        {
            throw new InvalidOperationException("An active attempt cannot be deferred.");
        }

        UtcTime.RequireNotBefore(nextAttemptAt, deferredAt, nameof(nextAttemptAt));
        Status = ProvisioningOperationStatus.Pending;
        NextAttemptAt = nextAttemptAt;
        ClearLease();
        UpdatedAt = deferredAt;
    }

    public void MarkSucceeded(string leaseOwner, long observedStateVersion, DateTimeOffset completedAt)
    {
        EnsureLease(leaseOwner, completedAt);
        if (CurrentAttempt() is not null)
        {
            throw new InvalidOperationException("The active attempt must be completed first.");
        }

        if (!_attempts.Any(attempt => attempt.Status == OperationAttemptStatus.Succeeded))
        {
            throw new InvalidOperationException("A successful operation requires execution evidence.");
        }

        if (observedStateVersion != DesiredStateVersion)
        {
            throw new ArgumentException("Observed state must match the desired state version.", nameof(observedStateVersion));
        }

        ObservedStateVersion = observedStateVersion;
        ObservedStateHash = DesiredStateHash;
        ReconciliationStatus = DesiredStateHash is null
            ? OperationReconciliationStatus.Unobservable
            : OperationReconciliationStatus.InSync;
        CurrentStep = ProvisioningOperationSteps.Completed;
        Status = ProvisioningOperationStatus.Succeeded;
        ClearLease();
        CompletedAt = completedAt;
        UpdatedAt = completedAt;
    }

    public void MarkSucceeded(
        string leaseOwner,
        long observedStateVersion,
        string observedStateHash,
        DateTimeOffset completedAt)
    {
        var normalizedObservedHash = RequireSha256(observedStateHash, nameof(observedStateHash));
        if (!string.Equals(DesiredStateHash, normalizedObservedHash, StringComparison.Ordinal))
        {
            throw new ArgumentException("Observed state must match the desired state hash.", nameof(observedStateHash));
        }

        MarkSucceeded(leaseOwner, observedStateVersion, completedAt);
        ObservedStateHash = normalizedObservedHash;
        ReconciliationStatus = OperationReconciliationStatus.InSync;
    }

    public void MarkReconciledSucceeded(
        string leaseOwner,
        long observedStateVersion,
        DateTimeOffset completedAt)
    {
        MarkSucceeded(leaseOwner, observedStateVersion, completedAt);
        ReconciliationStatus = OperationReconciliationStatus.InSync;
    }

    public void MarkFailed(string leaseOwner, string errorCode, DateTimeOffset completedAt)
    {
        EnsureLease(leaseOwner, completedAt);
        if (CurrentAttempt() is not null)
        {
            throw new InvalidOperationException("The active attempt must be completed first.");
        }

        TerminalErrorCode = DomainGuard.Required(errorCode, 100, nameof(errorCode));
        Status = ProvisioningOperationStatus.Failed;
        ClearLease();
        CompletedAt = completedAt;
        UpdatedAt = completedAt;
    }

    public void MarkDrifted(string leaseOwner, string errorCode, DateTimeOffset completedAt)
    {
        MarkFailed(leaseOwner, errorCode, completedAt);
        ReconciliationStatus = OperationReconciliationStatus.Drifted;
    }

    public void RequestCancellation(DateTimeOffset requestedAt)
    {
        EnsureNotTerminal();
        UtcTime.RequireNotBefore(requestedAt, UpdatedAt, nameof(requestedAt));
        CancellationRequestedAt ??= requestedAt;
        UpdatedAt = requestedAt;
    }

    public void AcknowledgeCancellation(string leaseOwner, DateTimeOffset cancelledAt)
    {
        EnsureLease(leaseOwner, cancelledAt);
        if (CancellationRequestedAt is null)
        {
            throw new InvalidOperationException("Cancellation has not been requested.");
        }

        CurrentAttempt()?.Abandon(cancelledAt);
        Status = ProvisioningOperationStatus.Cancelled;
        ClearLease();
        CompletedAt = cancelledAt;
        UpdatedAt = cancelledAt;
    }

    public void Cancel(DateTimeOffset cancelledAt)
    {
        EnsureNotTerminal();
        UtcTime.RequireNotBefore(cancelledAt, UpdatedAt, nameof(cancelledAt));
        CurrentAttempt()?.Abandon(cancelledAt);
        Status = ProvisioningOperationStatus.Cancelled;
        ClearLease();
        CompletedAt = cancelledAt;
        UpdatedAt = cancelledAt;
    }

    private void EnsureLease(string leaseOwner, DateTimeOffset at)
    {
        EnsureNotTerminal();
        UtcTime.RequireNotBefore(at, UpdatedAt, nameof(at));
        var normalizedOwner = DomainGuard.Required(leaseOwner, 200, nameof(leaseOwner));
        if (LeaseOwner != normalizedOwner || LeaseExpiresAt is null || LeaseExpiresAt <= at)
        {
            throw new InvalidOperationException("The operation lease is absent, expired, or belongs to another worker.");
        }
    }

    private void EnsureNotTerminal()
    {
        if (Status is ProvisioningOperationStatus.Succeeded
            or ProvisioningOperationStatus.Failed
            or ProvisioningOperationStatus.Cancelled)
        {
            throw new InvalidOperationException("A terminal operation cannot be changed.");
        }
    }

    private OperationAttempt? CurrentAttempt() =>
        _attempts.LastOrDefault(attempt => attempt.Status == OperationAttemptStatus.Running);

    private void ClearLease()
    {
        LeaseOwner = null;
        LeaseExpiresAt = null;
    }

    private static string? RequireOptionalSha256(string? value, string parameterName) =>
        value is null ? null : RequireSha256(value, parameterName);

    private static string RequireSha256(string value, string parameterName)
    {
        var normalized = DomainGuard.Required(value, 64, parameterName);
        if (normalized.Length != 64
            || normalized.Any(character =>
                !(char.IsAsciiDigit(character) || character is >= 'a' and <= 'f')))
        {
            throw new ArgumentException("A lowercase SHA-256 hash is required.", parameterName);
        }

        return normalized;
    }
}

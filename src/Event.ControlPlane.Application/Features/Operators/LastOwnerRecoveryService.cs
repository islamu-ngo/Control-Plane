// ABOUTME: Restores Owner authority only through an offline maintenance transaction.
// ABOUTME: Preserves closed initialization and appends secret-free immutable decision evidence.

using System.Globalization;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;

namespace Event.ControlPlane.Application.Features.Operators;

public enum LastOwnerRecoveryStatus
{
    Recovered,
    InitializationOpen,
    ActiveOwnerPresent,
    OperatorNotFound,
    RevisionMismatch
}

public sealed record RecoverLastOwnerRequest(
    Guid OperatorAccountId,
    long ExpectedRevision,
    string ActorId,
    string CorrelationId);

public sealed record LastOwnerRecoveryResult(LastOwnerRecoveryStatus Status, long? ResultingRevision = null);

public sealed class LastOwnerRecoveryService(
    IOperatorAccountRepository operatorAccounts,
    IControlPlaneInitializationRepository initialization,
    IAuditWriter auditWriter,
    IUnitOfWork unitOfWork,
    IClock clock,
    IUuidGenerator uuidGenerator)
{
    public Task<LastOwnerRecoveryResult> RecoverAsync(
        RecoverLastOwnerRequest request,
        CancellationToken cancellationToken)
    {
        Validate(request);
        return unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var state = await initialization.GetForUpdateAsync(transactionCancellationToken);
                if (!state.IsClosed)
                {
                    return await DenyAsync(
                        request,
                        LastOwnerRecoveryStatus.InitializationOpen,
                        null,
                        transactionCancellationToken);
                }

                if (await operatorAccounts.HasActiveOwnerAsync(transactionCancellationToken))
                {
                    return await DenyAsync(
                        request,
                        LastOwnerRecoveryStatus.ActiveOwnerPresent,
                        null,
                        transactionCancellationToken);
                }

                var target = await operatorAccounts.GetByIdAsync(
                    request.OperatorAccountId,
                    transactionCancellationToken);
                if (target is null)
                {
                    return await DenyAsync(
                        request,
                        LastOwnerRecoveryStatus.OperatorNotFound,
                        null,
                        transactionCancellationToken);
                }

                if (target.Revision != request.ExpectedRevision)
                {
                    return await DenyAsync(
                        request,
                        LastOwnerRecoveryStatus.RevisionMismatch,
                        target,
                        transactionCancellationToken);
                }

                var previousStatus = target.Status;
                var previousRevision = target.Revision;
                RestoreOwner(target, clock.UtcNow);
                await AppendEvidenceAsync(
                    request,
                    LastOwnerRecoveryStatus.Recovered,
                    AuditOutcome.Succeeded,
                    target,
                    previousStatus,
                    previousRevision,
                    transactionCancellationToken);
                return new LastOwnerRecoveryResult(LastOwnerRecoveryStatus.Recovered, target.Revision);
            },
            cancellationToken);
    }

    private async Task<LastOwnerRecoveryResult> DenyAsync(
        RecoverLastOwnerRequest request,
        LastOwnerRecoveryStatus status,
        OperatorAccount? target,
        CancellationToken cancellationToken)
    {
        await AppendEvidenceAsync(
            request,
            status,
            AuditOutcome.Denied,
            target,
            target?.Status,
            target?.Revision,
            cancellationToken);
        return new LastOwnerRecoveryResult(status, target?.Revision);
    }

    private Task AppendEvidenceAsync(
        RecoverLastOwnerRequest request,
        LastOwnerRecoveryStatus status,
        AuditOutcome outcome,
        OperatorAccount? target,
        OperatorAccountStatus? previousStatus,
        long? previousRevision,
        CancellationToken cancellationToken)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["expectedRevision"] = request.ExpectedRevision.ToString(CultureInfo.InvariantCulture),
            ["result"] = status.ToString()
        };
        if (previousStatus is { } statusBefore)
        {
            metadata["previousStatus"] = statusBefore.ToString();
        }

        if (previousRevision is { } revisionBefore)
        {
            metadata["previousRevision"] = revisionBefore.ToString(CultureInfo.InvariantCulture);
        }

        if (target is not null)
        {
            metadata["resultingStatus"] = target.Status.ToString();
            metadata["resultingRevision"] = target.Revision.ToString(CultureInfo.InvariantCulture);
        }

        return auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Service,
                request.ActorId,
                "operator.last-owner-recovery",
                "operator-account",
                request.OperatorAccountId.ToString("D"),
                outcome,
                request.CorrelationId,
                metadata,
                clock.UtcNow),
            cancellationToken);
    }

    private static void RestoreOwner(OperatorAccount target, DateTimeOffset changedAt)
    {
        if (target.Status == OperatorAccountStatus.Pending)
        {
            target.Activate([OperatorRole.Owner], changedAt);
            return;
        }

        if (target.Status == OperatorAccountStatus.Disabled)
        {
            target.Enable(changedAt);
        }

        if (target.RoleAssignments.All(assignment => assignment.Role != OperatorRole.Owner))
        {
            target.GrantRole(OperatorRole.Owner, changedAt);
        }
    }

    private static void Validate(RecoverLastOwnerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.OperatorAccountId.Version != 7)
        {
            throw new ArgumentException("A UUIDv7 operator account ID is required.", nameof(request));
        }

        if (request.ExpectedRevision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.ActorId) || request.ActorId.Length > 200)
        {
            throw new ArgumentException("A bounded maintenance actor is required.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.CorrelationId) || request.CorrelationId.Length > 200)
        {
            throw new ArgumentException("A bounded correlation ID is required.", nameof(request));
        }
    }
}

// ABOUTME: Enrolls coarse-admitted human subjects and builds DB-backed authorization profiles.
// ABOUTME: Exposes active application roles and subject-bound support context without entities or claims.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.Authorization;

public sealed class CurrentActorEnricher(
    IOperatorAccountRepository operatorAccounts,
    ISupportGrantRepository supportGrants,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock) : ICurrentActorEnricher
{
    public async Task<CurrentActorProfile> EnrichHumanAsync(
        string subject,
        Guid? requestedSupportGrantId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        if (subject.Length > 200)
        {
            throw new ArgumentOutOfRangeException(nameof(subject));
        }

        var account = await operatorAccounts.GetByKeycloakSubjectAsync(subject, cancellationToken)
            ?? await EnrollPendingAsync(subject, cancellationToken);
        if (!account.IsActive)
        {
            return Profile(account, new HashSet<string>(StringComparer.Ordinal), null, null);
        }

        var roles = new HashSet<string>(
            account.RoleAssignments.Select(assignment => assignment.Role.ToString()),
            StringComparer.Ordinal);
        if (requestedSupportGrantId is not { Version: 7 }
            || !account.HasRole(OperatorRole.SupportEngineer))
        {
            return Profile(account, roles, null, null);
        }

        var grant = await supportGrants.GetByIdNoTrackingAsync(
            requestedSupportGrantId.Value,
            cancellationToken);
        return grant is not null
            && grant.ActorId.Equals(subject, StringComparison.Ordinal)
            && grant.IsActiveAt(clock.UtcNow)
                ? Profile(account, roles, grant.PartnerAccountId, grant.Id)
                : Profile(account, roles, null, null);
    }

    private Task<OperatorAccount> EnrollPendingAsync(
        string subject,
        CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                await operatorAccounts.AcquireSubjectLockAsync(subject, transactionCancellationToken);
                var existing = await operatorAccounts.GetByKeycloakSubjectAsync(
                    subject,
                    transactionCancellationToken);
                if (existing is not null)
                {
                    return existing;
                }

                var pending = OperatorAccount.EnrollPending(uuidGenerator.New(), subject, clock.UtcNow);
                await operatorAccounts.AddAsync(pending, transactionCancellationToken);
                return pending;
            },
            cancellationToken);

    private static CurrentActorProfile Profile(
        OperatorAccount account,
        IReadOnlySet<string> roles,
        Guid? partnerAccountId,
        Guid? supportGrantId) =>
        new(account.Id, account.Status, roles, partnerAccountId, supportGrantId);
}

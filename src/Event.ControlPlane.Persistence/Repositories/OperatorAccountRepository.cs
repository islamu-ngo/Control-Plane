// ABOUTME: Implements the IOperatorAccountRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class OperatorAccountRepository(ControlPlaneDbContext dbContext) :
    IOperatorAccountRepository
{
    async Task IOperatorAccountRepository.AcquireSubjectLockAsync(
        string keycloakSubject,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Operator subject locks require an active database transaction.");
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({keycloakSubject}, {0x43504F5045524154L}))",
            cancellationToken);
    }

    Task<OperatorAccount?> IOperatorAccountRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.OperatorAccounts
            .Include(entity => entity.RoleAssignments)
            .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    Task<OperatorAccount?> IOperatorAccountRepository.GetByKeycloakSubjectAsync(
        string keycloakSubject,
        CancellationToken cancellationToken) =>
        dbContext.OperatorAccounts
            .AsNoTracking()
            .Include(entity => entity.RoleAssignments)
            .SingleOrDefaultAsync(
                entity => entity.KeycloakSubject == keycloakSubject,
                cancellationToken);

    Task<bool> IOperatorAccountRepository.HasActiveOwnerAsync(CancellationToken cancellationToken) =>
        dbContext.OperatorAccounts
            .AsNoTracking()
            .AnyAsync(
                entity => entity.Status == OperatorAccountStatus.Active
                    && entity.RoleAssignments.Any(assignment => assignment.Role == OperatorRole.Owner),
                cancellationToken);

    Task<bool> IOperatorAccountRepository.HasActiveOwnerOtherThanAsync(
        Guid operatorAccountId,
        CancellationToken cancellationToken) =>
        dbContext.OperatorAccounts
            .AsNoTracking()
            .AnyAsync(
                entity => entity.Id != operatorAccountId
                    && entity.Status == OperatorAccountStatus.Active
                    && entity.RoleAssignments.Any(assignment => assignment.Role == OperatorRole.Owner),
                cancellationToken);

    Task<PaginatedResult<OperatorAccount>> IOperatorAccountRepository.ListAsync(
        IQuerySpecification<OperatorAccount> specification,
        CancellationToken cancellationToken) =>
        dbContext.OperatorAccounts
            .AsNoTracking()
            .Include(entity => entity.RoleAssignments)
            .ToPageAsync(specification, cancellationToken);

    async Task IOperatorAccountRepository.AddAsync(
        OperatorAccount operatorAccount,
        CancellationToken cancellationToken) =>
        await dbContext.OperatorAccounts.AddAsync(operatorAccount, cancellationToken);

}

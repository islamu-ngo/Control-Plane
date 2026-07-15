// ABOUTME: Defines the operator-account persistence port for the Control Plane Application layer.
// ABOUTME: Keeps OperatorAccount entity access and query composition behind a repository boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.Persistence;

public interface IOperatorAccountRepository
{
    Task AcquireSubjectLockAsync(string keycloakSubject, CancellationToken cancellationToken);
    Task<OperatorAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<OperatorAccount?> GetByKeycloakSubjectAsync(
        string keycloakSubject,
        CancellationToken cancellationToken);
    Task<bool> HasActiveOwnerAsync(CancellationToken cancellationToken);
    Task<bool> HasActiveOwnerOtherThanAsync(Guid operatorAccountId, CancellationToken cancellationToken);
    Task<PaginatedResult<OperatorAccount>> ListAsync(
        IQuerySpecification<OperatorAccount> specification,
        CancellationToken cancellationToken);
    Task AddAsync(OperatorAccount operatorAccount, CancellationToken cancellationToken);
}

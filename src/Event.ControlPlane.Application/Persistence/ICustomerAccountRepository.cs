// ABOUTME: Defines the customer-account persistence port for the Control Plane Application layer.
// ABOUTME: Keeps CustomerAccount entity access and query composition behind a repository boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.Persistence;

public interface ICustomerAccountRepository
{
    Task<int> CountActiveAsync(Guid partnerAccountId, CancellationToken cancellationToken);
    Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<CustomerAccount?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<CustomerAccount?> GetByExternalReferenceAsync(
        Guid partnerAccountId,
        string externalReference,
        CancellationToken cancellationToken) =>
        Task.FromResult<CustomerAccount?>(null);
    Task<PaginatedResult<CustomerAccount>> ListAsync(
        IQuerySpecification<CustomerAccount> specification,
        CancellationToken cancellationToken);
    Task AddAsync(CustomerAccount customerAccount, CancellationToken cancellationToken);
    async Task<bool> TryAddAsync(
        CustomerAccount customerAccount,
        CancellationToken cancellationToken)
    {
        await AddAsync(customerAccount, cancellationToken);
        return true;
    }
}

// ABOUTME: Defines the customer provisioning-profile revision persistence port.
// ABOUTME: Keeps onboarding revision entities behind a capability-specific repository boundary.

using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Persistence;

public interface ICustomerProvisioningProfileRevisionRepository
{
    Task<int> CountByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken);
    async Task<CustomerProvisioningProfileRevision?> GetByIdAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid id,
        CancellationToken cancellationToken) =>
        (await ListAsync(partnerAccountId, customerAccountId, cancellationToken))
        .SingleOrDefault(revision => revision.Id == id);
    Task<CustomerProvisioningProfileRevision?> GetAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        long revision,
        CancellationToken cancellationToken);
    Task<CustomerProvisioningProfileRevision?> ReloadAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        long revision,
        CancellationToken cancellationToken) =>
        GetAsync(partnerAccountId, customerAccountId, revision, cancellationToken);
    Task<CustomerProvisioningProfileRevision?> GetLatestAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<CustomerProvisioningProfileRevision>> ListAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken);
    Task<bool> TryAddAsync(
        CustomerProvisioningProfileRevision revision,
        CancellationToken cancellationToken);
}

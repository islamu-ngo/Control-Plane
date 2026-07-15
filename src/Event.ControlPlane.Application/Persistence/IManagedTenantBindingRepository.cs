// ABOUTME: Defines the managed-tenant binding persistence port for the Application layer.
// ABOUTME: Keeps ManagedTenantBinding entity access behind a capability-specific repository boundary.

using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Persistence;

public interface IManagedTenantBindingRepository
{
    Task<ManagedTenantBinding?> GetAsync(
        Guid partnerAccountId,
        Guid bindingId,
        CancellationToken cancellationToken);
    Task<ManagedTenantBinding?> GetByProvisioningOperationAsync(
        Guid provisioningOperationId,
        CancellationToken cancellationToken);
    Task AddAsync(ManagedTenantBinding binding, CancellationToken cancellationToken);
}

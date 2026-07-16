// ABOUTME: Implements the IManagedTenantBindingRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Onboarding;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class ManagedTenantBindingRepository(ControlPlaneDbContext dbContext) :
    IManagedTenantBindingRepository
{
    Task<ManagedTenantBinding?> IManagedTenantBindingRepository.GetAsync(
        Guid partnerAccountId,
        Guid bindingId,
        CancellationToken cancellationToken) =>
        dbContext.ManagedTenantBindings.AsNoTracking().SingleOrDefaultAsync(
            entity => entity.Id == bindingId && entity.PartnerAccountId == partnerAccountId,
            cancellationToken);

    Task<ManagedTenantBinding?> IManagedTenantBindingRepository.GetByProvisioningOperationAsync(
        Guid provisioningOperationId,
        CancellationToken cancellationToken) =>
        dbContext.ManagedTenantBindings.SingleOrDefaultAsync(
            entity => entity.ProvisioningOperationId == provisioningOperationId,
            cancellationToken);

    public async Task AddAsync(
        ManagedTenantBinding binding,
        CancellationToken cancellationToken) =>
        await dbContext.ManagedTenantBindings.AddAsync(binding, cancellationToken);

}

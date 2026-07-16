// ABOUTME: Implements the IClientOnboardingTenantPreviewRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Onboarding;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class ClientOnboardingTenantPreviewRepository(ControlPlaneDbContext dbContext) :
    IClientOnboardingTenantPreviewRepository
{
    Task<ClientOnboardingTenantPreview?> IClientOnboardingTenantPreviewRepository.GetAsync(
        Guid partnerAccountId,
        Guid previewId,
        CancellationToken cancellationToken) =>
        dbContext.ClientOnboardingTenantPreviews
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.Id == previewId && entity.PartnerAccountId == partnerAccountId,
                cancellationToken);

    public async Task AddAsync(
        ClientOnboardingTenantPreview preview,
        CancellationToken cancellationToken) =>
        await dbContext.ClientOnboardingTenantPreviews.AddAsync(preview, cancellationToken);

}

// ABOUTME: Implements the IClientOnboardingDedicatedPreviewRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Onboarding;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class ClientOnboardingDedicatedPreviewRepository(ControlPlaneDbContext dbContext) :
    IClientOnboardingDedicatedPreviewRepository
{
    Task<ClientOnboardingDedicatedPreview?> IClientOnboardingDedicatedPreviewRepository.GetAsync(
        Guid partnerAccountId,
        Guid previewId,
        CancellationToken cancellationToken) =>
        dbContext.ClientOnboardingDedicatedPreviews
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.Id == previewId && entity.PartnerAccountId == partnerAccountId,
                cancellationToken);

    public async Task AddAsync(
        ClientOnboardingDedicatedPreview preview,
        CancellationToken cancellationToken) =>
        await dbContext.ClientOnboardingDedicatedPreviews.AddAsync(preview, cancellationToken);

}

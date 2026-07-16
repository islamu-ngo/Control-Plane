// ABOUTME: Implements the IPartnerWebhookApplicationRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class PartnerWebhookApplicationRepository(ControlPlaneDbContext dbContext) :
    IPartnerWebhookApplicationRepository
{
    public Task<PartnerWebhookApplication?> GetByPartnerAccountIdAsync(
        Guid partnerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.PartnerWebhookApplications.SingleOrDefaultAsync(
            application => application.PartnerAccountId == partnerAccountId,
            cancellationToken);

    public Task<PartnerWebhookApplication?> GetByProviderReferenceAsync(
        string providerApplicationReference,
        CancellationToken cancellationToken) =>
        dbContext.PartnerWebhookApplications.SingleOrDefaultAsync(
            application => application.ProviderApplicationReference == providerApplicationReference,
            cancellationToken);

    public async Task AddAsync(
        PartnerWebhookApplication application,
        CancellationToken cancellationToken) =>
        await dbContext.PartnerWebhookApplications.AddAsync(application, cancellationToken);

}

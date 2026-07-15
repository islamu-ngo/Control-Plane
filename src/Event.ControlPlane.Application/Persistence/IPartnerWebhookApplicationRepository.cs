// ABOUTME: Defines the partner webhook-application persistence port.
// ABOUTME: Keeps PartnerWebhookApplication entity access behind a repository boundary.

using Event.ControlPlane.Domain.Webhooks;

namespace Event.ControlPlane.Application.Persistence;

public interface IPartnerWebhookApplicationRepository
{
    Task<PartnerWebhookApplication?> GetByPartnerAccountIdAsync(
        Guid partnerAccountId,
        CancellationToken cancellationToken);

    Task<PartnerWebhookApplication?> GetByProviderReferenceAsync(
        string providerApplicationReference,
        CancellationToken cancellationToken);

    Task AddAsync(PartnerWebhookApplication application, CancellationToken cancellationToken);
}

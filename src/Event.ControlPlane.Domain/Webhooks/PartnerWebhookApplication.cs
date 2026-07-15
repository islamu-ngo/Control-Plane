// ABOUTME: Maps a partner account to one opaque external webhook application identity.
// ABOUTME: Excludes endpoint, signing-secret, credential, and provider-response ownership.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Webhooks;

public sealed class PartnerWebhookApplication
{
    public const int MaximumProviderReferenceLength = 200;

    private PartnerWebhookApplication()
    {
        ProviderApplicationReference = null!;
    }

    private PartnerWebhookApplication(
        Guid id,
        Guid partnerAccountId,
        string providerApplicationReference,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        ProviderApplicationReference = DomainGuard.Required(
            providerApplicationReference,
            MaximumProviderReferenceLength,
            nameof(providerApplicationReference));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public string ProviderApplicationReference { get; }
    public DateTimeOffset CreatedAt { get; }

    public static PartnerWebhookApplication Create(
        Guid id,
        Guid partnerAccountId,
        string providerApplicationReference,
        DateTimeOffset createdAt) =>
        new(id, partnerAccountId, providerApplicationReference, createdAt);
}

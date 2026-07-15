// ABOUTME: Defines the outbound webhook-publication persistence port.
// ABOUTME: Keeps publication entities, payloads, and claims behind a repository boundary.

using Event.ControlPlane.Domain.Webhooks;

namespace Event.ControlPlane.Application.Persistence;

public interface IOutboundWebhookPublicationRepository
{
    Task<OutboundWebhookPublication?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<OutboundWebhookPublication?> GetByIdempotencyKeyAsync(
        string ownerType,
        Guid ownerId,
        string idempotencyKey,
        CancellationToken cancellationToken);

    Task<byte[]?> GetCanonicalPayloadAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<OutboundWebhookPublication>> ListDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<OutboundWebhookPublication>> ListAmbiguousDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken);

    Task<OutboundWebhookPublication?> TryClaimAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset claimedAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken);

    Task AddAsync(
        OutboundWebhookPublication publication,
        ReadOnlyMemory<byte> canonicalPayload,
        CancellationToken cancellationToken);
}

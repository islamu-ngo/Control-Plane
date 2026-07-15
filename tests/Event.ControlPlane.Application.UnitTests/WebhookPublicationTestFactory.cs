// ABOUTME: Supplies an in-memory canonical publication repository for onboarding execution tests.
// ABOUTME: Exercises the sole webhook enqueue path without introducing a fake delivery engine.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Webhooks;

namespace Event.ControlPlane.Application.UnitTests;

internal static class WebhookPublicationTestFactory
{
    public static ControlPlaneWebhookPublicationEnqueuer CreateEnqueuer() =>
        new(new Repository());

    private sealed class Repository : IOutboundWebhookPublicationRepository
    {
        private readonly Dictionary<Guid, (OutboundWebhookPublication Publication, byte[] Payload)> _items = [];

        public Task<OutboundWebhookPublication?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<OutboundWebhookPublication?>(_items.GetValueOrDefault(id).Publication);

        public Task<OutboundWebhookPublication?> GetByIdempotencyKeyAsync(
            string ownerType,
            Guid ownerId,
            string idempotencyKey,
            CancellationToken cancellationToken) =>
            Task.FromResult(_items.Values.Select(item => item.Publication).SingleOrDefault(item =>
                item.OwnerType == ownerType
                && item.OwnerId == ownerId
                && item.IdempotencyKey == idempotencyKey));

        public Task<byte[]?> GetCanonicalPayloadAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_items.TryGetValue(id, out var item) ? item.Payload : null);

        public Task<IReadOnlyList<OutboundWebhookPublication>> ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OutboundWebhookPublication>>([]);

        public Task<IReadOnlyList<OutboundWebhookPublication>> ListAmbiguousDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OutboundWebhookPublication>>([]);

        public Task<OutboundWebhookPublication?> TryClaimAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset claimedAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) =>
            Task.FromResult<OutboundWebhookPublication?>(null);

        public Task AddAsync(
            OutboundWebhookPublication publication,
            ReadOnlyMemory<byte> canonicalPayload,
            CancellationToken cancellationToken)
        {
            _items.Add(publication.Id, (publication, canonicalPayload.ToArray()));
            return Task.CompletedTask;
        }
    }
}

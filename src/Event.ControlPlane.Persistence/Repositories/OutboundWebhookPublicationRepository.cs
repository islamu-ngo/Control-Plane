// ABOUTME: Implements the IOutboundWebhookPublicationRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Webhooks;
using Event.ControlPlane.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class OutboundWebhookPublicationRepository(ControlPlaneDbContext dbContext) :
    IOutboundWebhookPublicationRepository
{
    Task<OutboundWebhookPublication?> IOutboundWebhookPublicationRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var local = dbContext.OutboundWebhookPublications.Local.SingleOrDefault(
            publication => publication.Id == id);
        return local is null
            ? dbContext.OutboundWebhookPublications.SingleOrDefaultAsync(
                publication => publication.Id == id,
                cancellationToken)
            : Task.FromResult<OutboundWebhookPublication?>(local);
    }

    public Task<OutboundWebhookPublication?> GetByIdempotencyKeyAsync(
        string ownerType,
        Guid ownerId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var local = dbContext.OutboundWebhookPublications.Local.SingleOrDefault(
            publication => publication.OwnerType == ownerType
                && publication.OwnerId == ownerId
                && publication.IdempotencyKey == idempotencyKey);
        return local is null
            ? dbContext.OutboundWebhookPublications.SingleOrDefaultAsync(
                publication => publication.OwnerType == ownerType
                    && publication.OwnerId == ownerId
                    && publication.IdempotencyKey == idempotencyKey,
                cancellationToken)
            : Task.FromResult<OutboundWebhookPublication?>(local);
    }

    public Task<byte[]?> GetCanonicalPayloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var local = dbContext.OutboundWebhookPublications.Local.SingleOrDefault(
            publication => publication.Id == id);
        return local is null
            ? dbContext.OutboundWebhookPublications
                .AsNoTracking()
                .Where(publication => publication.Id == id)
                .Select(publication => EF.Property<byte[]>(
                    publication,
                    OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName))
                .SingleOrDefaultAsync(cancellationToken)!
            : Task.FromResult<byte[]?>(dbContext.Entry(local)
                .Property<byte[]>(OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName)
                .CurrentValue);
    }

    async Task<IReadOnlyList<OutboundWebhookPublication>>
        IOutboundWebhookPublicationRepository.ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        return await dbContext.OutboundWebhookPublications
            .AsNoTracking()
            .Where(publication => publication.Status == OutboundWebhookPublicationStatus.Pending
                || publication.Status == OutboundWebhookPublicationStatus.RetryScheduled
                    && publication.NextAttemptAt <= dueAt
                || publication.Status == OutboundWebhookPublicationStatus.Claimed
                    && publication.ClaimExpiresAt <= dueAt)
            .OrderBy(publication => publication.CreatedAt)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OutboundWebhookPublication>> ListAmbiguousDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        return await dbContext.OutboundWebhookPublications
            .AsNoTracking()
            .Where(publication => publication.Status == OutboundWebhookPublicationStatus.Ambiguous
                && publication.NextAttemptAt <= dueAt)
            .OrderBy(publication => publication.NextAttemptAt)
            .ThenBy(publication => publication.CreatedAt)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    async Task<OutboundWebhookPublication?> IOutboundWebhookPublicationRepository.TryClaimAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset claimedAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        var publication = await dbContext.OutboundWebhookPublications.SingleOrDefaultAsync(
            candidate => candidate.Id == id,
            cancellationToken);
        if (publication is null || !publication.TryClaim(claimOwner, claimedAt, leaseDuration))
        {
            return null;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return publication;
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.Entry(publication).State = EntityState.Detached;
            return null;
        }
    }

    public async Task AddAsync(
        OutboundWebhookPublication publication,
        ReadOnlyMemory<byte> canonicalPayload,
        CancellationToken cancellationToken)
    {
        var payload = canonicalPayload.ToArray();
        var payloadHash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        if (payload.Length != publication.PayloadLength
            || !string.Equals(payloadHash, publication.PayloadHash, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Canonical payload bytes do not match the publication fingerprint.",
                nameof(canonicalPayload));
        }

        var entry = await dbContext.OutboundWebhookPublications.AddAsync(
            publication,
            cancellationToken);
        entry.Property<byte[]>(OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName)
            .CurrentValue = payload;
    }

}

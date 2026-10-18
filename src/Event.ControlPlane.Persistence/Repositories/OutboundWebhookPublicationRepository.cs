// ABOUTME: Implements the IOutboundWebhookPublicationRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Common;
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
                .Select(publication => EF.Property<byte[]?>(
                    publication,
                    OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName))
                .SingleOrDefaultAsync(cancellationToken)
            : Task.FromResult(dbContext.Entry(local)
                .Property<byte[]?>(OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName)
                .CurrentValue);
    }

    public async Task<PaginatedResult<OutboundWebhookPublication>> ListForOperationsAsync(
        Guid partnerAccountId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var query = dbContext.OutboundWebhookPublications
            .AsNoTracking()
            .Where(publication => publication.PartnerAccountId == partnerAccountId);
        long totalCount = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(publication => publication.CreatedAt)
            .ThenByDescending(publication => publication.Id)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);
        return new(items, page.PageNumber, page.PageSize, totalCount);
    }

    public async Task<IReadOnlyList<OutboundWebhookPublication>> ListPayloadRetentionDueAsync(
        DateTimeOffset terminalAtOrBefore,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        return await dbContext.OutboundWebhookPublications
            .AsNoTracking()
            .Where(publication => publication.PayloadPurgedAt == null
                && (publication.Status == OutboundWebhookPublicationStatus.Published
                        && publication.PublishedAt <= terminalAtOrBefore
                    || publication.Status == OutboundWebhookPublicationStatus.DeadLettered
                        && publication.ResolvedAt != null
                        && publication.ResolvedAt <= terminalAtOrBefore))
            .OrderBy(publication => publication.PublishedAt ?? publication.ResolvedAt)
            .ThenBy(publication => publication.Id)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    public void ClearCanonicalPayload(OutboundWebhookPublication publication) =>
        dbContext.Entry(publication)
            .Property<byte[]?>(OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName)
            .CurrentValue = null;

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
                    && publication.ClaimExpiresAt <= dueAt
                    && publication.AmbiguousSinceAt == null)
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
                    && publication.NextAttemptAt <= dueAt
                || publication.Status == OutboundWebhookPublicationStatus.Claimed
                    && publication.ClaimExpiresAt <= dueAt
                    && publication.AmbiguousSinceAt != null)
            .OrderBy(publication => publication.NextAttemptAt ?? publication.ClaimExpiresAt)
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
        entry.Property<byte[]?>(OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName)
            .CurrentValue = payload;
    }

}

// ABOUTME: Implements the IOutboxRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class OutboxRepository(ControlPlaneDbContext dbContext) :
    IOutboxRepository
{
    Task<OutboxMessage?> IOutboxRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.OutboxMessages.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OutboxMessage>> ListDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        if (maximumCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumCount));
        }

        return await dbContext.OutboxMessages
            .AsNoTracking()
            .Where(entity =>
                entity.Status == OutboxMessageStatus.Pending
                || (entity.Status == OutboxMessageStatus.Failed
                    && (entity.NextRetryAt == null || entity.NextRetryAt <= dueAt))
                || (entity.Status == OutboxMessageStatus.Processing
                    && entity.ClaimExpiresAt <= dueAt))
            .OrderBy(entity => entity.CreatedAt)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    public async Task<OutboxMessage?> TryMarkAsProcessingAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset processingAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        var message = await dbContext.OutboxMessages.SingleOrDefaultAsync(
            entity => entity.Id == id
                && (entity.Status == OutboxMessageStatus.Pending
                    || entity.Status == OutboxMessageStatus.Failed
                    || entity.Status == OutboxMessageStatus.Processing),
            cancellationToken);
        if (message is null
            || !message.TryMarkAsProcessing(claimOwner, processingAt, leaseDuration))
        {
            return null;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return message;
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.Entry(message).State = EntityState.Detached;
            return null;
        }
    }

    public async Task<bool> MarkCompletedAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken)
    {
        var message = await dbContext.OutboxMessages.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == OutboxMessageStatus.Processing,
            cancellationToken);
        if (message is null)
        {
            return false;
        }

        message.MarkCompleted(claimOwner, completedAt);
        return await SaveRaceAsync(cancellationToken);
    }

    public async Task<bool> MarkFailedAsync(
        Guid id,
        string claimOwner,
        string redactedError,
        DateTimeOffset failedAt,
        int initialRetryDelaySeconds,
        int maxRetryDelaySeconds,
        CancellationToken cancellationToken)
    {
        var message = await dbContext.OutboxMessages.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == OutboxMessageStatus.Processing,
            cancellationToken);
        if (message is null)
        {
            return false;
        }

        message.MarkFailed(
            claimOwner,
            redactedError,
            failedAt,
            initialRetryDelaySeconds,
            maxRetryDelaySeconds);
        return await SaveRaceAsync(cancellationToken);
    }

    public async Task<bool> MarkDeadLetteredAsync(
        Guid id,
        string claimOwner,
        string redactedError,
        DateTimeOffset deadLetteredAt,
        CancellationToken cancellationToken)
    {
        var message = await dbContext.OutboxMessages.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == OutboxMessageStatus.Processing,
            cancellationToken);
        if (message is null)
        {
            return false;
        }

        message.MarkDeadLettered(claimOwner, redactedError, deadLetteredAt);
        return await SaveRaceAsync(cancellationToken);
    }

    public async Task AddAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        await dbContext.OutboxMessages.AddAsync(message, cancellationToken);

    private async Task<bool> SaveRaceAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await dbContext.SaveChangesAsync(cancellationToken) > 0;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

}

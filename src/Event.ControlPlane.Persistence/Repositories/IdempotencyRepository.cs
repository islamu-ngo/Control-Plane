// ABOUTME: Implements the IIdempotencyRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Messaging;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class IdempotencyRepository(ControlPlaneDbContext dbContext) :
    IIdempotencyRepository
{
    public Task<IdempotencyRecord?> GetAsync(
        string route,
        string actorId,
        string key,
        CancellationToken cancellationToken) =>
        dbContext.IdempotencyRecords.SingleOrDefaultAsync(
            entity => entity.Route == route && entity.ActorId == actorId && entity.Key == key,
            cancellationToken);

    public async Task<bool> TryAddAsync(IdempotencyRecord record, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.IdempotencyRecords.AddAsync(record, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            dbContext.Entry(record).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<bool> CompleteAsync(
        Guid id,
        int statusCode,
        string? result,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken)
    {
        var record = await dbContext.IdempotencyRecords.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == IdempotencyRecordStatus.InProgress,
            cancellationToken);
        if (record is null)
        {
            return false;
        }

        record.Complete(statusCode, result, completedAt);
        return await SaveRaceAsync(cancellationToken);
    }

    public async Task<bool> FailAsync(
        Guid id,
        int statusCode,
        string? result,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken)
    {
        var record = await dbContext.IdempotencyRecords.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == IdempotencyRecordStatus.InProgress,
            cancellationToken);
        if (record is null)
        {
            return false;
        }

        record.Fail(statusCode, result, completedAt);
        return await SaveRaceAsync(cancellationToken);
    }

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

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

}

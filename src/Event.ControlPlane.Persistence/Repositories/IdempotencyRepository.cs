// ABOUTME: Implements the IIdempotencyRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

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
        EnsureTransactionOwned();
        var inserted = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO idempotency_records (
                id,
                route,
                actor_id,
                key,
                request_hash,
                status,
                result_status_code,
                result,
                created_at,
                expires_at,
                completed_at)
            VALUES (
                {record.Id},
                {record.Route},
                {record.ActorId},
                {record.Key},
                {record.RequestHash},
                {record.Status.ToString()},
                {record.ResultStatusCode},
                {record.Result},
                {record.CreatedAt},
                {record.ExpiresAt},
                {record.CompletedAt})
            ON CONFLICT (route, actor_id, key) DO NOTHING
            """,
            cancellationToken);
        return inserted == 1;
    }

    public async Task<bool> CompleteAsync(
        Guid id,
        int statusCode,
        string? result,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken)
    {
        EnsureTransactionOwned();
        var record = await dbContext.IdempotencyRecords.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == IdempotencyRecordStatus.InProgress,
            cancellationToken);
        if (record is null)
        {
            return false;
        }

        record.Complete(statusCode, result, completedAt);
        return true;
    }

    public async Task<bool> FailAsync(
        Guid id,
        int statusCode,
        string? result,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken)
    {
        EnsureTransactionOwned();
        var record = await dbContext.IdempotencyRecords.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == IdempotencyRecordStatus.InProgress,
            cancellationToken);
        if (record is null)
        {
            return false;
        }

        record.Fail(statusCode, result, completedAt);
        return true;
    }

    private void EnsureTransactionOwned()
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Idempotency mutations require a unit-of-work transaction.");
        }
    }

}

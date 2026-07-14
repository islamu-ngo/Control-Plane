// ABOUTME: Verifies idempotency acquisition, deterministic replay, and conflicting-hash rejection.
// ABOUTME: Uses an in-memory port implementation to isolate Application decision behavior from PostgreSQL.

using System.Security.Cryptography;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Messaging;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class IdempotencyServiceTests
{
    [Test]
    public async Task CompletedRequest_ReplaysOnlyForTheSameRequestHash()
    {
        var repository = new InMemoryIdempotencyRepository();
        var service = new IdempotencyService(
            repository,
            new FixedClock(new DateTimeOffset(2026, 7, 11, 12, 0, 0, TimeSpan.Zero)),
            new FixedUuidGenerator(Guid.Parse("0198023c-e800-7000-8000-000000000001")));
        var requestHash = SHA256.HashData("request"u8);

        var acquired = await service.BeginAsync(
            "/deployments",
            "operator-1",
            "key-1",
            requestHash,
            TimeSpan.FromHours(24),
            CancellationToken.None);
        await Assert.That(acquired.Decision).IsEqualTo(IdempotencyDecision.Acquired);
        await Assert.That(await service.CompleteAsync(
            acquired.RecordId,
            202,
            "accepted",
            CancellationToken.None)).IsTrue();

        var replay = await service.BeginAsync(
            "/deployments",
            "operator-1",
            "key-1",
            requestHash,
            TimeSpan.FromHours(24),
            CancellationToken.None);
        await Assert.That(replay.Decision).IsEqualTo(IdempotencyDecision.Replay);
        await Assert.That(replay.StatusCode).IsEqualTo(202);
        await Assert.That(replay.Result).IsEqualTo("accepted");

        var conflict = await service.BeginAsync(
            "/deployments",
            "operator-1",
            "key-1",
            SHA256.HashData("different-request"u8),
            TimeSpan.FromHours(24),
            CancellationToken.None);
        await Assert.That(conflict.Decision).IsEqualTo(IdempotencyDecision.Conflict);
    }

    private sealed class InMemoryIdempotencyRepository : IIdempotencyRepository
    {
        private readonly Dictionary<(string Route, string ActorId, string Key), IdempotencyRecord> _records = [];

        public Task<IdempotencyRecord?> GetAsync(
            string route,
            string actorId,
            string key,
            CancellationToken cancellationToken)
        {
            _records.TryGetValue((route, actorId, key), out var record);
            return Task.FromResult(record);
        }

        public Task<bool> TryAddAsync(IdempotencyRecord record, CancellationToken cancellationToken) =>
            Task.FromResult(_records.TryAdd((record.Route, record.ActorId, record.Key), record));

        public Task<bool> CompleteAsync(
            Guid id,
            int statusCode,
            string? result,
            DateTimeOffset completedAt,
            CancellationToken cancellationToken) =>
            RecordAsync(id, record => record.Complete(statusCode, result, completedAt));

        public Task<bool> FailAsync(
            Guid id,
            int statusCode,
            string? result,
            DateTimeOffset completedAt,
            CancellationToken cancellationToken) =>
            RecordAsync(id, record => record.Fail(statusCode, result, completedAt));

        private Task<bool> RecordAsync(Guid id, Action<IdempotencyRecord> recordResult)
        {
            var record = _records.Values.SingleOrDefault(candidate => candidate.Id == id);
            if (record is null)
            {
                return Task.FromResult(false);
            }

            recordResult(record);
            return Task.FromResult(true);
        }
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }

    private sealed class FixedUuidGenerator(Guid value) : IUuidGenerator
    {
        public Guid New() => value;
    }
}

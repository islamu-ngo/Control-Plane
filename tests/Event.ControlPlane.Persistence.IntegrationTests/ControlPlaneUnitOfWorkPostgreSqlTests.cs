// ABOUTME: Exercises the retry-safe unit-of-work contract against a disposable real PostgreSQL database.
// ABOUTME: Proves single-save idempotency and typed commit uncertainty after server commit plus backend loss.

using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using IControlPlaneTransaction = Event.ControlPlane.Persistence.Repositories.ControlPlaneUnitOfWork.IControlPlaneTransaction;
using IControlPlaneTransactionRuntime = Event.ControlPlane.Persistence.Repositories.ControlPlaneUnitOfWork.IControlPlaneTransactionRuntime;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class ControlPlaneUnitOfWorkPostgreSqlTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 18, 18, 0, 0, TimeSpan.Zero);
    private static readonly byte[] RequestHash = SHA256.HashData(Encoding.UTF8.GetBytes("same-request"));

    [Test]
    public async Task RealPostgreSql_IdempotentAttemptsSaveOnceAndReplayConcurrentDuplicate()
    {
        var administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run real PostgreSQL UoW tests.");
            return;
        }

        var databaseName = $"cp_uow_idempotency_{Guid.CreateVersion7():N}";
        var connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        try
        {
            await using (var schemaContext = CreateContext(connectionString))
            {
                await CreateIdempotencySchemaAsync(schemaContext);
            }

            var firstSaveCounter = new SaveCounter();
            var secondSaveCounter = new SaveCounter();
            var secondInsertBarrier = new IdempotencyInsertBarrier();
            await using var firstContext = CreateContext(connectionString, firstSaveCounter);
            await using var secondContext = CreateContext(
                connectionString,
                secondSaveCounter,
                secondInsertBarrier);
            var firstService = CreateIdempotencyService(firstContext);
            var secondService = CreateIdempotencyService(secondContext);
            var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var firstBusinessEffects = 0;
            var secondBusinessEffects = 0;

            var first = new ControlPlaneUnitOfWork(firstContext).ExecuteInTransactionAsync(
                async cancellationToken =>
                {
                    var decision = await firstService.BeginAsync(
                        "tests.create",
                        "actor",
                        "same-key",
                        RequestHash,
                        TimeSpan.FromHours(1),
                        cancellationToken);
                    if (decision.Decision != IdempotencyDecision.Acquired)
                    {
                        return decision;
                    }

                    firstBusinessEffects++;
                    acquired.SetResult();
                    await release.Task.WaitAsync(cancellationToken);
                    await firstService.CompleteAsync(
                        decision.RecordId,
                        201,
                        "created",
                        cancellationToken);
                    return decision;
                },
                CancellationToken.None);
            await acquired.Task;

            var second = new ControlPlaneUnitOfWork(secondContext).ExecuteInTransactionAsync(
                async cancellationToken =>
                {
                    var decision = await secondService.BeginAsync(
                        "tests.create",
                        "actor",
                        "same-key",
                        RequestHash,
                        TimeSpan.FromHours(1),
                        cancellationToken);
                    if (decision.Decision == IdempotencyDecision.Acquired)
                    {
                        secondBusinessEffects++;
                    }

                    return decision;
                },
                CancellationToken.None);
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                try
                {
                    await secondInsertBarrier.WaitUntilBlockedAsync(
                        connectionString,
                        timeout.Token);
                }
                finally
                {
                    release.TrySetResult();
                }
            }

            var firstDecision = await first;
            var secondDecision = await second;
            await Assert.That(firstDecision.Decision).IsEqualTo(IdempotencyDecision.Acquired);
            await Assert.That(secondDecision.Decision).IsEqualTo(IdempotencyDecision.Replay);
            await Assert.That(firstBusinessEffects).IsEqualTo(1);
            await Assert.That(secondBusinessEffects).IsEqualTo(0);
            await Assert.That(firstSaveCounter.Count).IsEqualTo(1);
            await Assert.That(secondSaveCounter.Count).IsEqualTo(1);
        }
        finally
        {
            await DropDatabaseAsync(administrativeConnection, databaseName);
        }
    }

    [Test]
    public async Task RealPostgreSql_BackendTerminationAfterCommitReturnsUnknownWithoutReplay()
    {
        var administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run real PostgreSQL commit-loss tests.");
            return;
        }

        var databaseName = $"cp_uow_commit_loss_{Guid.CreateVersion7():N}";
        var connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        try
        {
            await using (var schemaContext = CreateContext(connectionString))
            {
                await CreateIdempotencySchemaAsync(schemaContext);
            }

            var saveCounter = new SaveCounter();
            await using var context = CreateContext(connectionString, saveCounter);
            var idempotency = CreateIdempotencyService(context);
            var operationCount = 0;
            var unitOfWork = new ControlPlaneUnitOfWork(
                new CommitLossRuntime(context, connectionString));

            var exception = await CaptureAsync(() => unitOfWork.ExecuteInTransactionAsync(
                async cancellationToken =>
                {
                    operationCount++;
                    var decision = await idempotency.BeginAsync(
                        "tests.commit-loss",
                        "actor",
                        "commit-loss-key",
                        RequestHash,
                        TimeSpan.FromHours(1),
                        cancellationToken);
                    await idempotency.CompleteAsync(
                        decision.RecordId,
                        201,
                        "committed",
                        cancellationToken);
                },
                CancellationToken.None));

            await Assert.That(exception).IsTypeOf<TransactionCommitUnknownException>();
            await Assert.That(operationCount).IsEqualTo(1);
            await Assert.That(saveCounter.Count).IsEqualTo(1);

            NpgsqlConnection.ClearAllPools();
            await using var verification = CreateContext(connectionString);
            var record = await verification.IdempotencyRecords.SingleAsync();
            await Assert.That(record.Status).IsEqualTo(
                Event.ControlPlane.Domain.Messaging.IdempotencyRecordStatus.Completed);
            await Assert.That(record.Result).IsEqualTo("committed");
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await DropDatabaseAsync(administrativeConnection, databaseName);
        }
    }

    private static IdempotencyService CreateIdempotencyService(ControlPlaneDbContext context) =>
        new(new IdempotencyRepository(context), new FixedClock(), new Version7UuidGenerator());

    private static ControlPlaneDbContext CreateContext(
        string connectionString,
        SaveCounter? saveCounter = null,
        IdempotencyInsertBarrier? insertBarrier = null)
    {
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure())
            .UseSnakeCaseNamingConvention();
        if (saveCounter is not null)
        {
            options.AddInterceptors(saveCounter);
        }

        if (insertBarrier is not null)
        {
            options.AddInterceptors(insertBarrier);
        }

        return new ControlPlaneDbContext(options.Options);
    }

    private static Task CreateIdempotencySchemaAsync(ControlPlaneDbContext context) =>
        context.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE idempotency_records (
                id uuid PRIMARY KEY,
                route varchar(500) NOT NULL,
                actor_id varchar(200) NOT NULL,
                key varchar(200) NOT NULL,
                request_hash bytea NOT NULL,
                status varchar(20) NOT NULL,
                result_status_code integer NULL,
                result varchar(65536) NULL,
                created_at timestamptz NOT NULL,
                expires_at timestamptz NOT NULL,
                completed_at timestamptz NULL,
                CONSTRAINT ck_idempotency_records_request_hash_length
                    CHECK (octet_length(request_hash) = 32),
                CONSTRAINT ix_idempotency_records_route_actor_id_key
                    UNIQUE (route, actor_id, key)
            );
            """);

    private static async Task<string> CreateDatabaseAsync(
        string administrativeConnection,
        string databaseName)
    {
        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE \"{databaseName}\"";
        await command.ExecuteNonQueryAsync();
        return new NpgsqlConnectionStringBuilder(administrativeConnection)
        {
            Database = databaseName
        }.ConnectionString;
    }

    private static async Task DropDatabaseAsync(string administrativeConnection, string databaseName)
    {
        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)";
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<Exception?> CaptureAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class Version7UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private sealed class SaveCounter : SaveChangesInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            return ValueTask.FromResult(result);
        }
    }

    private sealed class IdempotencyInsertBarrier : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _executing =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _backendPid;

        public async Task WaitUntilBlockedAsync(
            string connectionString,
            CancellationToken cancellationToken)
        {
            await _executing.Task.WaitAsync(cancellationToken);
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            while (true)
            {
                await using var command = connection.CreateCommand();
                command.CommandText =
                    "SELECT EXISTS (SELECT 1 FROM pg_locks WHERE pid = @pid AND locktype = 'transactionid' AND NOT granted)";
                command.Parameters.AddWithValue("pid", _backendPid);
                if ((bool)(await command.ExecuteScalarAsync(cancellationToken))!)
                {
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
            }
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains(
                "INSERT INTO idempotency_records",
                StringComparison.Ordinal))
            {
                _backendPid = ((NpgsqlConnection)command.Connection!).ProcessID;
                _executing.TrySetResult();
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class CommitLossRuntime(
        ControlPlaneDbContext context,
        string connectionString) : IControlPlaneTransactionRuntime
    {
        public bool HasCurrentTransaction => context.Database.CurrentTransaction is not null;

        public Task<T> ExecuteWithRetryAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) =>
            context.Database.CreateExecutionStrategy().ExecuteAsync(
                operation,
                static (_, transactionOperation, token) => transactionOperation(token),
                verifySucceeded: null,
                cancellationToken);

        public async Task<IControlPlaneTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken) =>
            new CommitLossTransaction(
                await context.Database.BeginTransactionAsync(cancellationToken),
                connectionString);

        public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
            await context.SaveChangesAsync(cancellationToken);

        public void ClearTracking() => context.ChangeTracker.Clear();
    }

    private sealed class CommitLossTransaction(
        IDbContextTransaction transaction,
        string connectionString) : IControlPlaneTransaction
    {
        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            var connection = (NpgsqlConnection)transaction.GetDbTransaction().Connection!;
            var backendPid = await GetBackendPidAsync(connection, transaction, cancellationToken);
            var terminator = TerminateAfterCommitMarkerAsync(connectionString, backendPid);
            await using var command = connection.CreateCommand();
            command.Transaction = (NpgsqlTransaction)transaction.GetDbTransaction();
            command.CommandText =
                "COMMIT; SELECT pg_advisory_lock(8172635401); SELECT pg_sleep(30)";
            try
            {
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            finally
            {
                await terminator;
            }
        }

        public Task RollbackAsync(CancellationToken cancellationToken) =>
            transaction.RollbackAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();

        private static async Task<int> GetBackendPidAsync(
            NpgsqlConnection connection,
            IDbContextTransaction transaction,
            CancellationToken cancellationToken)
        {
            await using var command = connection.CreateCommand();
            command.Transaction = (NpgsqlTransaction)transaction.GetDbTransaction();
            command.CommandText = "SELECT pg_backend_pid()";
            return (int)(await command.ExecuteScalarAsync(cancellationToken))!;
        }

        private static async Task TerminateAfterCommitMarkerAsync(
            string connectionString,
            int backendPid)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                await using var markerCommand = connection.CreateCommand();
                markerCommand.CommandText =
                    "SELECT EXISTS (SELECT 1 FROM pg_locks WHERE pid = @pid AND locktype = 'advisory' AND granted)";
                markerCommand.Parameters.AddWithValue("pid", backendPid);
                if ((bool)(await markerCommand.ExecuteScalarAsync(timeout.Token))!)
                {
                    break;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
            }

            await using var terminateCommand = connection.CreateCommand();
            terminateCommand.CommandText = "SELECT pg_terminate_backend(@pid)";
            terminateCommand.Parameters.AddWithValue("pid", backendPid);
            if (!(bool)(await terminateCommand.ExecuteScalarAsync(timeout.Token))!)
            {
                throw new InvalidOperationException("The committed PostgreSQL backend was not terminated.");
            }
        }
    }
}

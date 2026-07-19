// ABOUTME: Verifies retry, rollback, cancellation, and commit-ambiguity transaction semantics.
// ABOUTME: Uses the unit-of-work runtime seam so failure phases are deterministic and database-independent.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Persistence;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Transactions;
using IControlPlaneTransaction = Event.ControlPlane.Persistence.Repositories.ControlPlaneUnitOfWork.IControlPlaneTransaction;
using IControlPlaneTransactionRuntime = Event.ControlPlane.Persistence.Repositories.ControlPlaneUnitOfWork.IControlPlaneTransactionRuntime;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class ControlPlaneUnitOfWorkTests
{
    [Test]
    public async Task TransientSaveFailure_RetriesWithCleanTrackingAndOneSuccessfulCommit()
    {
        await using var context = new ControlPlaneDbContext(
            new DbContextOptionsBuilder<ControlPlaneDbContext>()
                .UseNpgsql("Host=127.0.0.1;Database=unused;Username=unused;Password=unused")
                .Options);
        var runtime = new FakeTransactionRuntime
        {
            SaveChanges = attempt => attempt == 1
                ? Task.FromException(new RetryableTestException())
                : Task.CompletedTask,
            OnClearTracking = context.ChangeTracker.Clear,
        };
        var unitOfWork = new ControlPlaneUnitOfWork(runtime);
        var stableId = Guid.CreateVersion7();
        var observedIds = new List<Guid>();

        var result = await unitOfWork.ExecuteInTransactionAsync(
            _ =>
            {
                observedIds.Add(stableId);
                if (context.ChangeTracker.Entries().Any())
                {
                    throw new InvalidOperationException("The retry saw stale tracking state.");
                }

                context.PartnerAccounts.Add(PartnerAccount.Create(stableId, "Stable", DateTimeOffset.UtcNow));
                return Task.FromResult("committed");
            },
            CancellationToken.None);

        await Assert.That(result).IsEqualTo("committed");
        await Assert.That(observedIds).IsEquivalentTo(new[] { stableId, stableId });
        await Assert.That(runtime.BeginCount).IsEqualTo(2);
        await Assert.That(runtime.SaveChangesCount).IsEqualTo(2);
        await Assert.That(runtime.CommitCount).IsEqualTo(1);
        await Assert.That(runtime.RollbackCount).IsEqualTo(1);
        await Assert.That(runtime.ClearTrackingCount).IsEqualTo(1);
        await Assert.That(context.ChangeTracker.Entries<PartnerAccount>()).Count().IsEqualTo(1);
    }

    [Test]
    public async Task RetryExhaustion_RollsBackAndClearsEveryFailedAttempt()
    {
        var failure = new RetryableTestException();
        var runtime = new FakeTransactionRuntime
        {
            SaveChanges = _ => Task.FromException(failure),
        };

        var exception = await CaptureAsync(() => new ControlPlaneUnitOfWork(runtime)
            .ExecuteInTransactionAsync(_ => Task.CompletedTask, CancellationToken.None));

        await Assert.That(exception).IsSameReferenceAs(failure);
        await Assert.That(runtime.BeginCount).IsEqualTo(2);
        await Assert.That(runtime.SaveChangesCount).IsEqualTo(2);
        await Assert.That(runtime.RollbackCount).IsEqualTo(2);
        await Assert.That(runtime.ClearTrackingCount).IsEqualTo(2);
        await Assert.That(runtime.CommitCount).IsEqualTo(0);
    }

    [Test]
    public async Task NestedCall_FailsBeforeInvokingNestedDelegate()
    {
        var runtime = new FakeTransactionRuntime();
        var unitOfWork = new ControlPlaneUnitOfWork(runtime);
        var invoked = false;

        var exception = await CaptureAsync(() => unitOfWork
            .ExecuteInTransactionAsync(
                _ => unitOfWork.ExecuteInTransactionAsync(
                    _ =>
                    {
                        invoked = true;
                        return Task.CompletedTask;
                    },
                    CancellationToken.None),
                CancellationToken.None));

        await Assert.That(exception).IsTypeOf<InvalidOperationException>();
        await Assert.That(invoked).IsFalse();
        await Assert.That(runtime.BeginCount).IsEqualTo(1);
        await Assert.That(runtime.RollbackCount).IsEqualTo(1);
    }

    [Test]
    public async Task AmbientTransaction_RejectsCallBeforeInvokingDelegate()
    {
        var runtime = new FakeTransactionRuntime();
        using var ambient = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);

        var exception = await CaptureAsync(() => new ControlPlaneUnitOfWork(runtime)
            .ExecuteInTransactionAsync(_ => Task.CompletedTask, CancellationToken.None));

        await Assert.That(exception).IsTypeOf<InvalidOperationException>();
        await Assert.That(runtime.BeginCount).IsEqualTo(0);
    }

    [Test]
    public async Task ProviderCurrentTransaction_RejectsCallBeforeInvokingDelegate()
    {
        var runtime = new FakeTransactionRuntime { HasCurrentTransaction = true };
        var invoked = false;

        var exception = await CaptureAsync(() => new ControlPlaneUnitOfWork(runtime)
            .ExecuteInTransactionAsync(
                _ =>
                {
                    invoked = true;
                    return Task.CompletedTask;
                },
                CancellationToken.None));

        await Assert.That(exception).IsTypeOf<InvalidOperationException>();
        await Assert.That(invoked).IsFalse();
        await Assert.That(runtime.BeginCount).IsEqualTo(0);
    }

    [Test]
    public async Task ConcurrentCall_RejectsSecondDelegateWhileFirstIsActive()
    {
        var runtime = new FakeTransactionRuntime();
        var unitOfWork = new ControlPlaneUnitOfWork(runtime);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondInvoked = false;
        var first = unitOfWork.ExecuteInTransactionAsync(
            async _ =>
            {
                entered.SetResult();
                await release.Task;
            },
            CancellationToken.None);
        await entered.Task;

        var exception = await CaptureAsync(() => unitOfWork.ExecuteInTransactionAsync(
            _ =>
            {
                secondInvoked = true;
                return Task.CompletedTask;
            },
            CancellationToken.None));
        release.SetResult();
        await first;

        await Assert.That(exception).IsTypeOf<InvalidOperationException>();
        await Assert.That(secondInvoked).IsFalse();
        await Assert.That(runtime.BeginCount).IsEqualTo(1);
        await Assert.That(runtime.CommitCount).IsEqualTo(1);
    }

    [Test]
    public async Task RollbackFailure_PreservesOriginalOperationError()
    {
        var original = new KnownTestException("original");
        var runtime = new FakeTransactionRuntime
        {
            Rollback = _ => Task.FromException(new InvalidOperationException("rollback")),
        };

        var exception = await CaptureAsync(() => new ControlPlaneUnitOfWork(runtime)
            .ExecuteInTransactionAsync(
                _ => Task.FromException(original),
                CancellationToken.None));

        await Assert.That(ReferenceEquals(exception, original)).IsTrue();
        await Assert.That(runtime.RollbackCount).IsEqualTo(1);
        await Assert.That(runtime.ClearTrackingCount).IsEqualTo(1);
    }

    [Test]
    public async Task CancellationBeforeCommit_RemainsCancellation()
    {
        var cancellation = new OperationCanceledException("cancelled before commit");
        var runtime = new FakeTransactionRuntime
        {
            SaveChanges = _ => Task.FromException(cancellation),
        };

        var exception = await CaptureAsync(() => new ControlPlaneUnitOfWork(runtime)
            .ExecuteInTransactionAsync(_ => Task.CompletedTask, CancellationToken.None));

        await Assert.That(ReferenceEquals(exception, cancellation)).IsTrue();
        await Assert.That(runtime.CommitCount).IsEqualTo(0);
        await Assert.That(runtime.RollbackCount).IsEqualTo(1);
    }

    [Test]
    public async Task OptimisticConcurrencyFailure_IsTranslatedAfterRollbackAndTrackingClear()
    {
        var concurrencyFailure = new DbUpdateConcurrencyException("lost update");
        var runtime = new FakeTransactionRuntime
        {
            SaveChanges = _ => Task.FromException(concurrencyFailure),
        };

        var exception = await CaptureAsync(() => new ControlPlaneUnitOfWork(runtime)
            .ExecuteInTransactionAsync(_ => Task.CompletedTask, CancellationToken.None));

        await Assert.That(exception).IsTypeOf<UnitOfWorkConcurrencyException>();
        await Assert.That(exception!.InnerException).IsSameReferenceAs(concurrencyFailure);
        await Assert.That(runtime.SaveChangesCount).IsEqualTo(1);
        await Assert.That(runtime.RollbackCount).IsEqualTo(1);
        await Assert.That(runtime.ClearTrackingCount).IsEqualTo(1);
        await Assert.That(runtime.CommitCount).IsEqualTo(0);
    }

    [Test]
    [Arguments(ControlPlaneUnitOfWork.RegistrationCredentialDirectionConstraint, true)]
    [Arguments(ControlPlaneUnitOfWork.RegistrationCredentialKeyConstraint, true)]
    [Arguments("ix_unrelated_unique_constraint", false)]
    public async Task RegistrationCredentialUniqueViolation_IsNarrowlyTranslated(
        string constraintName,
        bool shouldTranslate)
    {
        var postgresFailure = new PostgresException(
            "duplicate key value violates unique constraint",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            detail: null,
            hint: null,
            position: 0,
            internalPosition: 0,
            internalQuery: null,
            where: null,
            schemaName: "public",
            tableName: "machine_credential_metadata",
            columnName: null,
            dataTypeName: null,
            constraintName: constraintName,
            file: null,
            line: null,
            routine: null);
        var updateFailure = new DbUpdateException("credential conflict", postgresFailure);
        var runtime = new FakeTransactionRuntime
        {
            SaveChanges = _ => Task.FromException(updateFailure),
        };

        var exception = await CaptureAsync(() => new ControlPlaneUnitOfWork(runtime)
            .ExecuteInTransactionAsync(_ => Task.CompletedTask, CancellationToken.None));

        if (shouldTranslate)
        {
            await Assert.That(exception).IsTypeOf<UnitOfWorkConcurrencyException>();
            await Assert.That(exception!.InnerException).IsSameReferenceAs(updateFailure);
        }
        else
        {
            await Assert.That(exception).IsSameReferenceAs(updateFailure);
        }

        await Assert.That(runtime.SaveChangesCount).IsEqualTo(1);
        await Assert.That(runtime.RollbackCount).IsEqualTo(1);
        await Assert.That(runtime.ClearTrackingCount).IsEqualTo(1);
        await Assert.That(runtime.CommitCount).IsEqualTo(0);
    }

    [Test]
    public async Task CommitFailure_IsTypedUnknownAndNeverReplayed()
    {
        var commitFailure = new RetryableTestException();
        var runtime = new FakeTransactionRuntime
        {
            Commit = _ => Task.FromException(commitFailure),
        };
        var operationCount = 0;

        var exception = await CaptureAsync(() => new ControlPlaneUnitOfWork(runtime)
            .ExecuteInTransactionAsync(
                _ =>
                {
                    operationCount++;
                    return Task.CompletedTask;
                },
                CancellationToken.None));

        await Assert.That(exception).IsTypeOf<TransactionCommitUnknownException>();
        await Assert.That(exception!.InnerException).IsSameReferenceAs(commitFailure);
        await Assert.That(operationCount).IsEqualTo(1);
        await Assert.That(runtime.CommitCount).IsEqualTo(1);
        await Assert.That(runtime.RollbackCount).IsEqualTo(1);
        await Assert.That(runtime.ClearTrackingCount).IsEqualTo(1);
    }

    [Test]
    public async Task CommitCancellation_IsTypedUnknown()
    {
        var commitCancellation = new OperationCanceledException("cancelled during commit");
        var runtime = new FakeTransactionRuntime
        {
            Commit = _ => Task.FromException(commitCancellation),
        };

        var exception = await CaptureAsync(() => new ControlPlaneUnitOfWork(runtime)
            .ExecuteInTransactionAsync(_ => Task.CompletedTask, CancellationToken.None));

        await Assert.That(exception).IsTypeOf<TransactionCommitUnknownException>();
        await Assert.That(exception!.InnerException).IsSameReferenceAs(commitCancellation);
        await Assert.That(runtime.BeginCount).IsEqualTo(1);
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

    private sealed class FakeTransactionRuntime : IControlPlaneTransactionRuntime
    {
        private int _attempt;

        public bool HasCurrentTransaction { get; init; }
        public int BeginCount { get; private set; }
        public int SaveChangesCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }
        public int ClearTrackingCount { get; private set; }
        public Func<int, Task> SaveChanges { get; init; } = _ => Task.CompletedTask;
        public Func<int, Task> Commit { get; init; } = _ => Task.CompletedTask;
        public Func<int, Task> Rollback { get; init; } = _ => Task.CompletedTask;
        public Action OnClearTracking { get; init; } = static () => { };

        public async Task<T> ExecuteWithRetryAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            for (var attempt = 1; ; attempt++)
            {
                _attempt = attempt;
                try
                {
                    return await operation(cancellationToken);
                }
                catch (RetryableTestException) when (attempt == 1)
                {
                }
            }
        }

        public Task<IControlPlaneTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
        {
            BeginCount++;
            return Task.FromResult<IControlPlaneTransaction>(new FakeTransaction(this, _attempt));
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveChangesCount++;
            return SaveChanges(_attempt);
        }

        public void ClearTracking()
        {
            ClearTrackingCount++;
            OnClearTracking();
        }

        private sealed class FakeTransaction(FakeTransactionRuntime runtime, int attempt)
            : IControlPlaneTransaction
        {
            public async Task CommitAsync(CancellationToken cancellationToken)
            {
                runtime.CommitCount++;
                await runtime.Commit(attempt);
            }

            public async Task RollbackAsync(CancellationToken cancellationToken)
            {
                runtime.RollbackCount++;
                await runtime.Rollback(attempt);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class RetryableTestException : Exception;
    private sealed class KnownTestException(string message) : Exception(message);
}

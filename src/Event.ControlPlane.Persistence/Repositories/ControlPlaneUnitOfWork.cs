// ABOUTME: Implements EF Core transaction ownership for Control Plane application use cases.
// ABOUTME: Runs operations inside the provider execution strategy and commits SaveChanges atomically.

using Event.ControlPlane.Application.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using System.Transactions;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class ControlPlaneUnitOfWork : IUnitOfWork
{
    internal const string RegistrationCredentialDirectionConstraint =
        "ix_machine_credential_metadata_managed_event_instance_id_direc";
    internal const string RegistrationCredentialKeyConstraint =
        "ix_machine_credential_metadata_key_id";

    private readonly IControlPlaneTransactionRuntime _runtime;
    private int _executing;

    public ControlPlaneUnitOfWork(ControlPlaneDbContext dbContext)
        : this(new EfControlPlaneTransactionRuntime(dbContext))
    {
    }

    internal ControlPlaneUnitOfWork(IControlPlaneTransactionRuntime runtime)
    {
        _runtime = runtime;
    }

    public async Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken)
    {
        await ExecuteInTransactionAsync<object?>(
            async token =>
            {
                await operation(token);
                return null;
            },
            cancellationToken);
    }

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        cancellationToken.ThrowIfCancellationRequested();

        if (_runtime.HasCurrentTransaction ||
            Transaction.Current is not null ||
            Interlocked.CompareExchange(ref _executing, 1, 0) != 0)
        {
            throw new InvalidOperationException(
                "A unit-of-work transaction cannot run inside another transaction.");
        }

        try
        {
            return await _runtime.ExecuteWithRetryAsync(
                token => ExecuteAttemptAsync(operation, token),
                cancellationToken);
        }
        finally
        {
            Volatile.Write(ref _executing, 0);
        }
    }

    private async Task<T> ExecuteAttemptAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        IControlPlaneTransaction? transaction = null;
        Exception? failure = null;
        var committed = false;

        try
        {
            transaction = await _runtime.BeginTransactionAsync(cancellationToken);
            var result = await operation(cancellationToken);
            await _runtime.SaveChangesAsync(cancellationToken);

            try
            {
                await transaction.CommitAsync(cancellationToken);
                committed = true;
            }
            catch (Exception exception)
            {
                throw new TransactionCommitUnknownException(exception);
            }

            return result;
        }
        catch (Exception exception)
        {
            failure = exception;
            if (transaction is not null && !committed)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                }
            }

            try
            {
                _runtime.ClearTracking();
            }
            catch
            {
            }

            if (exception is DbUpdateConcurrencyException
                || IsRegistrationCredentialConflict(exception))
            {
                throw new UnitOfWorkConcurrencyException(exception);
            }

            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                try
                {
                    await transaction.DisposeAsync();
                }
                catch when (failure is not null || committed)
                {
                }
            }
        }
    }

    private static bool IsRegistrationCredentialConflict(Exception exception) =>
        exception is DbUpdateException
        {
            InnerException: PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: RegistrationCredentialDirectionConstraint
                    or RegistrationCredentialKeyConstraint
            }
        };

    internal interface IControlPlaneTransactionRuntime
    {
        bool HasCurrentTransaction { get; }
        Task<T> ExecuteWithRetryAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken);
        Task<IControlPlaneTransaction> BeginTransactionAsync(CancellationToken cancellationToken);
        Task SaveChangesAsync(CancellationToken cancellationToken);
        void ClearTracking();
    }

    internal interface IControlPlaneTransaction : IAsyncDisposable
    {
        Task CommitAsync(CancellationToken cancellationToken);
        Task RollbackAsync(CancellationToken cancellationToken);
    }

    private sealed class EfControlPlaneTransactionRuntime(ControlPlaneDbContext dbContext)
        : IControlPlaneTransactionRuntime
    {
        public bool HasCurrentTransaction => dbContext.Database.CurrentTransaction is not null;

        public Task<T> ExecuteWithRetryAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) =>
            dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
                operation,
                static (_, transactionOperation, token) => transactionOperation(token),
                verifySucceeded: null,
                cancellationToken);

        public async Task<IControlPlaneTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken) =>
            new EfControlPlaneTransaction(
                await dbContext.Database.BeginTransactionAsync(cancellationToken));

        public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
            await dbContext.SaveChangesAsync(cancellationToken);

        public void ClearTracking() => dbContext.ChangeTracker.Clear();

        private sealed class EfControlPlaneTransaction(IDbContextTransaction transaction)
            : IControlPlaneTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken) =>
                transaction.CommitAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken) =>
                transaction.RollbackAsync(cancellationToken);

            public ValueTask DisposeAsync() => transaction.DisposeAsync();
        }
    }
}

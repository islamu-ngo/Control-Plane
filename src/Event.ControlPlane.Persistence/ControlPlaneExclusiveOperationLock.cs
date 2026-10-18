// ABOUTME: Coordinates normal API runtime and offline-exclusive maintenance through PostgreSQL.
// ABOUTME: Allows shared runtime leases while reserving last-Owner recovery for exclusive operation.

using Npgsql;

namespace Event.ControlPlane.Persistence;

public sealed class ControlPlaneExclusiveOperationLock(string connectionString)
{
    private const long AdvisoryLockKey = 0x43504F46464C494E;
    private const int CommandTimeoutSeconds = 5;
    private const int CancellationTimeoutMilliseconds = 2_000;

    public Task<ControlPlaneOperationLease?> TryAcquireRuntimeLeaseAsync(
        CancellationToken cancellationToken) =>
        TryAcquireAsync(shared: true, cancellationToken);

    public Task<ControlPlaneOperationLease?> TryAcquireRecoveryLeaseAsync(
        CancellationToken cancellationToken) =>
        TryAcquireAsync(shared: false, cancellationToken);

    private async Task<ControlPlaneOperationLease?> TryAcquireAsync(
        bool shared,
        CancellationToken cancellationToken)
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Pooling = false,
            CommandTimeout = CommandTimeoutSeconds,
            CancellationTimeout = CancellationTimeoutMilliseconds
        };
        var connection = new NpgsqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = shared
                ? "SELECT pg_try_advisory_lock_shared($1)"
                : "SELECT pg_try_advisory_lock($1)";
            command.Parameters.AddWithValue(AdvisoryLockKey);
            var acquired = (bool)(await command.ExecuteScalarAsync(cancellationToken)
                ?? throw new InvalidOperationException("PostgreSQL returned no advisory-lock result."));
            if (acquired)
            {
                return new ControlPlaneOperationLease(connection, AdvisoryLockKey, shared);
            }

            await connection.DisposeAsync();
            return null;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}

public sealed class ControlPlaneOperationLease(
    NpgsqlConnection connection,
    long advisoryLockKey,
    bool shared) : IAsyncDisposable
{
    private int _released;

    public async ValueTask ReleaseAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _released, 1) != 0)
        {
            return;
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = shared
                ? "SELECT pg_advisory_unlock_shared($1)"
                : "SELECT pg_advisory_unlock($1)";
            command.Parameters.AddWithValue(advisoryLockKey);
            if (await command.ExecuteScalarAsync(cancellationToken) is not true)
            {
                throw new InvalidOperationException(
                    "PostgreSQL did not release the Control Plane operation lease.");
            }
        }
        finally
        {
            try
            {
                await connection.CloseAsync();
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }

    public ValueTask DisposeAsync() => ReleaseAsync(CancellationToken.None);
}

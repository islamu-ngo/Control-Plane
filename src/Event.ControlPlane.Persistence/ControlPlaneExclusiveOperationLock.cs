// ABOUTME: Coordinates normal API runtime and offline-exclusive maintenance through PostgreSQL.
// ABOUTME: Allows shared runtime leases while reserving last-Owner recovery for exclusive operation.

using Npgsql;

namespace Event.ControlPlane.Persistence;

public sealed class ControlPlaneExclusiveOperationLock(string connectionString)
{
    private const long AdvisoryLockKey = 0x43504F46464C494E;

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
        var connection = new NpgsqlConnection(connectionString);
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
    private bool _disposed;

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = shared
                ? "SELECT pg_advisory_unlock_shared($1)"
                : "SELECT pg_advisory_unlock($1)";
            command.Parameters.AddWithValue(advisoryLockKey);
            await command.ExecuteScalarAsync();
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }
}

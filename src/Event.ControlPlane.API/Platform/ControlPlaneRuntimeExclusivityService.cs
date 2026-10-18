// ABOUTME: Holds the Control Plane runtime's shared PostgreSQL operation lease for process lifetime.
// ABOUTME: Prevents offline last-Owner recovery from overlapping any live API replica.

using Event.ControlPlane.Persistence;

namespace Event.ControlPlane.API.Platform;

internal sealed class ControlPlaneRuntimeExclusivityService(
    ControlPlaneExclusiveOperationLock operationLock) : IHostedService, IAsyncDisposable
{
    private ControlPlaneOperationLease? _lease;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _lease = await operationLock.TryAcquireRuntimeLeaseAsync(cancellationToken)
            ?? throw new InvalidOperationException(
                "The Control Plane cannot start while offline maintenance holds the exclusive database lease.");
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        ControlPlaneOperationLease? lease = Interlocked.Exchange(ref _lease, null);
        if (lease is not null)
        {
            await lease.ReleaseAsync(cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        ControlPlaneOperationLease? lease = Interlocked.Exchange(ref _lease, null);
        if (lease is not null)
        {
            await lease.DisposeAsync();
        }
    }
}

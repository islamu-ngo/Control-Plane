// ABOUTME: Defines durable claim, heartbeat, and release operations for provisioning work.
// ABOUTME: Keeps operation lease persistence behind an Application-owned port.

using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.Application.Persistence;

public interface IOperationLeaseManager
{
    Task<ProvisioningOperation?> TryClaimNextAsync(
        string leaseOwner,
        DateTimeOffset claimedAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken);

    Task<bool> HeartbeatAsync(
        Guid operationId,
        string leaseOwner,
        DateTimeOffset heartbeatAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken);

    Task<bool> ReleaseAsync(
        Guid operationId,
        string leaseOwner,
        DateTimeOffset releasedAt,
        CancellationToken cancellationToken);
}

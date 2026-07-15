// ABOUTME: Defines the partner-account persistence port for the Control Plane Application layer.
// ABOUTME: Keeps PartnerAccount entity access behind a capability-specific repository boundary.

using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.Persistence;

public interface IPartnerAccountRepository
{
    Task AcquireCapacityLockAsync(Guid partnerAccountId, CancellationToken cancellationToken);
    Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<PartnerAccount?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken);
    Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken);
}

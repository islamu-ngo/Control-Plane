// ABOUTME: Defines the managed-instance provider-resource binding persistence port.
// ABOUTME: Keeps provider resource binding entities behind a repository boundary.

using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.Persistence;

public interface IManagedInstanceProviderResourceBindingRepository
{
    Task<IReadOnlyList<ManagedInstanceProviderResourceBinding>> ListByInstanceAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task AddAsync(
        ManagedInstanceProviderResourceBinding binding,
        CancellationToken cancellationToken);
}

// ABOUTME: Defines the managed-instance provider-resource binding persistence port.
// ABOUTME: Keeps provider resource binding entities behind a repository boundary.

using ControlPlane.Domain.Infrastructure;

namespace ControlPlane.Application.Persistence;

public interface IManagedInstanceProviderResourceBindingRepository
{
    Task<IReadOnlyList<ManagedInstanceProviderResourceBinding>> ListByInstanceAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task AddAsync(
        ManagedInstanceProviderResourceBinding binding,
        CancellationToken cancellationToken);
}

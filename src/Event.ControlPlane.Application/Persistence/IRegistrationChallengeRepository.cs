// ABOUTME: Defines the registration-challenge persistence port for the Application layer.
// ABOUTME: Keeps RegistrationChallenge entities behind a capability-specific repository boundary.

using Event.ControlPlane.Domain.Registration;

namespace Event.ControlPlane.Application.Persistence;

public interface IRegistrationChallengeRepository
{
    Task<RegistrationChallenge?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult<RegistrationChallenge?>(null);
    Task<RegistrationChallenge?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task<RegistrationChallenge?> GetAuthenticatableByInstanceIdAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        GetActiveByInstanceIdAsync(managedEventInstanceId, cancellationToken);
    Task<IReadOnlyList<RegistrationChallenge>> ListCleanupDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RegistrationChallenge>>([]);
    Task AddAsync(RegistrationChallenge challenge, CancellationToken cancellationToken);
}

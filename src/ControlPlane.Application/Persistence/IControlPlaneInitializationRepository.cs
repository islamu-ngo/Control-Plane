// ABOUTME: Defines the Control Plane initialization persistence port for the Application layer.
// ABOUTME: Keeps initialization entity access behind a capability-specific repository boundary.

using ControlPlane.Domain.Accounts;

namespace ControlPlane.Application.Persistence;

public interface IControlPlaneInitializationRepository
{
    Task<ControlPlaneInitialization?> GetAsync(CancellationToken cancellationToken);
    Task<ControlPlaneInitialization> GetForUpdateAsync(CancellationToken cancellationToken);
}

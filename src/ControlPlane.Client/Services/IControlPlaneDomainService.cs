// ABOUTME: Defines the host-provided domain/DNS service contract for shared control-plane components.
// ABOUTME: Keeps domain pages independent from generated clients, BFF hosts, and transport exceptions.

using ControlPlane.Client.Contracts;

namespace ControlPlane.Client.Services;

public interface IControlPlaneDomainService
{
    Task<ControlPlaneResult<ControlPlaneDomainList>> GetDomainsAsync(
        CancellationToken cancellationToken = default);
}

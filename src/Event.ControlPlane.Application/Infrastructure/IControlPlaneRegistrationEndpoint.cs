// ABOUTME: Defines the Application port for the Control Plane registration endpoint.
// ABOUTME: Exposes only the base URI required for managed Event registration.

namespace Event.ControlPlane.Application.Infrastructure;

public interface IControlPlaneRegistrationEndpoint
{
    Uri BaseUri { get; }
}

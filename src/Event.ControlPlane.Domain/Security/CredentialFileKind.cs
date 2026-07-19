// ABOUTME: Classifies the three protected credential file families owned by Control Plane.
// ABOUTME: Keeps cleanup routing closed instead of introducing a generic secret provider.

namespace Event.ControlPlane.Domain.Security;

public enum CredentialFileKind
{
    Connector,
    Machine,
    DeploymentBootstrap
}

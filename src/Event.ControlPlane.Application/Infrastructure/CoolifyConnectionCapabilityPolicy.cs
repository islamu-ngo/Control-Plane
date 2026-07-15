// ABOUTME: Determines whether a validated Coolify connection supports required capabilities.
// ABOUTME: Keeps connection eligibility rules centralized for Application use cases.

using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.Infrastructure;

public static class CoolifyConnectionCapabilityPolicy
{
    public static bool Supports(
        InfrastructureConnection connection,
        params string[] requiredCapabilities)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(requiredCapabilities);
        return connection.Status == InfrastructureConnectionStatus.Enabled
            && connection.LastValidationSucceeded == true
            && !string.IsNullOrWhiteSpace(connection.ProviderVersion)
            && connection.CapabilitySnapshotVersion == CoolifyCapabilityNames.SnapshotVersion
            && connection.CapabilitySnapshotObservedAt is not null
            && requiredCapabilities.Length > 0
            && requiredCapabilities.All(capability =>
                connection.Capabilities.Contains(capability, StringComparer.Ordinal));
    }
}

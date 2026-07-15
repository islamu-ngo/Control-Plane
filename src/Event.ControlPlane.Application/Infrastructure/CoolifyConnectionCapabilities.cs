// ABOUTME: Represents the capability snapshot returned by a validated Coolify connection.
// ABOUTME: Filters supported capabilities by the connection's declared token permissions.

using System.Collections.Frozen;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyConnectionCapabilities
{
    public CoolifyConnectionCapabilities(
        string providerVersion,
        int snapshotVersion,
        IEnumerable<string> supportedValues)
    {
        ProviderVersion = providerVersion;
        SnapshotVersion = snapshotVersion;
        ArgumentNullException.ThrowIfNull(supportedValues);
        SupportedValues = supportedValues.ToFrozenSet(StringComparer.Ordinal);
    }

    public string ProviderVersion { get; }
    public int SnapshotVersion { get; }
    public IReadOnlySet<string> SupportedValues { get; }

    public IReadOnlySet<string> EffectiveFor(
        IReadOnlyCollection<CoolifyTokenPermission> declaredTokenPermissions)
    {
        ArgumentNullException.ThrowIfNull(declaredTokenPermissions);
        return SupportedValues
            .Where(capability => declaredTokenPermissions.Contains(
                CoolifyCapabilityNames.RequiredPermission(capability)))
            .ToFrozenSet(StringComparer.Ordinal);
    }
}

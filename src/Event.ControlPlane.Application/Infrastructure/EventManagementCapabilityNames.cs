// ABOUTME: Defines stable management capability names exposed by Event instances.
// ABOUTME: Provides the immutable known-capability set used by Application validation.

using System.Collections.Frozen;

namespace Event.ControlPlane.Application.Infrastructure;

public static class EventManagementCapabilityNames
{
    public const string InstanceRegistration = "instance.registration";
    public const string InstanceRead = "instance.read";
    public const string InstanceHealthRead = "instance.health.read";
    public const string InstanceVersionRead = "instance.version.read";
    public const string InstanceUpgradePreflight = "instance.upgrade.preflight";
    public const string InstanceUpgradePostflight = "instance.upgrade.postflight";
    public const string DirectionalCredentials = "credentials.directional";
    public const string TenantProvision = "tenant.provision";
    public const string TenantProvisionStatus = "tenant.provision.status";
    public const string TenantProvisionCancel = "tenant.provision.cancel";

    public static readonly IReadOnlySet<string> Known = new[]
    {
        InstanceRegistration,
        InstanceRead,
        InstanceHealthRead,
        InstanceVersionRead,
        InstanceUpgradePreflight,
        InstanceUpgradePostflight,
        DirectionalCredentials,
        TenantProvision,
        TenantProvisionStatus,
        TenantProvisionCancel
    }.ToFrozenSet(StringComparer.Ordinal);
}

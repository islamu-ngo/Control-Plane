// ABOUTME: Names the private cookie, OIDC, policy, and verified administrator claim boundary.
// ABOUTME: Keeps authentication identifiers consistent without importing public Event hosting constants.

namespace Event.ControlPlane.Blazor.Authentication;

public static class ControlPlaneAuthenticationDefaults
{
    internal const int MaximumIdTokenHintLength = 16 * 1024;
    public const string DataProtectionApplicationName = "Event.ControlPlane.Blazor.Bff";
    public const string InstanceAdminPolicy = "control-plane.instance-admin";
    public const string InstanceAdminClaim = "explore:admin:instance";
    public const string DevelopmentCookieName = "event-control-plane-dev";
    public const string ProductionCookieName = "__Host-event-control-plane";
}

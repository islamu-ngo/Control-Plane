// ABOUTME: Defines the resource attributes required by Control Plane authorization catalog entries.
// ABOUTME: Preserves the flags used to describe resource identity, ownership, and lifecycle state.

namespace Event.ControlPlane.Application.Authorization;

[Flags]
public enum ControlPlaneResourceAttributes
{
    None = 0,
    ResourceId = 1,
    PartnerAccountId = 2,
    CustomerAccountId = 4,
    Status = 8
}

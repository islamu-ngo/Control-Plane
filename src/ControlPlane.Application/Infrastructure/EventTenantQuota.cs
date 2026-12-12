// ABOUTME: Represents a named quota and limit assigned to an Event tenant.
// ABOUTME: Keeps plan quota values provider-neutral at the Application boundary.

namespace ControlPlane.Application.Infrastructure;

public sealed record EventTenantQuota(string Key, long Limit);

// ABOUTME: Represents the resolved plan assigned to an Event tenant.
// ABOUTME: Carries the plan key, version, and quota limits used for provisioning.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantPlan(
    string Key,
    Guid VersionId,
    IReadOnlyList<EventTenantQuota> Quotas);

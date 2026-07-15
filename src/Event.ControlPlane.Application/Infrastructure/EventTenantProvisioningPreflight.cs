// ABOUTME: Represents tenant provisioning readiness reported by a managed Event instance.
// ABOUTME: Captures normalized accepted intent, blockers, capacity, and assessment metadata.

using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantProvisioningPreflight(
    int SchemaVersion,
    string ManagementApiVersion,
    string EventVersion,
    Guid ManagedInstanceId,
    Guid? EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string RegistrationState,
    string NormalizedRequestHash,
    string TenantSlug,
    bool Ready,
    bool RequiresSchedulingRevalidation,
    IReadOnlyList<EventTenantProvisioningBlocker> Blockers,
    EventTenantProvisioningCapacity? Capacity,
    EventTenantPlan? ResolvedPlan,
    IReadOnlyList<string> AcceptedModules,
    EventTenantDomainIntent? AcceptedDomain,
    EventTenantBrandingIntent? AcceptedBranding,
    IReadOnlyList<EventTenantResolvedSetting> AcceptedSettings,
    string? CorrelationId,
    DateTimeOffset AssessedAt);

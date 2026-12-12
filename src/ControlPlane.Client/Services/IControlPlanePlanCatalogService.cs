// ABOUTME: Defines read-only tenant-plan catalog operations for public control-plane pages.
// ABOUTME: Keeps plan browsing separate from mutation-capable governance services.

using ControlPlane.Client.Contracts;

namespace ControlPlane.Client.Services;

public interface IControlPlanePlanCatalogService
{
    Task<ControlPlaneResult<ControlPlaneTenantPlanList>> GetPlansAsync(
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneTenantPlanDetail>> GetPlanAsync(
        string key,
        CancellationToken cancellationToken = default);
}

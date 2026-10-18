// ABOUTME: Provides a route catalog for Event control-plane navigation and host registration.
// ABOUTME: Centralizes shared route metadata so embedded and separate hosts do not duplicate route strings.

namespace Event.ControlPlane.Client.Routing;

public sealed class ControlPlaneRouteCatalog : IControlPlaneRouteCatalog
{
    private static readonly ControlPlaneRouteDescriptor[] Routes =
    [
        new(ControlPlaneRouteKeys.Overview, ControlPlaneRoutes.Overview),
        new(ControlPlaneRouteKeys.Fleet, ControlPlaneRoutes.Fleet),
        new(ControlPlaneRouteKeys.Customers, ControlPlaneRoutes.Customers),
        new(ControlPlaneRouteKeys.CustomerDetail, ControlPlaneRoutes.CustomerDetail),
        new(ControlPlaneRouteKeys.Connections, ControlPlaneRoutes.Connections),
        new(ControlPlaneRouteKeys.Deployments, ControlPlaneRoutes.Deployments),
        new(ControlPlaneRouteKeys.Webhooks, ControlPlaneRoutes.Webhooks)
    ];

    private static readonly ControlPlaneRouteDescriptor[] NavigationRoutes =
    [
        new(ControlPlaneRouteKeys.Overview, ControlPlaneRoutes.Overview),
        new(ControlPlaneRouteKeys.Fleet, ControlPlaneRoutes.Fleet),
        new(ControlPlaneRouteKeys.Customers, ControlPlaneRoutes.Customers),
        new(ControlPlaneRouteKeys.Connections, ControlPlaneRoutes.Connections),
        new(ControlPlaneRouteKeys.Deployments, ControlPlaneRoutes.Deployments),
        new(ControlPlaneRouteKeys.Webhooks, ControlPlaneRoutes.Webhooks)
    ];

    private static readonly ControlPlaneRouteDescriptor[] TenantNavigationRoutes = [];

    public string Root => ControlPlaneRoutes.Root;

    public IReadOnlyList<ControlPlaneRouteDescriptor> All => Routes;

    public IReadOnlyList<ControlPlaneRouteDescriptor> Navigation => NavigationRoutes;

    public IReadOnlyList<ControlPlaneRouteDescriptor> TenantNavigation => TenantNavigationRoutes;
}

// ABOUTME: Defines stable keys for Event control-plane routes shared across Blazor hosts.
// ABOUTME: Lets navigation, tests, and future service contracts refer to routes without duplicating paths.

namespace Event.ControlPlane.Client.Routing;

public static class ControlPlaneRouteKeys
{
    public const string Fleet = "fleet";
    public const string Customers = "customers";
    public const string CustomerDetail = "customer-detail";
    public const string Connections = "connections";
    public const string Deployments = "deployments";
    public const string Webhooks = "webhooks";
    public const string Overview = "overview";
}

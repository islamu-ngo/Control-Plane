// ABOUTME: Defines canonical Event control-plane route paths under the instance administration root.
// ABOUTME: Prevents embedded and separate control-plane hosts from drifting on shared route strings.

namespace Event.ControlPlane.Client.Routing;

public static class ControlPlaneRoutes
{
    public const string Root = "/admin/instance";
    public const string Fleet = Root + "/fleet";
    public const string Customers = Root + "/customers";
    public const string CustomerDetail = Root + "/customers/{CustomerId}";
    public const string Connections = Root + "/connections";
    public const string Deployments = Root + "/deployments";
    public const string Webhooks = Root + "/webhooks";
    public const string Overview = Root;

    public static string Customer(Guid customerId) => $"{Customers}/{customerId:D}";
}

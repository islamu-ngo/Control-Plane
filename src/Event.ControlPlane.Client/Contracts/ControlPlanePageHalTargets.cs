// ABOUTME: Defines the exact HAL targets consumed by Control Plane pages.
// ABOUTME: Keeps rendered affordances and dispatched requests on one executable route contract.

namespace Event.ControlPlane.Client.Contracts;

public static class ControlPlanePageHalTargets
{
    public static ControlPlaneHalTarget? ConnectionsCollection(string relation) => relation switch
    {
        ControlPlaneLinkRelations.Create =>
            new(relation, "POST", "/api/infrastructure-connections/coolify"),
        _ => null
    };

    public static ControlPlaneHalTarget? Connection(Guid connectionId, string relation) => relation switch
    {
        ControlPlaneLinkRelations.Validate =>
            new(relation, "POST", $"/api/infrastructure-connections/coolify/{connectionId}/validate"),
        ControlPlaneLinkRelations.RotateCredential =>
            new(relation, "POST", $"/api/infrastructure-connections/coolify/{connectionId}/rotate-credential"),
        ControlPlaneLinkRelations.Disable =>
            new(relation, "POST", $"/api/infrastructure-connections/coolify/{connectionId}/disable"),
        ControlPlaneLinkRelations.Revoke =>
            new(relation, "POST", $"/api/infrastructure-connections/coolify/{connectionId}/revoke"),
        ControlPlaneLinkRelations.Projects =>
            new(relation, "GET", $"/api/infrastructure-connections/coolify/{connectionId}/projects"),
        ControlPlaneLinkRelations.ProjectEnvironments =>
            new(
                relation,
                "GET",
                $"/api/infrastructure-connections/coolify/{connectionId}/projects/{{projectUuid}}/environments",
                Templated: true),
        ControlPlaneLinkRelations.Services =>
            new(relation, "GET", $"/api/infrastructure-connections/coolify/{connectionId}/services"),
        ControlPlaneLinkRelations.RunningDeployments =>
            new(relation, "GET", $"/api/infrastructure-connections/coolify/{connectionId}/running-deployments"),
        ControlPlaneLinkRelations.Servers =>
            new(relation, "GET", $"/api/infrastructure-connections/coolify/{connectionId}/servers"),
        _ => null
    };

    public static ControlPlaneHalTarget? CustomersCollection(string relation) => relation switch
    {
        ControlPlaneLinkRelations.Create => new(relation, "POST", "/api/customers"),
        _ => null
    };

    public static ControlPlaneHalTarget? Customer(Guid customerId, string relation) => relation switch
    {
        ControlPlaneLinkRelations.Update => new(relation, "PUT", $"/api/customers/{customerId}"),
        ControlPlaneLinkRelations.Archive => new(relation, "POST", $"/api/customers/{customerId}/archive"),
        ControlPlaneLinkRelations.Restore => new(relation, "POST", $"/api/customers/{customerId}/restore"),
        _ => null
    };

    public static ControlPlaneHalTarget? DeploymentsCollection(string relation) => relation switch
    {
        ControlPlaneLinkRelations.CreatePreview =>
            new(relation, "POST", "/api/event-deployments/preview"),
        _ => null
    };

    public static ControlPlaneHalTarget? Deployment(Guid deploymentId, string relation) => relation switch
    {
        ControlPlaneLinkRelations.Preview =>
            new(relation, "POST", $"/api/event-deployments/{deploymentId}/preview"),
        ControlPlaneLinkRelations.LatestRevision =>
            new(relation, "GET", $"/api/event-deployments/{deploymentId}/revisions/latest"),
        ControlPlaneLinkRelations.LatestOperation =>
            new(relation, "GET", $"/api/event-deployments/{deploymentId}/operations/latest"),
        _ => null
    };

    public static ControlPlaneHalTarget? Revision(
        Guid deploymentId,
        long revision,
        string relation) => relation switch
    {
        ControlPlaneLinkRelations.Approve =>
            new(relation, "POST", $"/api/event-deployments/{deploymentId}/revisions/{revision}/approve"),
        ControlPlaneLinkRelations.Provision =>
            new(relation, "POST", $"/api/event-deployments/{deploymentId}/revisions/{revision}/provision"),
        _ => null
    };

    public static ControlPlaneHalTarget? Operation(Guid operationId, string relation) => relation switch
    {
        ControlPlaneLinkRelations.Self =>
            new(relation, "GET", $"/api/operations/{operationId}"),
        ControlPlaneLinkRelations.Cancel =>
            new(relation, "POST", $"/api/operations/{operationId}/cancel"),
        _ => null
    };

    public static ControlPlaneHalTarget? Fleet(string relation) => relation switch
    {
        ControlPlaneLinkRelations.Bootstrap => new(relation, "POST", "/api/partners/bootstrap"),
        ControlPlaneLinkRelations.UpdateCapacity => new(relation, "POST", "/api/partners/capacity-policy"),
        _ => null
    };

    public static ControlPlaneHalTarget? ManagedInstance(Guid instanceId, string relation) => relation switch
    {
        ControlPlaneLinkRelations.IssueRegistrationChallenge =>
            new(relation, "POST", $"/api/managed-event-instances/{instanceId}/registration-challenges"),
        ControlPlaneLinkRelations.RefreshStatus =>
            new(relation, "POST", $"/api/managed-event-instances/{instanceId}/status:refresh"),
        ControlPlaneLinkRelations.Restart =>
            new(relation, "POST", $"/api/managed-event-instances/{instanceId}/restart"),
        ControlPlaneLinkRelations.Redeploy =>
            new(relation, "POST", $"/api/managed-event-instances/{instanceId}/redeploy"),
        _ => null
    };

    public static ControlPlaneHalTarget? WebhookPublication(Guid publicationId, string relation) => relation switch
    {
        ControlPlaneLinkRelations.Retry =>
            new(relation, "POST", $"/api/webhooks/publications/{publicationId}/retry"),
        ControlPlaneLinkRelations.Resolve =>
            new(relation, "POST", $"/api/webhooks/publications/{publicationId}/resolve"),
        _ => null
    };
}

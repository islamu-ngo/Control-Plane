// ABOUTME: Shapes Event deployment, revision, and preview responses with server-authoritative HAL links.
// ABOUTME: Advertises deployment mutations only when lifecycle state allows their authorization candidates.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.API.Deployments;

public sealed record EventDeploymentResource(
    Guid Id,
    Guid CustomerAccountId,
    Guid InfrastructureConnectionId,
    string DisplayName,
    EventDeploymentStatus Status,
    long DesiredStateVersion,
    EventDeploymentSpecification Specification,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static EventDeploymentResource From(EventDeploymentView deployment)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new($"/api/event-deployments/{deployment.Id}", "GET"),
            ["latest-revision"] = new(
                $"/api/event-deployments/{deployment.Id}/revisions/latest",
                "GET"),
            ["latest-operation"] = new(
                $"/api/event-deployments/{deployment.Id}/operations/latest",
                "GET")
        };
        if (deployment.Status != EventDeploymentStatus.Archived)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Preview,
                $"/api/event-deployments/{deployment.Id}/preview",
                HttpMethods.Post,
                "event_deployment_preview",
                resourceFacts: new CerbosResourceFacts(
                    deployment.Id,
                    CustomerAccountId: deployment.CustomerAccountId,
                    Status: deployment.Status.ToString()));
        }

        return new(
            deployment.Id,
            deployment.CustomerAccountId,
            deployment.InfrastructureConnectionId,
            deployment.DisplayName,
            deployment.Status,
            deployment.DesiredStateVersion,
            deployment.Specification,
            deployment.CreatedAt,
            deployment.UpdatedAt,
            links);
    }

    internal static IReadOnlyDictionary<string, ControlPlaneHalLink> CollectionLinks()
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/event-deployments", "GET")
        };
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.CreatePreview,
            "/api/event-deployments/preview",
            HttpMethods.Post,
            "event_deployment_preview");
        return links;
    }
}

public sealed record EventDeploymentRevisionResource(
    Guid Id,
    Guid DeploymentId,
    long Revision,
    EventDeploymentRevisionStatus Status,
    string SpecificationHash,
    string PreviewHash,
    bool HasBlockedSteps,
    DeploymentPreviewDocument Preview,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ApprovedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static EventDeploymentRevisionResource From(EventDeploymentRevisionView revision)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(
                $"/api/event-deployments/{revision.DeploymentId}/revisions/{revision.Revision}",
                "GET")
        };
        if (revision.Status == EventDeploymentRevisionStatus.Draft && !revision.HasBlockedSteps)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Approve,
                $"/api/event-deployments/{revision.DeploymentId}/revisions/{revision.Revision}/approve",
                HttpMethods.Post,
                "event_deployment_revision",
                resourceFacts: new CerbosResourceFacts(
                    revision.Id,
                    Status: revision.Status.ToString()));
        }
        else if (revision.Status == EventDeploymentRevisionStatus.Approved
                 && revision.CanProvision)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Provision,
                $"/api/event-deployments/{revision.DeploymentId}/revisions/{revision.Revision}/provision",
                HttpMethods.Post,
                "event_deployment_revision",
                resourceFacts: new CerbosResourceFacts(
                    revision.Id,
                    Status: revision.Status.ToString()));
        }

        return new(
            revision.Id,
            revision.DeploymentId,
            revision.Revision,
            revision.Status,
            revision.SpecificationHash,
            revision.PreviewHash,
            revision.HasBlockedSteps,
            revision.Preview,
            revision.CreatedAt,
            revision.ApprovedAt,
            links);
    }
}

public sealed record EventDeploymentPreviewResource(
    EventDeploymentResource Deployment,
    EventDeploymentRevisionResource Revision)
{
    public static EventDeploymentPreviewResource From(EventDeploymentPreviewResult result) =>
        new(
            EventDeploymentResource.From(result.Deployment),
            EventDeploymentRevisionResource.From(result.Revision));
}

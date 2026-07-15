// ABOUTME: Exposes partner-scoped Event deployment preview, revision read, and approval endpoints.
// ABOUTME: Accepts one strict typed specification and advertises approval only for unblocked draft revisions.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.API.Operations;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Application.Features.Operations;
using Microsoft.AspNetCore.Mvc;
using MediatR;

namespace Event.ControlPlane.API.Deployments;

public static class EventDeploymentEndpointExtensions
{
    public static WebApplication MapEventDeploymentEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/event-deployments")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithTags("Event Deployments");

        group.MapGet("", async (
                int? pageNumber,
                int? pageSize,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ListEventDeploymentsQuery(
                        pageNumber ?? PageRequest.DefaultPageNumber,
                        pageSize ?? PageRequest.DefaultPageSize),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ControlPlanePagedResource<EventDeploymentResource>.From(
                        value,
                        EventDeploymentResource.From,
                        CollectionLinks())));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("ListEventDeployments")
            .WithSummary("Lists Event deployments owned by the active partner")
            .Produces<ControlPlanePagedResource<EventDeploymentResource>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/preview", async (
                CreateEventDeploymentPreviewRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new CreateEventDeploymentPreviewCommand(
                        request.CustomerAccountId,
                        request.InfrastructureConnectionId,
                        request.DisplayName,
                        request.Specification?.ToInput()),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Created(
                    $"/api/event-deployments/{value.Deployment.Id}",
                    EventDeploymentPreviewResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.CreatePreview, HttpMethods.Post)
            .WithName("CreateEventDeploymentPreview")
            .WithSummary("Creates an Event deployment draft and deterministic preview")
            .Produces<EventDeploymentPreviewResource>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{deploymentId:guid}/preview", async (
                Guid deploymentId,
                UpdateEventDeploymentPreviewRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new UpdateEventDeploymentPreviewCommand(
                        deploymentId,
                        request.Specification?.ToInput()),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    EventDeploymentPreviewResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Preview, HttpMethods.Post)
            .WithName("UpdateEventDeploymentPreview")
            .WithSummary("Creates a new deterministic preview revision for an Event deployment")
            .Produces<EventDeploymentPreviewResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{deploymentId:guid}/revisions/{revision:long}/approve", async (
                Guid deploymentId,
                long revision,
                ApproveEventDeploymentRevisionRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ApproveEventDeploymentRevisionCommand(
                        deploymentId,
                        revision,
                        request.SpecificationHash,
                        request.PreviewHash),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    EventDeploymentRevisionResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Approve, HttpMethods.Post)
            .WithName("ApproveEventDeploymentRevision")
            .WithSummary("Approves the current unblocked Event deployment preview revision")
            .Produces<EventDeploymentRevisionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{deploymentId:guid}/revisions/{revision:long}/provision", async (
                Guid deploymentId,
                long revision,
                ProvisionEventDeploymentRequest request,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ProvisionApprovedRevisionCommand(
                        deploymentId,
                        revision,
                        request.SpecificationHash,
                        request.PreviewHash,
                        idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Accepted(
                    $"/api/operations/{value.Id}",
                    ProvisioningOperationResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Provision, HttpMethods.Post)
            .WithName("ProvisionEventDeploymentRevision")
            .WithSummary("Schedules the current exact approved deployment revision")
            .Produces<ProvisioningOperationResource>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{deploymentId:guid}", async (
                Guid deploymentId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetEventDeploymentQuery(deploymentId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    EventDeploymentResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetEventDeployment")
            .WithSummary("Gets a partner-owned Event deployment draft")
            .Produces<EventDeploymentResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{deploymentId:guid}/revisions/{revision:long}", async (
                Guid deploymentId,
                long revision,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetEventDeploymentRevisionQuery(deploymentId, revision),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    EventDeploymentRevisionResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetEventDeploymentRevision")
            .WithSummary("Gets an immutable Event deployment preview revision")
            .Produces<EventDeploymentRevisionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{deploymentId:guid}/revisions/latest", async (
                Guid deploymentId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetLatestEventDeploymentRevisionQuery(deploymentId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    EventDeploymentRevisionResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetLatestEventDeploymentRevision")
            .WithSummary("Gets the current Event deployment preview revision")
            .Produces<EventDeploymentRevisionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> CollectionLinks()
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

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateEventDeploymentPreviewRequest
{
    public required Guid CustomerAccountId { get; init; }
    public required Guid InfrastructureConnectionId { get; init; }
    public required string DisplayName { get; init; }
    public required EventDeploymentSpecificationRequest? Specification { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateEventDeploymentPreviewRequest
{
    public required EventDeploymentSpecificationRequest? Specification { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ApproveEventDeploymentRevisionRequest
{
    public required string SpecificationHash { get; init; }
    public required string PreviewHash { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ProvisionEventDeploymentRequest
{
    public required string SpecificationHash { get; init; }
    public required string PreviewHash { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EventDeploymentSpecificationRequest
{
    public required int SchemaVersion { get; init; }
    public required EventDeploymentMode EventDeploymentMode { get; init; }
    public required InfrastructurePlacement InfrastructurePlacement { get; init; }
    public required EventReleaseChannel ReleaseChannel { get; init; }
    public required string EventVersion { get; init; }
    public required Uri PublicBaseUri { get; init; }
    public required string TenantHostname { get; init; }
    public string? AdminHostname { get; init; }
    public required string TargetServerUuid { get; init; }
    public string? ExistingProjectUuid { get; init; }
    public required EventResourceProfile ResourceProfile { get; init; }
    public required EventKeycloakMode KeycloakMode { get; init; }
    public Uri? ExternalKeycloakEndpoint { get; init; }
    public string? ExternalKeycloakRealm { get; init; }
    public required EventStorageMode StorageMode { get; init; }
    public Uri? ExternalStorageEndpoint { get; init; }
    public required EventEmailMode EmailMode { get; init; }
    public string? SmtpHost { get; init; }
    public int? SmtpPort { get; init; }
    public required EventBackupProfile BackupProfile { get; init; }
    public required EventSecretReferencesRequest? Secrets { get; init; }

    public EventDeploymentSpecificationInput ToInput() =>
        new(
            SchemaVersion,
            EventDeploymentMode,
            InfrastructurePlacement,
            ReleaseChannel,
            EventVersion,
            PublicBaseUri,
            TenantHostname,
            AdminHostname,
            TargetServerUuid,
            ExistingProjectUuid,
            ResourceProfile,
            KeycloakMode,
            ExternalKeycloakEndpoint,
            ExternalKeycloakRealm,
            StorageMode,
            ExternalStorageEndpoint,
            EmailMode,
            SmtpHost,
            SmtpPort,
            BackupProfile,
            Secrets?.ToInput());
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EventSecretReferencesRequest
{
    public required string DatabaseCredentials { get; init; }
    public required string SetupToken { get; init; }
    public required string KeycloakClientSecret { get; init; }
    public string? KeycloakAdmin { get; init; }
    public string? KeycloakDatabase { get; init; }
    public string? ObjectStorage { get; init; }
    public string? Smtp { get; init; }
    public string? Redis { get; init; }

    public EventSecretReferencesInput ToInput() =>
        new(
            DatabaseCredentials,
            SetupToken,
            KeycloakClientSecret,
            KeycloakAdmin,
            KeycloakDatabase,
            ObjectStorage,
            Smtp,
            Redis);
}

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

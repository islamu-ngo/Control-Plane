// ABOUTME: Exposes partner-scoped Event deployment preview, revision, and provisioning operations through MVC.
// ABOUTME: Preserves the frozen deployment HTTP contract while dispatching every action through MediatR.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Operations;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Application.Features.Operations;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Deployments;

[ApiController]
[ApiVersionNeutral]
[Route("api/event-deployments")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
[Tags("Event Deployments")]
public sealed class EventDeploymentController(ISender sender) : ControllerBase
{
    [HttpGet("", Name = "ListEventDeployments")]
    [EndpointSummary("Lists Event deployments owned by the active partner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ControlPlanePagedResource<EventDeploymentResource>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> List(
        [FromQuery] int? pageNumber,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListEventDeploymentsQuery(
                pageNumber ?? PageRequest.DefaultPageNumber,
                pageSize ?? PageRequest.DefaultPageSize),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ControlPlanePagedResource<EventDeploymentResource>.From(
                value,
                EventDeploymentResource.From,
                EventDeploymentResource.CollectionLinks())));
    }

    [HttpPost("preview", Name = "CreateEventDeploymentPreview")]
    [EndpointSummary("Creates an Event deployment draft and deterministic preview")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(EventDeploymentPreviewResource), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.CreatePreview, "POST")]
    public async Task<ActionResult> CreatePreview(
        [FromBody] CreateEventDeploymentPreviewRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateEventDeploymentPreviewCommand(
                request.CustomerAccountId,
                request.InfrastructureConnectionId,
                request.DisplayName,
                request.Specification?.ToInput()),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Created(
            $"/api/event-deployments/{value.Deployment.Id}",
            EventDeploymentPreviewResource.From(value)));
    }

    [HttpPost("{deploymentId:guid}/preview", Name = "UpdateEventDeploymentPreview")]
    [EndpointSummary("Creates a new deterministic preview revision for an Event deployment")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(EventDeploymentPreviewResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Preview, "POST")]
    public async Task<ActionResult> UpdatePreview(
        [FromRoute] Guid deploymentId,
        [FromBody] UpdateEventDeploymentPreviewRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new UpdateEventDeploymentPreviewCommand(
                deploymentId,
                request.Specification?.ToInput()),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            EventDeploymentPreviewResource.From(value)));
    }

    [HttpPost(
        "{deploymentId:guid}/revisions/{revision:long}/approve",
        Name = "ApproveEventDeploymentRevision")]
    [EndpointSummary("Approves the current unblocked Event deployment preview revision")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(EventDeploymentRevisionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Approve, "POST")]
    public async Task<ActionResult> ApproveRevision(
        [FromRoute] Guid deploymentId,
        [FromRoute] long revision,
        [FromBody] ApproveEventDeploymentRevisionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ApproveEventDeploymentRevisionCommand(
                deploymentId,
                revision,
                request.SpecificationHash,
                request.PreviewHash),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            EventDeploymentRevisionResource.From(value)));
    }

    [HttpPost(
        "{deploymentId:guid}/revisions/{revision:long}/provision",
        Name = "ProvisionEventDeploymentRevision")]
    [EndpointSummary("Schedules the current exact approved deployment revision")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ProvisioningOperationResource), StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Provision, "POST")]
    public async Task<ActionResult> ProvisionRevision(
        [FromRoute] Guid deploymentId,
        [FromRoute] long revision,
        [FromBody] ProvisionEventDeploymentRequest request,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ProvisionApprovedRevisionCommand(
                deploymentId,
                revision,
                request.SpecificationHash,
                request.PreviewHash,
                idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Accepted(
            $"/api/operations/{value.Id}",
            ProvisioningOperationResource.From(value)));
    }

    [HttpGet("{deploymentId:guid}", Name = "GetEventDeployment")]
    [EndpointSummary("Gets a partner-owned Event deployment draft")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(EventDeploymentResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> Get(
        [FromRoute] Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetEventDeploymentQuery(deploymentId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            EventDeploymentResource.From(value)));
    }

    [HttpGet(
        "{deploymentId:guid}/revisions/{revision:long}",
        Name = "GetEventDeploymentRevision")]
    [EndpointSummary("Gets an immutable Event deployment preview revision")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(EventDeploymentRevisionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> GetRevision(
        [FromRoute] Guid deploymentId,
        [FromRoute] long revision,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetEventDeploymentRevisionQuery(deploymentId, revision),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            EventDeploymentRevisionResource.From(value)));
    }

    [HttpGet(
        "{deploymentId:guid}/revisions/latest",
        Name = "GetLatestEventDeploymentRevision")]
    [EndpointSummary("Gets the current Event deployment preview revision")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(EventDeploymentRevisionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> GetLatestRevision(
        [FromRoute] Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetLatestEventDeploymentRevisionQuery(deploymentId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            EventDeploymentRevisionResource.From(value)));
    }

    [HttpGet(
        "{deploymentId:guid}/operations/latest",
        Name = "GetLatestEventDeploymentOperation")]
    [EndpointSummary("Gets the latest direct provisioning operation for an Event deployment")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ProvisioningOperationResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> GetLatestOperation(
        [FromRoute] Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetLatestDeploymentProvisioningOperationQuery(deploymentId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ProvisioningOperationResource.From(value)));
    }
}

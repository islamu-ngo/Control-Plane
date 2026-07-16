// ABOUTME: Exposes governed support-grant administration through human-only MVC actions.
// ABOUTME: Preserves audit-backed commands, paging, and state-derived HAL without impersonation.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Support;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Support;

[ApiController]
[ApiVersionNeutral]
[Route("api/support-grants")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
[Tags("Support Grants")]
public sealed class SupportGrantController(ISender sender) : ControllerBase
{
    [HttpPost("", Name = "CreateSupportGrant")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy)]
    [EndpointSummary("Creates one time-bounded managed-instance support grant")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(SupportGrantResource), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Create, "POST")]
    public async Task<ActionResult> Create(
        [FromBody] CreateSupportGrantRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(request.ToCommand(), cancellationToken);
        return result.ToActionResult(value => TypedResults.Created(
            $"/api/support-grants/{value.Id:D}",
            SupportGrantResource.From(value)));
    }

    [HttpGet("", Name = "ListSupportGrants")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy)]
    [EndpointSummary("Lists bounded support grants owned by the active partner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ControlPlanePagedResource<SupportGrantResource>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult> List(
        [FromQuery] Guid? managedEventInstanceId,
        [FromQuery] int? pageNumber,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListSupportGrantsQuery(
                managedEventInstanceId,
                pageNumber ?? PageRequest.DefaultPageNumber,
                pageSize ?? PageRequest.DefaultPageSize),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ControlPlanePagedResource<SupportGrantResource>.From(
                value,
                SupportGrantResource.From,
                SupportGrantResource.CollectionLinks())));
    }

    [HttpGet("{supportGrantId:guid}", Name = "GetSupportGrant")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy)]
    [EndpointSummary("Gets one support grant owned by the active partner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(SupportGrantResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult> Get(
        [FromRoute] Guid supportGrantId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetSupportGrantQuery(supportGrantId), cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(SupportGrantResource.From(value)));
    }

    [HttpPost("{supportGrantId:guid}/revoke", Name = "RevokeSupportGrant")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy)]
    [EndpointSummary("Revokes one active support grant")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(SupportGrantResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Revoke, "POST")]
    public async Task<ActionResult> Revoke(
        [FromRoute] Guid supportGrantId,
        [FromBody] RevokeSupportGrantRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RevokeSupportGrantCommand(supportGrantId, request.Reason),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(SupportGrantResource.From(value)));
    }
}

// ABOUTME: Exposes human-administrator webhook publication reads, retries, and explicit resolutions.
// ABOUTME: Dispatches every operation through MediatR and returns only redacted HAL resources.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Webhooks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Webhooks;

[ApiController]
[ApiVersionNeutral]
[Route("api/webhooks/publications")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
[Tags("Webhooks")]
public sealed class OutboundWebhookPublicationController(ISender sender) : ControllerBase
{
    [HttpGet("", Name = "ListOutboundWebhookPublications")]
    [EndpointSummary("Lists bounded outbound webhook publication evidence")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ControlPlanePagedResource<OutboundWebhookPublicationResource>), StatusCodes.Status200OK, "application/json")]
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
            new ListOutboundWebhookPublicationsQuery(
                pageNumber ?? PageRequest.DefaultPageNumber,
                pageSize ?? PageRequest.DefaultPageSize),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ControlPlanePagedResource<OutboundWebhookPublicationResource>.From(
                value,
                OutboundWebhookPublicationResource.From,
                OutboundWebhookPublicationResource.CollectionLinks())));
    }

    [HttpGet("{publicationId:guid}", Name = "GetOutboundWebhookPublication")]
    [EndpointSummary("Gets bounded outbound webhook publication evidence")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(OutboundWebhookPublicationResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> Get(Guid publicationId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetOutboundWebhookPublicationQuery(publicationId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            OutboundWebhookPublicationResource.From(value)));
    }

    [HttpPost("{publicationId:guid}/retry", Name = "RetryOutboundWebhookPublication")]
    [EndpointSummary("Retries one unresolved dead-letter publication after lookup")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(OutboundWebhookPublicationResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Retry, "POST")]
    public async Task<ActionResult> Retry(Guid publicationId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RetryOutboundWebhookPublicationCommand(publicationId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            OutboundWebhookPublicationResource.From(value)));
    }

    [HttpPost("{publicationId:guid}/resolve", Name = "ResolveOutboundWebhookPublication")]
    [EndpointSummary("Resolves one dead-letter publication with an operator reason")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(OutboundWebhookPublicationResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Resolve, "POST")]
    public async Task<ActionResult> Resolve(
        Guid publicationId,
        [FromBody] ResolveOutboundWebhookPublicationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ResolveOutboundWebhookPublicationCommand(publicationId, request.Reason),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            OutboundWebhookPublicationResource.From(value)));
    }
}

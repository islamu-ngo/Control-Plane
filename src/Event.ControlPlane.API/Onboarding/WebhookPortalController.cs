// ABOUTME: Exposes short-lived owner-scoped Svix App Portal access through MVC.
// ABOUTME: Preserves partner authorization, no-store caching, bounded provider failures, rate limits, and timeouts.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Webhooks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Onboarding;

[ApiController]
[ApiVersionNeutral]
[Route("api/webhooks")]
[Tags("Outbound Webhooks")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)]
public sealed class WebhookPortalController(ISender sender) : ControllerBase
{
    [HttpPost("portal-access", Name = "CreateWebhookPortalAccess")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.ManageWebhooks, "POST")]
    [EndpointSummary("Creates short-lived owner-scoped Svix App Portal access")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(WebhookPortalAccessResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> CreatePortalAccess(CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateWebhookPortalAccessCommand(),
            cancellationToken);
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        return result.ToActionResult(value => TypedResults.Ok(
            new WebhookPortalAccessResource(value.Url, value.ExpiresAt)));
    }
}

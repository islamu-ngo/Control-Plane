// ABOUTME: Exposes partner-owned managed tenant binding reads through a thin MVC action.
// ABOUTME: Returns only reference-safe tenant fulfillment data and HAL navigation links.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.Onboarding;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Onboarding;

[ApiController]
[ApiVersionNeutral]
[Route("api/managed-tenant-bindings")]
[Tags("Managed Tenant Bindings")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)]
public sealed class ManagedTenantBindingController(ISender sender) : ControllerBase
{
    [HttpGet("{bindingId:guid}", Name = "GetManagedTenantBinding")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy)]
    [EndpointSummary("Gets one reference-only Event managed tenant binding")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ManagedTenantBindingResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Get(
        [FromRoute] Guid bindingId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetManagedTenantBindingQuery(bindingId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ManagedTenantBindingResource.From(value)));
    }
}

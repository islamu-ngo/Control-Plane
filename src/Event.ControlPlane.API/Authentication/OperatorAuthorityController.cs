// ABOUTME: Exposes the private operator authority projection through a thin MVC query action.
// ABOUTME: Returns normalized authorization state without bearer tokens or provider payloads.

using Asp.Versioning;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.OperatorAuthority;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Authentication;

[ApiController]
[ApiVersionNeutral]
[Route("api/operator/authority")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
[Tags("Operators")]
public sealed class OperatorAuthorityController(ISender sender) : ControllerBase
{
    [HttpGet("", Name = "GetOperatorAuthority")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy)]
    [EndpointSummary("Gets the authenticated operator authority projection")]
    [EndpointDescription("Returns normalized server-verified authority without identity-provider payloads.")]
    [ProducesResponseType(typeof(OperatorAuthorityResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult> Get(CancellationToken cancellationToken)
    {
        var authority = await sender.Send(new GetOperatorAuthorityQuery(), cancellationToken);
        return new ControlPlaneHttpActionResult(TypedResults.Ok(new OperatorAuthorityResponse(
            authority.IsInstanceAdmin,
            authority.AdminTenantIds,
            authority.AdminOrganizationIds)));
    }
}

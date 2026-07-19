// ABOUTME: Exposes the authenticated one-time initialization ceremony through MVC.
// ABOUTME: Dispatches secret-safe bootstrap requests and preserves open-only HAL affordances.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.Initialization;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Initialization;

[ApiController]
[ApiVersionNeutral]
[Route("api/initialization")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanBootstrapPolicy)]
[Tags("Initialization")]
public sealed class ControlPlaneInitializationController(ISender sender) : ControllerBase
{
    [HttpGet("", Name = "GetControlPlaneInitialization")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.RegistrationRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Gets the authenticated Control Plane initialization state")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ControlPlaneInitializationResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult> Get(CancellationToken cancellationToken)
    {
        var isOpen = await sender.Send(new GetControlPlaneInitializationQuery(), cancellationToken);
        return new ControlPlaneHttpActionResult(TypedResults.Ok(
            ControlPlaneInitializationResource.From(isOpen)));
    }

    [HttpPost("proof", Name = "IssueBootstrapProof")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.RegistrationRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [EndpointSummary("Issues a short-lived subject-bound bootstrap proof")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(BootstrapProofResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status504GatewayTimeout, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.IssueBootstrapProof, "POST")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult> IssueProof(
        [FromBody] IssueBootstrapProofRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new IssueBootstrapProofCommand(
                request.DeploymentSecret?.AsMemory() ?? ReadOnlyMemory<char>.Empty),
            cancellationToken);
        return new ControlPlaneHttpActionResult(BootstrapHttpResults.Issue(result));
    }

    [HttpPost("owner", Name = "ClaimFirstOwner")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.RegistrationRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [EndpointSummary("Consumes a bootstrap proof and claims the first Owner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(BootstrapClaimResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status410Gone, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status504GatewayTimeout, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.ClaimFirstOwner, "POST")]
    public async Task<ActionResult> ClaimOwner(
        [FromBody] ClaimFirstOwnerRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ClaimFirstOwnerCommand(request.Proof?.AsMemory() ?? ReadOnlyMemory<char>.Empty),
            cancellationToken);
        return new ControlPlaneHttpActionResult(BootstrapHttpResults.Claim(result));
    }

    [HttpPost("secret", Name = "RotateBootstrapSecret")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.RegistrationRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [EndpointSummary("Rotates the deployment bootstrap secret while initialization is open")]
    [EndpointDescription("")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status504GatewayTimeout, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.RotateBootstrapSecret, "POST")]
    public async Task<ActionResult> RotateSecret(
        [FromBody] RotateBootstrapSecretRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RotateBootstrapSecretCommand(
                request.CurrentSecret?.AsMemory() ?? ReadOnlyMemory<char>.Empty,
                request.ReplacementSecret?.AsMemory() ?? ReadOnlyMemory<char>.Empty),
            cancellationToken);
        return new ControlPlaneHttpActionResult(BootstrapHttpResults.Rotate(result));
    }
}

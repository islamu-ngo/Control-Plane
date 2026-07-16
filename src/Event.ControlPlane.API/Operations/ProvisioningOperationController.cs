// ABOUTME: Exposes provisioning operation reads and cancellation through thin MVC actions.
// ABOUTME: Preserves support-grant reads, human authorization, polling, and accepted status links.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.API.Support;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Features.Support;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Operations;

[ApiController]
[ApiVersionNeutral]
[Route("api/operations")]
[Tags("Provisioning Operations")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
public sealed class ProvisioningOperationController(ISender sender) : ControllerBase
{
    [HttpGet("{operationId:guid}", Name = "GetProvisioningOperation")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy)]
    [EndpointSummary("Gets a partner-owned provisioning operation")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ProvisioningOperationResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Get(
        [FromRoute] Guid operationId,
        [FromHeader(Name = SupportGrantHeaders.HeaderName)] Guid? supportGrantId,
        CancellationToken cancellationToken)
    {
        if (supportGrantId is { } grantId)
        {
            var grantUse = await sender.Send(
                new AuthorizeSupportGrantOperationReadCommand(grantId, operationId),
                cancellationToken);
            if (!grantUse.IsSuccess)
            {
                return grantUse.ToActionResult(_ => TypedResults.NoContent());
            }
        }

        var result = await sender.Send(
            new GetProvisioningOperationQuery(operationId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ProvisioningOperationResource.From(value)));
    }

    [HttpPost("{operationId:guid}/cancel", Name = "CancelProvisioningOperation")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Cancel, "POST")]
    [EndpointSummary("Cancels an operation only while its operation-specific pre-effect policy permits")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ProvisioningOperationResource), StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Cancel(
        [FromRoute] Guid operationId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RequestProvisioningOperationCancellationCommand(operationId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Accepted(
            $"/api/operations/{value.Id}",
            ProvisioningOperationResource.From(value)));
    }
}

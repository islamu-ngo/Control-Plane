// ABOUTME: Exposes read-only provider reconciliation and bounded snapshot history through MVC.
// ABOUTME: Persists local evidence without granting raw Coolify mutation authority.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.ManagedInstances;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.ManagedInstances;

[ApiController]
[ApiVersionNeutral]
[Route("api/managed-event-instances")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
[Tags("Managed Event Instances")]
public sealed class ProviderReconciliationController(ISender sender) : ControllerBase
{
    [HttpPost("{managedEventInstanceId:guid}/provider:reconcile", Name = "ReconcileManagedInstanceProvider")]
    [EndpointSummary("Persists bounded read-only Coolify desired-versus-observed evidence")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ProviderReconciliationResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.ReconcileProvider, "POST")]
    public async Task<ActionResult> Reconcile(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ReconcileManagedInstanceProviderCommand(managedEventInstanceId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ProviderReconciliationResource.From(value)));
    }

    [HttpGet("{managedEventInstanceId:guid}/provider-reconciliations", Name = "GetProviderReconciliationHistory")]
    [EndpointSummary("Gets bounded provider reconciliation snapshot history")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ProviderReconciliationHistoryResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> History(
        Guid managedEventInstanceId,
        [FromQuery] int? maximumCount,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetProviderReconciliationHistoryQuery(managedEventInstanceId, maximumCount ?? 20),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ProviderReconciliationHistoryResource.From(value)));
    }
}

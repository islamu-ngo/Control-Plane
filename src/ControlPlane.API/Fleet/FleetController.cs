// ABOUTME: Exposes the bounded attributed fleet projection through a thin MVC action.
// ABOUTME: Preserves human-operator authorization, filters, paging defaults, and MediatR dispatch.

using Asp.Versioning;
using ControlPlane.API.Authentication;
using ControlPlane.API.Platform;
using ControlPlane.API.Results;
using ControlPlane.Application.Features.Fleet;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Observability;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace ControlPlane.API.Fleet;

[ApiController]
[ApiVersionNeutral]
[Route("api/fleet")]
[Tags("Fleet")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
public sealed class FleetController(ISender sender) : ControllerBase
{
    [HttpGet("", Name = "GetFleetOperations")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Gets the bounded attributed fleet operations projection")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(FleetOperationsResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Get(
        Guid? customerAccountId,
        InstanceRegistrationState? registrationState,
        EventDeploymentMode? eventDeploymentMode,
        InstanceHealthState? healthState,
        FleetProviderState? providerState,
        bool? hasOpenIncident,
        FleetFreshnessState? freshnessState,
        FleetSort? sort,
        int? pageNumber,
        int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetFleetOperationsQuery(
            customerAccountId,
            registrationState,
            eventDeploymentMode,
            healthState,
            providerState,
            hasOpenIncident,
            freshnessState,
            sort ?? FleetSort.UpdatedDescending,
            pageNumber ?? 1,
            pageSize ?? 50), cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(FleetOperationsResource.From(value)));
    }
}

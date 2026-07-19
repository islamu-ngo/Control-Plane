// ABOUTME: Exposes the active installation partner context and finite capacity policy over MVC.
// ABOUTME: Keeps human-operator authorization, HAL affordances, and MediatR dispatch at the transport edge.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.Partners;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Partners;

[ApiController]
[ApiVersionNeutral]
[Route("api/partners")]
[Tags("Partners")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
public sealed class PartnerController(
    ISender sender,
    IHostEnvironment environment) : ControllerBase
{
    [HttpGet("", Name = "GetPartnerAccountContext")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Gets the active installation partner context")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(PartnerAccountContextResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult> GetContext(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetPartnerAccountContextQuery(), cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            PartnerAccountContextResource.From(value, environment.IsDevelopment())));
    }

    [HttpPost("bootstrap", Name = "BootstrapPartnerAccount")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Bootstrap, "POST")]
    [EndpointSummary("Bootstraps a Development-only installation partner account")]
    [EndpointDescription(
        "Development only. Production partner identity is reconciled deterministically by MigrationService.")]
    [ProducesResponseType(typeof(PartnerAccountView), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult> Bootstrap(
        [FromBody] BootstrapPartnerAccountRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new BootstrapPartnerAccountCommand(request.DisplayName),
            cancellationToken);
        return result.ToActionResult(TypedResults.Ok);
    }

    [HttpGet("current", Name = "GetCurrentPartnerAccount")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Gets the installation partner account")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(PartnerAccountView), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult> GetCurrent(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetCurrentPartnerAccountQuery(), cancellationToken);
        return result.ToActionResult(TypedResults.Ok);
    }

    [HttpPost("capacity-policy", Name = "UpdateControlPlaneCapacityPolicy")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.UpdateCapacity, "POST")]
    [EndpointSummary("Updates finite private fleet ceilings for the active partner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(PartnerAccountView), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult> UpdateCapacityPolicy(
        [FromBody] UpdateControlPlaneCapacityPolicyRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new UpdateControlPlaneCapacityPolicyCommand(
                request.ExpectedRevision,
                request.MaximumActiveCustomers,
                request.MaximumManagedInstancesPerCustomer,
                request.MaximumActiveOperations,
                request.MaximumActiveOnboardingPerCustomer,
                request.MaximumProviderProfilesPerCustomer,
                request.MaximumActiveOperationsPerDeployment),
            cancellationToken);
        return result.ToActionResult(TypedResults.Ok);
    }
}

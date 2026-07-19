// ABOUTME: Exposes partner-machine customer bootstrap through a thin MVC action.
// ABOUTME: Preserves idempotency, partner binding, created-location, and HAL response semantics.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.Customers;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Onboarding;

[ApiController]
[ApiVersionNeutral]
[Route("api/partner-customers")]
[Tags("Partner Customers")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerCustomersCreatePolicy)]
public sealed class PartnerCustomerController(ISender sender) : ControllerBase
{
    [HttpPost("", Name = "CreatePartnerCustomerAccount")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Create, "POST")]
    [EndpointSummary("Creates a customer for the bound partner automation client")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(PartnerCustomerAccountResource), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Create(
        [FromBody] CreatePartnerCustomerAccountRequest request,
        [BindRequired, FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreatePartnerCustomerAccountCommand(
                request.DisplayName,
                request.ExternalReference,
                request.CommercialAttributionReference,
                idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Created(
            $"/api/customers/{value.Id}",
            PartnerCustomerAccountResource.From(value)));
    }
}

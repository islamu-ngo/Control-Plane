// ABOUTME: Exposes immutable customer provisioning-profile revision governance through MVC.
// ABOUTME: Preserves hash-bound create, clone, and approve semantics through thin MediatR actions.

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
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Customers;

[ApiController]
[ApiVersionNeutral]
[Route("api/customers/{customerAccountId:guid}/provisioning-profiles")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
[Tags("Customer Provisioning Profiles")]
public sealed class CustomerProvisioningProfileController(ISender sender) : ControllerBase
{
    [HttpPost("", Name = "CreateCustomerProvisioningProfile")]
    [EndpointSummary("Creates the first immutable customer provisioning profile revision")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerProvisioningProfileRevisionResource), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Create, "POST")]
    public async Task<ActionResult> Create(
        Guid customerAccountId,
        [FromBody] CreateCustomerProvisioningProfileRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateCustomerProvisioningProfileCommand(
                customerAccountId,
                request.Profile?.ToInput()),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Created(
            CustomerProvisioningProfileRevisionResource.Path(
                value.CustomerAccountId,
                value.Revision),
            CustomerProvisioningProfileRevisionResource.From(value)));
    }

    [HttpGet("", Name = "ListCustomerProvisioningProfiles")]
    [EndpointSummary("Lists immutable provisioning profile revisions for one owned customer")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerProvisioningProfileRevisionCollectionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> List(
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListCustomerProvisioningProfilesQuery(customerAccountId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            CustomerProvisioningProfileRevisionCollectionResource.From(customerAccountId, value)));
    }

    [HttpGet("{revision:long}", Name = "GetCustomerProvisioningProfile")]
    [EndpointSummary("Gets one immutable customer provisioning profile revision")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerProvisioningProfileRevisionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> Get(
        Guid customerAccountId,
        long revision,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetCustomerProvisioningProfileQuery(customerAccountId, revision),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            CustomerProvisioningProfileRevisionResource.From(value)));
    }

    [HttpPost("{sourceRevision:long}/clone", Name = "CloneCustomerProvisioningProfile")]
    [EndpointSummary("Creates a new immutable revision from an exact source hash")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerProvisioningProfileRevisionResource), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Clone, "POST")]
    public async Task<ActionResult> Clone(
        Guid customerAccountId,
        long sourceRevision,
        [FromBody] CloneCustomerProvisioningProfileRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CloneCustomerProvisioningProfileCommand(
                customerAccountId,
                sourceRevision,
                request.ExpectedSourceProfileHash,
                request.ReplacementProfile?.ToInput()),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Created(
            CustomerProvisioningProfileRevisionResource.Path(
                value.CustomerAccountId,
                value.Revision),
            CustomerProvisioningProfileRevisionResource.From(value)));
    }

    [HttpPost("{revision:long}/approve", Name = "ApproveCustomerProvisioningProfile")]
    [EndpointSummary("Approves the exact hash of an immutable customer profile revision")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerProvisioningProfileRevisionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Approve, "POST")]
    public async Task<ActionResult> Approve(
        Guid customerAccountId,
        long revision,
        [FromBody] ApproveCustomerProvisioningProfileRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ApproveCustomerProvisioningProfileCommand(
                customerAccountId,
                revision,
                request.ExpectedProfileHash),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            CustomerProvisioningProfileRevisionResource.From(value)));
    }
}

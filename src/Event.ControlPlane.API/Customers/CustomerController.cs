// ABOUTME: Exposes authenticated customer account reads and lifecycle mutations through MVC.
// ABOUTME: Preserves the frozen customer HTTP contract while dispatching every action through MediatR.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Fleet;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Customers;

[ApiController]
[ApiVersionNeutral]
[Route("api/customers")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
[Tags("Customers")]
public sealed class CustomerController(ISender sender) : ControllerBase
{
    [HttpGet("", Name = "ListCustomerAccounts")]
    [EndpointSummary("Lists customer accounts owned by the active partner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ControlPlanePagedResource<CustomerAccountResource>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> List(
        [FromQuery] int? pageNumber,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListCustomerAccountsQuery(
                pageNumber ?? PageRequest.DefaultPageNumber,
                pageSize ?? PageRequest.DefaultPageSize),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ControlPlanePagedResource<CustomerAccountResource>.From(
                value.Page,
                CustomerAccountResource.From,
                CustomerAccountResource.CollectionLinks(value.CanCreate))));
    }

    [HttpPost("", Name = "CreateCustomerAccount")]
    [EndpointSummary("Creates a customer account for the active partner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerAccountResource), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Create, "POST")]
    public async Task<ActionResult> Create(
        [FromBody] CreateCustomerAccountRequest request,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateCustomerAccountCommand(
                request.DisplayName,
                request.ExternalReference,
                request.CommercialAttributionReference,
                idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Created(
            $"/api/customers/{value.Id}",
            CustomerAccountResource.From(value)));
    }

    [HttpPut("{customerAccountId:guid}", Name = "UpdateCustomerAccount")]
    [EndpointSummary("Updates bounded customer attribution metadata")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerAccountResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Update, "PUT")]
    public async Task<ActionResult> Update(
        Guid customerAccountId,
        [FromBody] UpdateCustomerAccountRequest request,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new UpdateCustomerAccountCommand(
                customerAccountId,
                request.ExpectedRevision,
                request.DisplayName,
                request.ExternalReference,
                request.CommercialAttributionReference,
                idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(CustomerAccountResource.From(value)));
    }

    [HttpPost("{customerAccountId:guid}/archive", Name = "ArchiveCustomerAccount")]
    [EndpointSummary("Archives a customer without deleting retained evidence")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerAccountResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Archive, "POST")]
    public async Task<ActionResult> Archive(
        Guid customerAccountId,
        [FromBody] CustomerLifecycleRequest request,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ArchiveCustomerAccountCommand(
                customerAccountId,
                request.ExpectedRevision,
                idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(CustomerAccountResource.From(value)));
    }

    [HttpPost("{customerAccountId:guid}/restore", Name = "RestoreCustomerAccount")]
    [EndpointSummary("Restores an archived customer after capacity revalidation")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerAccountResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Restore, "POST")]
    public async Task<ActionResult> Restore(
        Guid customerAccountId,
        [FromBody] CustomerLifecycleRequest request,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RestoreCustomerAccountCommand(
                customerAccountId,
                request.ExpectedRevision,
                idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(CustomerAccountResource.From(value)));
    }

    [HttpGet("{customerAccountId:guid}", Name = "GetCustomerAccount")]
    [EndpointSummary("Gets a customer account owned by the active partner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerAccountResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> Get(
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetCustomerAccountQuery(customerAccountId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(CustomerAccountResource.From(value)));
    }

    [HttpGet("{customerAccountId:guid}/summary", Name = "GetCustomerOperationsSummary")]
    [EndpointSummary("Gets bounded customer-attributed fleet operations and evidence")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CustomerOperationsSummaryResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> GetSummary(
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetCustomerOperationsSummaryQuery(customerAccountId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            CustomerOperationsSummaryResource.From(value)));
    }
}

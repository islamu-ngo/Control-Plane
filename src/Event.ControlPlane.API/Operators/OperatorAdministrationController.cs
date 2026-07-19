// ABOUTME: Exposes Pending self-observation and Owner-only operator administration through MVC.
// ABOUTME: Preserves fixed roles, revision checks, policies, and state-derived HAL actions.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Domain.Accounts;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Operators;

[ApiController]
[ApiVersionNeutral]
[Route("api/operators")]
[Tags("Operators")]
public sealed class OperatorAdministrationController(ISender sender) : ControllerBase
{
    [HttpGet("me", Name = "GetCurrentOperatorEnrollment")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanEnrollmentPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Gets the authenticated subject's operator enrollment")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(OperatorResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult> GetCurrent(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetCurrentOperatorQuery(), cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            OperatorResource.From(value, "/api/operators/me")));
    }

    [HttpGet("", Name = "ListOperatorAccounts")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Lists bounded operator enrollments for Owner administration")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ControlPlanePagedResource<OperatorResource>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult> List(
        [FromQuery] int? pageNumber,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListOperatorAccountsQuery(
                pageNumber ?? PageRequest.DefaultPageNumber,
                pageSize ?? PageRequest.DefaultPageSize),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ControlPlanePagedResource<OperatorResource>.From(
                value,
                OperatorResource.From,
                new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
                {
                    ["self"] = new("/api/operators", HttpMethods.Get)
                })));
    }

    [HttpGet("{operatorAccountId:guid}", Name = "GetOperatorAccount")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Gets one operator enrollment for Owner administration")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(OperatorResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult> Get(
        [FromRoute] Guid operatorAccountId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetOperatorAccountQuery(operatorAccountId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(OperatorResource.From(value)));
    }

    [HttpPost("{operatorAccountId:guid}/activate", Name = "ActivateOperator")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [EndpointSummary("Activates one Pending operator with fixed application roles")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(OperatorResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Activate, "POST")]
    public async Task<ActionResult> Activate(
        [FromRoute] Guid operatorAccountId,
        [FromBody] ActivateOperatorRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ActivateOperatorCommand(operatorAccountId, request.ExpectedRevision, request.Roles),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(OperatorResource.From(value)));
    }

    [HttpPost("{operatorAccountId:guid}/enable", Name = "EnableOperator")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [EndpointSummary("Enables one Disabled operator")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(OperatorResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Enable, "POST")]
    public async Task<ActionResult> Enable(
        [FromRoute] Guid operatorAccountId,
        [FromBody] OperatorRevisionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new EnableOperatorCommand(operatorAccountId, request.ExpectedRevision),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(OperatorResource.From(value)));
    }

    [HttpPost("{operatorAccountId:guid}/disable", Name = "DisableOperator")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [EndpointSummary("Disables one Active operator while preserving the last Owner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(OperatorResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Disable, "POST")]
    public async Task<ActionResult> Disable(
        [FromRoute] Guid operatorAccountId,
        [FromBody] OperatorRevisionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new DisableOperatorCommand(operatorAccountId, request.ExpectedRevision),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(OperatorResource.From(value)));
    }

    [HttpPost("{operatorAccountId:guid}/roles/{role}/grant", Name = "GrantOperatorRole")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [EndpointSummary("Grants one fixed role to an Active operator")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(OperatorResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.GrantRole, "POST")]
    public async Task<ActionResult> GrantRole(
        [FromRoute] Guid operatorAccountId,
        [FromRoute] OperatorRole role,
        [FromBody] OperatorRevisionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GrantOperatorRoleCommand(operatorAccountId, request.ExpectedRevision, role),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(OperatorResource.From(value)));
    }

    [HttpPost("{operatorAccountId:guid}/roles/{role}/revoke", Name = "RevokeOperatorRole")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [EndpointSummary("Revokes one fixed role while preserving active and Owner invariants")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(OperatorResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.RevokeRole, "POST")]
    public async Task<ActionResult> RevokeRole(
        [FromRoute] Guid operatorAccountId,
        [FromRoute] OperatorRole role,
        [FromBody] OperatorRevisionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RevokeOperatorRoleCommand(operatorAccountId, request.ExpectedRevision, role),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(OperatorResource.From(value)));
    }
}

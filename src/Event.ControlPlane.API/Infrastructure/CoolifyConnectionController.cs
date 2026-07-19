// ABOUTME: Exposes authenticated Coolify connection mutations through thin MVC actions.
// ABOUTME: Keeps credentials write-only while preserving provider errors and HAL affordances.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Event.ControlPlane.API.Infrastructure;

[ApiController]
[ApiVersionNeutral]
[Route("api/infrastructure-connections/coolify")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
[Tags("Infrastructure Connections")]
public sealed class CoolifyConnectionController(ISender sender) : ControllerBase
{
    [HttpPost("", Name = "CreateCoolifyConnection")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [EndpointSummary("Creates and validates a Coolify connection")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CoolifyConnectionResource), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Create, "POST")]
    public async Task<ActionResult> Create(
        [FromBody] CreateCoolifyConnectionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateCoolifyConnectionCommand(
                request.Endpoint,
                request.TeamReference,
                request.TokenPermissions,
                request.Credential.AsMemory()),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Created(
            $"/api/infrastructure-connections/coolify/{value.Id}",
            CoolifyConnectionResource.From(value)));
    }

    [HttpPost("{connectionId:guid}/validate", Name = "ValidateCoolifyConnection")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [EndpointSummary("Validates a Coolify connection")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CoolifyConnectionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Validate, "POST")]
    public async Task<ActionResult> Validate(
        [FromRoute] Guid connectionId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ValidateCoolifyConnectionCommand(connectionId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            CoolifyConnectionResource.From(value)));
    }

    [HttpPost("{connectionId:guid}/rotate-credential", Name = "RotateCoolifyCredential")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [EndpointSummary("Validates and rotates a Coolify credential")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CoolifyConnectionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.RotateCredential, "POST")]
    public async Task<ActionResult> RotateCredential(
        [FromRoute] Guid connectionId,
        [FromBody] RotateCoolifyCredentialRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RotateCoolifyCredentialCommand(
                connectionId,
                request.TokenPermissions,
                request.Credential.AsMemory()),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            CoolifyConnectionResource.From(value)));
    }

    [HttpPost("{connectionId:guid}/disable", Name = "DisableCoolifyConnection")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [EndpointSummary("Disables a Coolify connection")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CoolifyConnectionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Disable, "POST")]
    public async Task<ActionResult> Disable(
        [FromRoute] Guid connectionId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new DisableCoolifyConnectionCommand(connectionId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            CoolifyConnectionResource.From(value)));
    }

    [HttpPost("{connectionId:guid}/revoke", Name = "RevokeCoolifyConnection")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [EndpointSummary("Revokes a Coolify connection and deletes its stored credential")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CoolifyConnectionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Revoke, "POST")]
    public async Task<ActionResult> Revoke(
        [FromRoute] Guid connectionId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RevokeCoolifyConnectionCommand(connectionId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            CoolifyConnectionResource.From(value)));
    }
}

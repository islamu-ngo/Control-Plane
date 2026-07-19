// ABOUTME: Exposes partner-machine onboarding preview, lifecycle, status, and timeline operations through MVC.
// ABOUTME: Preserves idempotency, canonical request conversion, partner policies, HAL affordances, and polling URLs.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.Onboarding;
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
[Route("api/client-onboarding")]
[Tags("Client Onboarding")]
public sealed class ClientOnboardingController(ISender sender) : ControllerBase
{
    [HttpPost("preview", Name = "PreviewClientOnboarding")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Preview, "POST")]
    [EndpointSummary("Previews an exact partner-owned client onboarding request")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ClientOnboardingPreviewResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Preview(
        [FromBody] ClientOnboardingRequest request,
        [BindRequired, FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new PreviewClientOnboardingCommand(request.ToInput(), idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ClientOnboardingPreviewResource.From(value)));
    }

    [HttpPost("", Name = "CreateClientOnboarding")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Create, "POST")]
    [EndpointSummary("Creates a durable partner-owned client onboarding order")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ClientOnboardingOrderResource), StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Create(
        [FromBody] ClientOnboardingRequest request,
        [BindRequired, FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateClientOnboardingCommand(request.ToInput(), idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Accepted(
            ClientOnboardingOrderResource.StatusPath(value.Id),
            ClientOnboardingOrderResource.From(value)));
    }

    [HttpGet("{onboardingOrderId:guid}", Name = "GetClientOnboarding")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Gets one partner-owned client onboarding order")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ClientOnboardingOrderResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Get(
        [FromRoute] Guid onboardingOrderId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetClientOnboardingOrderQuery(onboardingOrderId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ClientOnboardingOrderResource.From(value)));
    }

    [HttpGet("{onboardingOrderId:guid}/events", Name = "GetClientOnboardingEvents")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Gets the bounded immutable onboarding order timeline")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ClientOnboardingEventCollectionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> GetEvents(
        [FromRoute] Guid onboardingOrderId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetClientOnboardingEventsQuery(onboardingOrderId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ClientOnboardingEventCollectionResource.From(value)));
    }

    [HttpGet("{onboardingOrderId:guid}/operation", Name = "GetClientOnboardingOperation")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Gets the current operation for one partner-owned onboarding order")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ClientOnboardingOperationResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> GetOperation(
        [FromRoute] Guid onboardingOrderId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetClientOnboardingOperationQuery(onboardingOrderId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ClientOnboardingOperationResource.From(value)));
    }

    [HttpPost("{onboardingOrderId:guid}/approve", Name = "ApproveClientOnboarding")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Approve, "POST")]
    [EndpointSummary("Approves an exact client onboarding order")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ClientOnboardingOrderResource), StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Approve(
        [FromRoute] Guid onboardingOrderId,
        [BindRequired, FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ApproveClientOnboardingCommand(onboardingOrderId, idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Accepted(
            ClientOnboardingOrderResource.StatusPath(value.Id),
            ClientOnboardingOrderResource.From(value)));
    }

    [HttpPost("{onboardingOrderId:guid}/execute", Name = "ExecuteClientOnboarding")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Execute, "POST")]
    [EndpointSummary("Schedules an approved client onboarding order")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ClientOnboardingOrderResource), StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Execute(
        [FromRoute] Guid onboardingOrderId,
        [BindRequired, FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ExecuteClientOnboardingCommand(onboardingOrderId, idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Accepted(
            ClientOnboardingOrderResource.StatusPath(value.Id),
            ClientOnboardingOrderResource.From(value)));
    }

    [HttpPost("{onboardingOrderId:guid}/cancel", Name = "CancelClientOnboarding")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCancelPolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Cancel, "POST")]
    [EndpointSummary("Cancels a client onboarding order before execution")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ClientOnboardingOrderResource), StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Cancel(
        [FromRoute] Guid onboardingOrderId,
        [BindRequired, FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CancelClientOnboardingCommand(onboardingOrderId, idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Accepted(
            ClientOnboardingOrderResource.StatusPath(value.Id),
            ClientOnboardingOrderResource.From(value)));
    }

    [HttpPost("{onboardingOrderId:guid}/retry", Name = "RetryClientOnboarding")]
    [Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Retry, "POST")]
    [EndpointSummary("Schedules a failed client onboarding order again")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ClientOnboardingOrderResource), StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Retry(
        [FromRoute] Guid onboardingOrderId,
        [BindRequired, FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RetryClientOnboardingCommand(onboardingOrderId, idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Accepted(
            ClientOnboardingOrderResource.StatusPath(value.Id),
            ClientOnboardingOrderResource.From(value)));
    }
}

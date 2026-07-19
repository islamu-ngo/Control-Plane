// ABOUTME: Exposes partner-scoped managed-instance reads and lifecycle mutations through thin MVC actions.
// ABOUTME: Preserves support-grant checks, HAL affordances, rate limits, and MediatR dispatch.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Operations;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.API.Support;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Domain.Support;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.ManagedInstances;

[ApiController]
[ApiVersionNeutral]
[Route("api/managed-event-instances")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
[Tags("Managed Event Instances")]
public sealed class ManagedEventInstanceController(ISender sender) : ControllerBase
{
    [HttpGet("", Name = "ListManagedEventInstances")]
    [EndpointSummary("Lists managed Event instances owned by the active partner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ControlPlanePagedResource<ManagedEventInstanceSummaryResource>), StatusCodes.Status200OK, "application/json")]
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
            new ListManagedEventInstancesQuery(
                pageNumber ?? PageRequest.DefaultPageNumber,
                pageSize ?? PageRequest.DefaultPageSize),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ControlPlanePagedResource<ManagedEventInstanceSummaryResource>.From(
                value,
                ManagedEventInstanceSummaryResource.From,
                CollectionLinks())));
    }

    [HttpPost("adopt", Name = "AdoptExistingEventInstance")]
    [EndpointSummary("Adopts an existing SingleTenant Event instance without provisioning infrastructure")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ManagedEventInstanceResource), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Adopt, "POST")]
    public async Task<ActionResult> Adopt(
        [FromBody] AdoptExistingEventInstanceRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new AdoptExistingEventInstanceCommand(
                request.CustomerAccountId,
                request.DisplayName,
                request.EventDeploymentMode,
                request.Environment,
                request.PublicEndpoint),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Created(
            $"/api/managed-event-instances/{value.Id}",
            ManagedEventInstanceResource.From(value)));
    }

    [HttpGet("{managedEventInstanceId:guid}", Name = "GetManagedEventInstance")]
    [EndpointSummary("Gets one partner-owned managed Event instance")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ManagedEventInstanceResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    public async Task<ActionResult> Get(
        Guid managedEventInstanceId,
        [FromHeader(Name = SupportGrantHeaders.HeaderName)] Guid? supportGrantId,
        CancellationToken cancellationToken)
    {
        if (supportGrantId is { } grantId)
        {
            var grantUse = await sender.Send(
                new AuthorizeSupportGrantInstanceActionCommand(
                    grantId,
                    managedEventInstanceId,
                    SupportGrantAction.ReadManagedInstance),
                cancellationToken);
            if (!grantUse.IsSuccess)
            {
                return grantUse.ToActionResult(_ => TypedResults.NoContent());
            }
        }

        var result = await sender.Send(
            new GetManagedEventInstanceQuery(managedEventInstanceId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ManagedEventInstanceResource.From(value)));
    }

    [HttpPost("{managedEventInstanceId:guid}/provider-bindings/coolify", Name = "BindExistingCoolifyResources")]
    [EndpointSummary("Binds one verified pre-existing Coolify placement to a managed Event instance")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ManagedInstanceProviderBindingsResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.BindProviderResources, "POST")]
    public async Task<ActionResult> BindCoolifyResources(
        Guid managedEventInstanceId,
        [FromBody] BindExistingCoolifyResourcesRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new BindExistingCoolifyResourcesCommand(
                managedEventInstanceId,
                request.InfrastructureConnectionId,
                request.ServerUuid,
                request.ProjectUuid,
                request.EnvironmentUuid,
                request.ServiceUuid),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ManagedInstanceProviderBindingsResource.From(managedEventInstanceId, value)));
    }

    [HttpPost("{managedEventInstanceId:guid}/registration-challenges", Name = "IssueManagedInstanceRegistrationChallenge")]
    [EndpointSummary("Issues a single-use managed Event registration challenge")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ManagedInstanceRegistrationChallengeResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.IssueRegistrationChallenge, "POST")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult> IssueRegistrationChallenge(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new IssueManagedInstanceRegistrationChallengeCommand(managedEventInstanceId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ManagedInstanceRegistrationChallengeResource.From(value, Request)));
    }

    [HttpPost("{managedEventInstanceId:guid}/status:refresh", Name = "RefreshManagedEventInstanceStatus")]
    [EndpointSummary("Refreshes bounded version, compatibility, and health state from Event")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ManagedEventInstanceStatusResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.RefreshStatus, "POST")]
    public async Task<ActionResult> RefreshStatus(
        Guid managedEventInstanceId,
        [FromHeader(Name = SupportGrantHeaders.HeaderName)] Guid? supportGrantId,
        CancellationToken cancellationToken)
    {
        if (supportGrantId is { } grantId)
        {
            var grantUse = await sender.Send(
                new AuthorizeSupportGrantInstanceActionCommand(
                    grantId,
                    managedEventInstanceId,
                    SupportGrantAction.ReconcileManagedInstanceStatus),
                cancellationToken);
            if (!grantUse.IsSuccess)
            {
                return grantUse.ToActionResult(_ => TypedResults.NoContent());
            }
        }

        var result = await sender.Send(
            new RefreshManagedEventInstanceStatusCommand(managedEventInstanceId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ManagedEventInstanceStatusResource.From(value)));
    }

    [HttpPost("{managedEventInstanceId:guid}/redeploy", Name = "RedeployManagedEventInstance")]
    [EndpointSummary("Schedules one durable Coolify service redeploy for a managed Event instance")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ProvisioningOperationResource), StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Redeploy, "POST")]
    public async Task<ActionResult> Redeploy(
        Guid managedEventInstanceId,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RedeployManagedEventInstanceCommand(managedEventInstanceId, idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Accepted(
            $"/api/operations/{value.Id}",
            ProvisioningOperationResource.From(value)));
    }

    [HttpPost("{managedEventInstanceId:guid}/restart", Name = "RestartManagedEventInstance")]
    [EndpointSummary("Schedules one durable Coolify service restart for a managed Event instance")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ProvisioningOperationResource), StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Restart, "POST")]
    public async Task<ActionResult> Restart(
        Guid managedEventInstanceId,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RestartManagedEventInstanceCommand(managedEventInstanceId, idempotencyKey),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Accepted(
            $"/api/operations/{value.Id}",
            ProvisioningOperationResource.From(value)));
    }

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> CollectionLinks()
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/managed-event-instances", "GET")
        };
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.Adopt,
            "/api/managed-event-instances/adopt",
            HttpMethods.Post,
            "managed_event_instance");
        return links;
    }
}

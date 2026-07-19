// ABOUTME: Exposes partner-scoped Coolify connection and provider discovery through thin MVC actions.
// ABOUTME: Returns only bounded safe summaries and server-authoritative HAL affordances.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Infrastructure;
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
public sealed class CoolifyDiscoveryController(ISender sender) : ControllerBase
{
    [HttpGet("", Name = "ListInfrastructureConnections")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Lists Coolify connections owned by the active partner")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ControlPlanePagedResource<CoolifyConnectionResource>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult> List(
        [FromQuery] int? pageNumber,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListInfrastructureConnectionsQuery(
                pageNumber ?? PageRequest.DefaultPageNumber,
                pageSize ?? PageRequest.DefaultPageSize),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ControlPlanePagedResource<CoolifyConnectionResource>.From(
                value,
                CoolifyConnectionResource.From,
                CollectionLinks())));
    }

    [HttpGet("{connectionId:guid}", Name = "GetCoolifyConnection")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy)]
    [EndpointSummary("Gets a Coolify connection and its current affordances")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(CoolifyConnectionResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult> Get(
        [FromRoute] Guid connectionId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetCoolifyConnectionQuery(connectionId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            CoolifyConnectionResource.From(value)));
    }

    [HttpGet("{connectionId:guid}/projects", Name = "ListCoolifyProjects")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [EndpointSummary("Lists safe Coolify project summaries")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(IReadOnlyList<CoolifyProjectSummary>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult> ListProjects(
        [FromRoute] Guid connectionId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListCoolifyProjectsQuery(connectionId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(value));
    }

    [HttpGet("{connectionId:guid}/projects/{projectUuid}/environments", Name = "ListCoolifyEnvironments")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [EndpointSummary("Lists safe Coolify environment summaries for a project")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(IReadOnlyList<CoolifyEnvironmentSummary>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult> ListEnvironments(
        [FromRoute] Guid connectionId,
        [FromRoute] string projectUuid,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListCoolifyEnvironmentsQuery(connectionId, projectUuid),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(value));
    }

    [HttpGet("{connectionId:guid}/services", Name = "ListCoolifyServices")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [EndpointSummary("Lists safe Coolify service summaries")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(IReadOnlyList<CoolifyServiceSummary>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult> ListServices(
        [FromRoute] Guid connectionId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListCoolifyServicesQuery(connectionId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(value));
    }

    [HttpGet("{connectionId:guid}/running-deployments", Name = "ListCoolifyRunningDeployments")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [EndpointSummary("Lists safe summaries from the Coolify running deployment queue")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(IReadOnlyList<CoolifyRunningDeploymentSummary>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult> ListRunningDeployments(
        [FromRoute] Guid connectionId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListCoolifyRunningDeploymentsQuery(connectionId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(value));
    }

    [HttpGet("{connectionId:guid}/servers", Name = "ListCoolifyServers")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy)]
    [EndpointSummary("Lists safe Coolify server summaries")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(IReadOnlyList<CoolifyServerSummary>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult> ListServers(
        [FromRoute] Guid connectionId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListCoolifyServersQuery(connectionId),
            cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(value));
    }

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> CollectionLinks()
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/infrastructure-connections/coolify", "GET")
        };
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.Create,
            "/api/infrastructure-connections/coolify",
            HttpMethods.Post,
            "infrastructure_connection");
        return links;
    }
}

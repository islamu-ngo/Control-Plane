// ABOUTME: Exposes bounded partner-scoped Coolify discovery through read-only HAL-linked API routes.
// ABOUTME: Names running deployments accurately and omits schema-blocked database/resource endpoints.

using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Infrastructure;
using MediatR;

namespace Event.ControlPlane.API.Infrastructure;

public static class CoolifyDiscoveryEndpointExtensions
{
    public static WebApplication MapCoolifyDiscoveryEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/infrastructure-connections/coolify")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithTags("Infrastructure Connections");

        group.MapGet("", async (
                int? pageNumber,
                int? pageSize,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ListInfrastructureConnectionsQuery(
                        pageNumber ?? PageRequest.DefaultPageNumber,
                        pageSize ?? PageRequest.DefaultPageSize),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ControlPlanePagedResource<CoolifyConnectionResource>.From(
                        value,
                        CoolifyConnectionResource.From,
                        CollectionLinks())));
            })
            .WithName("ListInfrastructureConnections")
            .WithSummary("Lists Coolify connections owned by the active partner")
            .Produces<ControlPlanePagedResource<CoolifyConnectionResource>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{connectionId:guid}", async (
                Guid connectionId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetCoolifyConnectionQuery(connectionId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CoolifyConnectionResource.From(value)));
            })
            .WithName("GetCoolifyConnection")
            .WithSummary("Gets a Coolify connection and its current affordances")
            .Produces<CoolifyConnectionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{connectionId:guid}/projects", async (
                Guid connectionId,
                ISender sender,
                CancellationToken cancellationToken) =>
            await SendAsync<CoolifyProjectSummary>(
                sender,
                new ListCoolifyProjectsQuery(connectionId),
                cancellationToken))
            .WithName("ListCoolifyProjects")
            .WithSummary("Lists safe Coolify project summaries")
            .Produces<IReadOnlyList<CoolifyProjectSummary>>(StatusCodes.Status200OK)
            .ProducesDiscoveryProblems()
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{connectionId:guid}/projects/{projectUuid}/environments", async (
                Guid connectionId,
                string projectUuid,
                ISender sender,
                CancellationToken cancellationToken) =>
            await SendAsync<CoolifyEnvironmentSummary>(
                sender,
                new ListCoolifyEnvironmentsQuery(connectionId, projectUuid),
                cancellationToken))
            .WithName("ListCoolifyEnvironments")
            .WithSummary("Lists safe Coolify environment summaries for a project")
            .Produces<IReadOnlyList<CoolifyEnvironmentSummary>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesDiscoveryProblems()
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{connectionId:guid}/services", async (
                Guid connectionId,
                ISender sender,
                CancellationToken cancellationToken) =>
            await SendAsync<CoolifyServiceSummary>(
                sender,
                new ListCoolifyServicesQuery(connectionId),
                cancellationToken))
            .WithName("ListCoolifyServices")
            .WithSummary("Lists safe Coolify service summaries")
            .Produces<IReadOnlyList<CoolifyServiceSummary>>(StatusCodes.Status200OK)
            .ProducesDiscoveryProblems()
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{connectionId:guid}/running-deployments", async (
                Guid connectionId,
                ISender sender,
                CancellationToken cancellationToken) =>
            await SendAsync<CoolifyRunningDeploymentSummary>(
                sender,
                new ListCoolifyRunningDeploymentsQuery(connectionId),
                cancellationToken))
            .WithName("ListCoolifyRunningDeployments")
            .WithSummary("Lists safe summaries from the Coolify running deployment queue")
            .Produces<IReadOnlyList<CoolifyRunningDeploymentSummary>>(StatusCodes.Status200OK)
            .ProducesDiscoveryProblems()
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{connectionId:guid}/servers", async (
                Guid connectionId,
                ISender sender,
                CancellationToken cancellationToken) =>
            await SendAsync<CoolifyServerSummary>(
                sender,
                new ListCoolifyServersQuery(connectionId),
                cancellationToken))
            .WithName("ListCoolifyServers")
            .WithSummary("Lists safe Coolify server summaries")
            .Produces<IReadOnlyList<CoolifyServerSummary>>(StatusCodes.Status200OK)
            .ProducesDiscoveryProblems()
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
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
            "/api/infrastructure-connections/coolify/",
            HttpMethods.Post,
            "infrastructure_connection");
        return links;
    }

    private static async Task<IResult> SendAsync<T>(
        ISender sender,
        IRequest<CommandResult<IReadOnlyList<T>>> request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(request, cancellationToken);
        return result.ToHttpResult(TypedResults.Ok);
    }

    private static RouteHandlerBuilder ProducesDiscoveryProblems(this RouteHandlerBuilder builder) =>
        builder
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
}

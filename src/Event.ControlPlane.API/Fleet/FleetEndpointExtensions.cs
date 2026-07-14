// ABOUTME: Exposes the bounded human-operator fleet operations projection and filters.
// ABOUTME: Returns local hosting evidence only and keeps action affordances in HAL links.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Observability;
using MediatR;

namespace Event.ControlPlane.API.Fleet;

public static class FleetEndpointExtensions
{
    public static WebApplication MapFleetEndpoints(this WebApplication app)
    {
        app.MapGet("/api/fleet", async (
                Guid? customerAccountId,
                InstanceRegistrationState? registrationState,
                EventDeploymentMode? eventDeploymentMode,
                InstanceHealthState? healthState,
                FleetProviderState? providerState,
                bool? hasOpenIncident,
                FleetFreshnessState? freshnessState,
                FleetSort? sort,
                int? pageNumber,
                int? pageSize,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(new GetFleetOperationsQuery(
                    customerAccountId,
                    registrationState,
                    eventDeploymentMode,
                    healthState,
                    providerState,
                    hasOpenIncident,
                    freshnessState,
                    sort ?? FleetSort.UpdatedDescending,
                    pageNumber ?? 1,
                    pageSize ?? 50), cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(FleetOperationsResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithTags("Fleet")
            .WithName("GetFleetOperations")
            .WithSummary("Gets the bounded attributed fleet operations projection")
            .Produces<FleetOperationsResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }
}

public sealed record FleetOperationsResource(
    IReadOnlyList<FleetInstanceView> Items,
    FleetSummaryView Summary,
    int PageNumber,
    int PageSize,
    long TotalCount,
    long TotalPages,
    bool IsTruncated,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static FleetOperationsResource From(FleetOperationsView view) =>
        new(
            view.Items,
            view.Summary,
            view.PageNumber,
            view.PageSize,
            view.TotalCount,
            view.TotalPages,
            view.IsTruncated,
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                ["self"] = new("/api/fleet", "GET"),
                ["customers"] = new("/api/customers", "GET")
            });
}

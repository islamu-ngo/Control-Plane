// ABOUTME: Exposes ordinary-human read-only Coolify reconciliation and bounded snapshot history.
// ABOUTME: Persists only local evidence and never accepts support, machine, or provider mutation authority.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Domain.Infrastructure;
using MediatR;

namespace Event.ControlPlane.API.ManagedInstances;

public static class ProviderReconciliationEndpointExtensions
{
    public static WebApplication MapProviderReconciliationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/managed-event-instances")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithTags("Managed Event Instances");

        group.MapPost("/{managedEventInstanceId:guid}/provider:reconcile", async (
                Guid managedEventInstanceId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ReconcileManagedInstanceProviderCommand(managedEventInstanceId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ProviderReconciliationResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.ReconcileProvider, HttpMethods.Post)
            .WithName("ReconcileManagedInstanceProvider")
            .WithSummary("Persists bounded read-only Coolify desired-versus-observed evidence")
            .Produces<ProviderReconciliationResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{managedEventInstanceId:guid}/provider-reconciliations", async (
                Guid managedEventInstanceId,
                int? maximumCount,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetProviderReconciliationHistoryQuery(
                        managedEventInstanceId,
                        maximumCount ?? 20),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ProviderReconciliationHistoryResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetProviderReconciliationHistory")
            .WithSummary("Gets bounded provider reconciliation snapshot history")
            .Produces<ProviderReconciliationHistoryResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }
}

public sealed record ProviderReconciliationResource(
    Guid Id,
    Guid ManagedEventInstanceId,
    Guid DeploymentId,
    Guid InfrastructureConnectionId,
    long DesiredRevision,
    string DesiredSpecificationHash,
    string DesiredPreviewHash,
    string DesiredStateHash,
    string ObservedStateHash,
    IReadOnlyList<string> DriftCodes,
    ProviderResourceOwnership ServiceOwnership,
    bool IsDrifted,
    bool IsIndeterminate,
    bool IsFresh,
    DateTimeOffset ObservedAt,
    DateTimeOffset FreshUntil,
    bool CanReconcileProvider,
    Uri? ProviderOrigin,
    IReadOnlyList<ManagedInstanceOperationalCapabilityResource> Capabilities,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ProviderReconciliationResource From(ProviderReconciliationView view)
    {
        var root = $"/api/managed-event-instances/{view.ManagedEventInstanceId:D}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["instance"] = new(root, "GET"),
            ["history"] = new($"{root}/provider-reconciliations", "GET")
        };
        if (view.CanReconcileProvider)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.ReconcileProvider,
                $"{root}/provider:reconcile",
                HttpMethods.Post,
                "provider_reconciliation",
                resourceFacts: new CerbosResourceFacts(view.Id));
        }
        return new(
            view.Id,
            view.ManagedEventInstanceId,
            view.DeploymentId,
            view.InfrastructureConnectionId,
            view.DesiredRevision,
            view.DesiredSpecificationHash,
            view.DesiredPreviewHash,
            view.DesiredStateHash,
            view.ObservedStateHash,
            view.DriftCodes,
            view.ServiceOwnership,
            view.IsDrifted,
            view.IsIndeterminate,
            view.IsFresh,
            view.ObservedAt,
            view.FreshUntil,
            view.CanReconcileProvider,
            view.ProviderOrigin,
            view.Capabilities.Select(ManagedInstanceOperationalCapabilityResource.From).ToArray(),
            links);
    }
}

public sealed record ProviderReconciliationHistoryResource(
    Guid ManagedEventInstanceId,
    bool CanReconcileProvider,
    IReadOnlyList<ProviderReconciliationResource> Items,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ProviderReconciliationHistoryResource From(ProviderReconciliationHistoryView view)
    {
        var root = $"/api/managed-event-instances/{view.ManagedEventInstanceId:D}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new($"{root}/provider-reconciliations", "GET"),
            ["instance"] = new(root, "GET")
        };
        if (view.CanReconcileProvider)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.ReconcileProvider,
                $"{root}/provider:reconcile",
                HttpMethods.Post,
                "provider_reconciliation",
                resourceFacts: new CerbosResourceFacts(view.ManagedEventInstanceId));
        }
        return new(
            view.ManagedEventInstanceId,
            view.CanReconcileProvider,
            view.Items.Select(ProviderReconciliationResource.From).ToArray(),
            links);
    }
}

// ABOUTME: Exposes current-partner reads plus a Development-only random partner bootstrap endpoint.
// ABOUTME: Keeps production partner identity exclusively in deterministic migrator reconciliation.

using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Partners;
using MediatR;
using System.Text.Json.Serialization;

namespace Event.ControlPlane.API.Partners;

public static class PartnerEndpointExtensions
{
    public static WebApplication MapPartnerEndpoints(
        this WebApplication app,
        bool includeDevelopmentBootstrapInOpenApi)
    {
        var developmentBootstrapEnabled = app.Environment.IsDevelopment();
        var group = app.MapGroup("/api/partners")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithTags("Partners");

        group.MapGet("", async (
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetPartnerAccountContextQuery(),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    PartnerAccountContextResource.From(value, developmentBootstrapEnabled)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetPartnerAccountContext")
            .WithSummary("Gets the active installation partner context")
            .Produces<PartnerAccountContextResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        if (developmentBootstrapEnabled || includeDevelopmentBootstrapInOpenApi)
        {
            group.MapPost("/bootstrap", async (
                    BootstrapPartnerAccountRequest request,
                    ISender sender,
                    CancellationToken cancellationToken) =>
                {
                    var result = await sender.Send(
                        new BootstrapPartnerAccountCommand(request.DisplayName),
                        cancellationToken);
                    return result.ToHttpResult(TypedResults.Ok);
                })
                .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
                .WithMutationRelation(ControlPlaneMutationRelations.Bootstrap, HttpMethods.Post)
                .WithName("BootstrapPartnerAccount")
                .WithSummary("Bootstraps a Development-only installation partner account")
                .WithDescription(
                    "Development only. Production partner identity is reconciled deterministically by MigrationService.")
                .Produces<PartnerAccountView>(StatusCodes.Status200OK)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);
        }

        group.MapGet("/current", async (
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetCurrentPartnerAccountQuery(),
                    cancellationToken);
                return result.ToHttpResult(TypedResults.Ok);
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetCurrentPartnerAccount")
            .WithSummary("Gets the installation partner account")
            .Produces<PartnerAccountView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/capacity-policy", async (
                UpdateControlPlaneCapacityPolicyRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new UpdateControlPlaneCapacityPolicyCommand(
                        request.ExpectedRevision,
                        request.MaximumActiveCustomers,
                        request.MaximumManagedInstancesPerCustomer,
                        request.MaximumActiveOperations,
                        request.MaximumActiveOnboardingPerCustomer,
                        request.MaximumProviderProfilesPerCustomer,
                        request.MaximumActiveOperationsPerDeployment),
                    cancellationToken);
                return result.ToHttpResult(TypedResults.Ok);
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.UpdateCapacity, HttpMethods.Post)
            .WithName("UpdateControlPlaneCapacityPolicy")
            .WithSummary("Updates finite private fleet ceilings for the active partner")
            .Produces<PartnerAccountView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }
}

public sealed record BootstrapPartnerAccountRequest(string DisplayName);

public sealed record UpdateControlPlaneCapacityPolicyRequest(
    long ExpectedRevision,
    int MaximumActiveCustomers,
    int MaximumManagedInstancesPerCustomer,
    int MaximumActiveOperations,
    int MaximumActiveOnboardingPerCustomer,
    int MaximumProviderProfilesPerCustomer,
    int MaximumActiveOperationsPerDeployment);

public sealed record PartnerAccountContextResource(
    PartnerAccountView? Partner,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static PartnerAccountContextResource From(
        PartnerAccountContextView context,
        bool developmentBootstrapEnabled)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/partners", "GET")
        };
        if (context.Partner is null)
        {
            if (developmentBootstrapEnabled)
            {
                ControlPlaneMutationRelations.Add(
                    links,
                    ControlPlaneMutationRelations.Bootstrap,
                    "/api/partners/bootstrap",
                    HttpMethods.Post,
                    "partner_account");
            }
        }
        else
        {
            links["current"] = new("/api/partners/current", "GET");
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.UpdateCapacity,
                "/api/partners/capacity-policy",
                HttpMethods.Post,
                "partner_account",
                resourceFacts: new CerbosResourceFacts(
                    PartnerAccountId: context.Partner.Id));
        }
        return new PartnerAccountContextResource(context.Partner, links);
    }
}

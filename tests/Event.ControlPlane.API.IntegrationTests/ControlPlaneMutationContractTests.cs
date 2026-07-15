// ABOUTME: Inventories every runtime product mutation and verifies its registered HAL relation and HTTP method.
// ABOUTME: Proves missing, unknown, and mismatched mutation metadata fail before application startup.

using Event.ControlPlane.API.Customers;
using Event.ControlPlane.API.Deployments;
using Event.ControlPlane.API.Evidence;
using Event.ControlPlane.API.Fleet;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Initialization;
using Event.ControlPlane.API.ManagedInstances;
using Event.ControlPlane.API.Onboarding;
using Event.ControlPlane.API.Operations;
using Event.ControlPlane.API.Operators;
using Event.ControlPlane.API.Partners;
using Event.ControlPlane.API.Support;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Domain.Accounts;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class ControlPlaneMutationContractTests
{
    [Test]
    public async Task ProductMutationInventory_HasOneRegisteredRelationMatchingItsRouteMethod()
    {
        await using var app = BuildProductEndpointApp();
        var mutations = ProductEndpoints(app)
            .Select(endpoint => new
            {
                Endpoint = endpoint,
                Methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods
                    .Where(IsMutationMethod)
                    .ToArray() ?? []
            })
            .Where(item => item.Methods.Length > 0)
            .ToArray();

        await Assert.That(mutations).IsNotEmpty();
        foreach (var mutation in mutations)
        {
            var relations = mutation.Endpoint.Metadata
                .GetOrderedMetadata<ControlPlaneMutationRelationMetadata>();
            await Assert.That(relations.Count).IsEqualTo(1);
            await Assert.That(mutation.Methods.Length).IsEqualTo(1);
            await Assert.That(relations[0].Method).IsEqualTo(mutation.Methods[0]);
        }

        var endpointRelationCounts = mutations
            .Select(mutation => mutation.Endpoint.Metadata.GetMetadata<ControlPlaneMutationRelationMetadata>()!.Relation)
            .CountBy(relation => relation)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var catalogRelationCounts = ControlPlaneAuthorizationCatalog.Entries
            .Where(entry => entry.MutationRelation is not null)
            .Select(entry => entry.MutationRelation!)
            .CountBy(relation => relation)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        await Assert.That(catalogRelationCounts).IsEquivalentTo(endpointRelationCounts);

        app.ValidateMutationRelations();
    }

    [Test]
    public async Task MissingUnknownOrMismatchedMutationMetadata_IsRejectedBeforeStartup()
    {
        await using var missing = BuildApp();
        missing.MapPost("/missing", () => TypedResults.NoContent());
        await Assert.That(missing.ValidateMutationRelations)
            .Throws<InvalidOperationException>();

        await using var unknown = BuildApp();
        unknown.MapPost("/unknown", () => TypedResults.NoContent())
            .WithMetadata(new ControlPlaneMutationRelationMetadata("unknown", HttpMethods.Post));
        await Assert.That(unknown.ValidateMutationRelations)
            .Throws<InvalidOperationException>();

        await using var mismatched = BuildApp();
        mismatched.MapPut("/mismatched", () => TypedResults.NoContent())
            .WithMetadata(new ControlPlaneMutationRelationMetadata(
                ControlPlaneMutationRelations.Update,
                HttpMethods.Post));
        await Assert.That(mismatched.ValidateMutationRelations)
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ActiveCustomerResource_AdvertisesUpdateAsPut()
    {
        var resource = CustomerAccountResource.From(new CustomerAccountView(
            Guid.Parse("01981f71-0000-7000-8000-000000000001"),
            Guid.Parse("01981f71-0000-7000-8000-000000000002"),
            "Customer",
            null,
            null,
            AccountStatus.Active,
            1,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch));

        await Assert.That(resource.Links[ControlPlaneMutationRelations.Update].Method)
            .IsEqualTo(HttpMethods.Put);
        await Assert.That(resource.Links[ControlPlaneMutationRelations.Update].AuthorizationCandidate)
            .IsNotNull();
    }

    [Test]
    public async Task RenderedMutationRelation_RejectsMethodDifferentFromRegistry()
    {
        var links = new Dictionary<string, ControlPlaneHalLink>();

        await Assert.That(() => ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Update,
                "/api/customers/01981f71-0000-7000-8000-000000000001",
                HttpMethods.Post,
                "customer_account"))
            .Throws<InvalidOperationException>();
    }

    private static WebApplication BuildProductEndpointApp()
    {
        var app = BuildApp();

        // Platform-only health, telemetry, OpenAPI, operator, and controller routes are intentionally excluded.
        app.MapPartnerEndpoints(includeDevelopmentBootstrapInOpenApi: false);
        app.MapControlPlaneInitializationEndpoints();
        app.MapOperatorAdministrationEndpoints();
        app.MapCustomerEndpoints();
        app.MapFleetEndpoints();
        app.MapEvidenceEndpoints();
        app.MapCustomerProvisioningProfileEndpoints();
        app.MapPartnerCustomerEndpoints();
        app.MapClientOnboardingEndpoints();
        app.MapWebhookPortalEndpoints();
        app.MapEventDeploymentEndpoints();
        app.MapManagedEventInstanceEndpoints();
        app.MapProviderReconciliationEndpoints();
        app.MapProvisioningOperationEndpoints();
        app.MapSupportGrantEndpoints();
        app.MapCoolifyConnectionEndpoints();
        app.MapCoolifyDiscoveryEndpoints();
        return app;
    }

    private static WebApplication BuildApp()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.Services.AddSingleton<ISender>(_ => null!);
        return builder.Build();
    }

    private static IEnumerable<RouteEndpoint> ProductEndpoints(WebApplication app) =>
        ((IEndpointRouteBuilder)app).DataSources
        .SelectMany(source => source.Endpoints)
        .OfType<RouteEndpoint>();

    private static bool IsMutationMethod(string method) =>
        HttpMethods.IsPost(method)
        || HttpMethods.IsPut(method)
        || HttpMethods.IsPatch(method)
        || HttpMethods.IsDelete(method);
}

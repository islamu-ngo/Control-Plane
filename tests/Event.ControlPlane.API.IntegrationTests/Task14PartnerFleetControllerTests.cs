// ABOUTME: Guards Task 14 partner and fleet MVC metadata plus bootstrap visibility.
// ABOUTME: Proves human-only authorization, stable routes, transport policies, and Development HAL behavior.

using System.Text.Json;
using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Fleet;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Partners;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Features.Partners;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class Task14PartnerFleetControllerTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private const string HumanPolicy =
        ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy;

    [Test]
    public async Task ControllerMetadataAndBootstrapVisibility_MatchTheFrozenContract()
    {
        await using var development = BuildApp(Environments.Development, includeForOpenApi: false);
        await using var production = BuildApp(Environments.Production, includeForOpenApi: false);
        await using var openApi = BuildApp(Environments.Production, includeForOpenApi: true);

        IReadOnlyDictionary<string, RouteEndpoint> developmentRoutes = OwnedRoutes(development);
        IReadOnlyDictionary<string, RouteEndpoint> productionRoutes = OwnedRoutes(production);
        IReadOnlyDictionary<string, RouteEndpoint> openApiRoutes = OwnedRoutes(openApi);

        await Assert.That(developmentRoutes.Keys).IsEquivalentTo(ExpectedRoutes.Keys);
        await Assert.That(productionRoutes.Keys).IsEquivalentTo(
            ExpectedRoutes.Keys.Where(key => key != "POST /api/partners/bootstrap"));
        await Assert.That(openApiRoutes.Keys).IsEquivalentTo(ExpectedRoutes.Keys);

        foreach ((string route, ExpectedMetadata expected) in ExpectedRoutes)
        {
            RouteEndpoint endpoint = developmentRoutes[route];
            await Assert.That(endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName)
                .IsEqualTo(expected.Name);
            await Assert.That(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                    .Select(data => data.Policy)
                    .OfType<string>())
                .IsEquivalentTo(new[] { HumanPolicy });
            await Assert.That(endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName)
                .IsEqualTo(expected.RatePolicy);
            await Assert.That(endpoint.Metadata.GetMetadata<RequestTimeoutAttribute>()?.PolicyName)
                .IsEqualTo(route.StartsWith(HttpMethods.Get, StringComparison.Ordinal)
                    ? ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy
                    : ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
            await Assert.That(endpoint.Metadata.GetMetadata<ITagsMetadata>()?.Tags)
                .IsEquivalentTo(new[] { expected.Tag });
            await Assert.That(endpoint.Metadata.GetMetadata<ApiVersionMetadata>()?.IsApiVersionNeutral)
                .IsTrue();
            await Assert.That(endpoint.Metadata.GetMetadata<IEndpointSummaryMetadata>())
                .IsNotNull();
            await Assert.That(endpoint.Metadata.GetMetadata<IEndpointDescriptionMetadata>()?.Description)
                .IsEqualTo(expected.Description);

            ControlPlaneMutationRelationMetadata? mutation = endpoint.Metadata
                .GetMetadata<ControlPlaneMutationRelationMetadata>();
            await Assert.That(mutation?.Relation).IsEqualTo(expected.MutationRelation);
            await Assert.That(mutation?.Method).IsEqualTo(
                expected.MutationRelation is null ? null : HttpMethods.Post);

            string[] responses = endpoint.Metadata
                .GetOrderedMetadata<ProducesResponseTypeAttribute>()
                .Select(ResponseContract)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            await Assert.That(responses).IsEquivalentTo(expected.Responses);
        }

        PartnerAccountContextResource developmentContext = PartnerAccountContextResource.From(
            new PartnerAccountContextView(null),
            developmentBootstrapEnabled: true);
        PartnerAccountContextResource productionContext = PartnerAccountContextResource.From(
            new PartnerAccountContextView(null),
            developmentBootstrapEnabled: false);
        await Assert.That(developmentContext.Links).ContainsKey(ControlPlaneMutationRelations.Bootstrap);
        await Assert.That(productionContext.Links).DoesNotContainKey(ControlPlaneMutationRelations.Bootstrap);
    }

    [Test]
    public async Task SourceInventoryAndCheckedOpenApi_PreserveTask14Boundaries()
    {
        string api = Path.Combine(RepositoryRoot, "src/Event.ControlPlane.API");
        await Assert.That(File.Exists(Path.Combine(
            api,
            "Partners/PartnerEndpointExtensions.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(
            api,
            "Fleet/FleetEndpointExtensions.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(api, "Partners/PartnerController.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(api, "Fleet/FleetController.cs"))).IsTrue();

        using var openApi = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            api,
            "schemas/openapi.json")));
        string[] operationIds = openApi.RootElement.GetProperty("paths")
            .EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject())
            .Where(operation => IsHttpMethod(operation.Name))
            .Select(operation => operation.Value.GetProperty("operationId").GetString()!)
            .ToArray();

        await Assert.That(operationIds).Count().IsEqualTo(80);
        await Assert.That(operationIds.Where(Task14OperationIds.Contains))
            .IsEquivalentTo(Task14OperationIds);
        await Assert.That(operationIds.Count(operationId =>
                operationId != "BootstrapPartnerAccount"))
            .IsEqualTo(79);
    }

    private static readonly string[] Task14OperationIds =
    [
        "GetFleetOperations",
        "GetPartnerAccountContext",
        "BootstrapPartnerAccount",
        "GetCurrentPartnerAccount",
        "UpdateControlPlaneCapacityPolicy"
    ];

    private static readonly IReadOnlyDictionary<string, ExpectedMetadata> ExpectedRoutes =
        new Dictionary<string, ExpectedMetadata>(StringComparer.Ordinal)
        {
            ["GET /api/fleet"] = new(
                "GetFleetOperations",
                "Fleet",
                ControlPlaneApiPlatformExtensions.ReadRatePolicy,
                "",
                null,
                Responses(200, 400, 401, 403, 404, 429)),
            ["GET /api/partners"] = new(
                "GetPartnerAccountContext",
                "Partners",
                ControlPlaneApiPlatformExtensions.ReadRatePolicy,
                "",
                null,
                Responses(200, 401, 403)),
            ["GET /api/partners/current"] = new(
                "GetCurrentPartnerAccount",
                "Partners",
                ControlPlaneApiPlatformExtensions.ReadRatePolicy,
                "",
                null,
                Responses(200, 401, 403, 404)),
            ["POST /api/partners/bootstrap"] = new(
                "BootstrapPartnerAccount",
                "Partners",
                ControlPlaneApiPlatformExtensions.WriteRatePolicy,
                "Development only. Production partner identity is reconciled deterministically by MigrationService.",
                ControlPlaneMutationRelations.Bootstrap,
                Responses(200, 400, 401, 403, 409)),
            ["POST /api/partners/capacity-policy"] = new(
                "UpdateControlPlaneCapacityPolicy",
                "Partners",
                ControlPlaneApiPlatformExtensions.WriteRatePolicy,
                "",
                ControlPlaneMutationRelations.UpdateCapacity,
                Responses(200, 400, 401, 403, 404, 409))
        };

    private static string[] Responses(params int[] statusCodes) =>
        statusCodes.Select(statusCode => statusCode is >= 200 and < 300
                ? $"{statusCode}:application/json"
                : $"{statusCode}:application/problem+json")
            .ToArray();

    private static string ResponseContract(ProducesResponseTypeAttribute metadata)
    {
        var contentTypes = new MediaTypeCollection();
        ((IApiResponseMetadataProvider)metadata).SetContentTypes(contentTypes);
        return $"{metadata.StatusCode}:{string.Join(',', contentTypes.Order(StringComparer.Ordinal))}";
    }

    private static WebApplication BuildApp(string environmentName, bool includeForOpenApi)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environmentName
        });
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddPartnerBootstrapVisibility(
            builder.Environment.IsDevelopment() || includeForOpenApi);
        builder.Services.AddSingleton<ISender>(_ => null!);
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(PartnerController).Assembly);
        var app = builder.Build();
        app.MapControllers();
        return app;
    }

    private static IReadOnlyDictionary<string, RouteEndpoint> OwnedRoutes(WebApplication app) =>
        ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint => new
            {
                Endpoint = endpoint,
                Method = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.SingleOrDefault(),
                Path = $"/{endpoint.RoutePattern.RawText}"
            })
            .Where(item => item.Method is not null
                && (item.Path.StartsWith("/api/partners", StringComparison.Ordinal)
                    || item.Path == "/api/fleet"))
            .ToDictionary(
                item => $"{item.Method} {item.Path}",
                item => item.Endpoint,
                StringComparer.Ordinal);

    private static bool IsHttpMethod(string value) => value is
        "get" or "post" or "put" or "patch" or "delete";

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }

    private sealed record ExpectedMetadata(
        string Name,
        string Tag,
        string RatePolicy,
        string Description,
        string? MutationRelation,
        string[] Responses);
}

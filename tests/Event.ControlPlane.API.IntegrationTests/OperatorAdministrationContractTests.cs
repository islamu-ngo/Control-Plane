// ABOUTME: Verifies operator enrollment and administration endpoint policy and HAL contracts.
// ABOUTME: Ensures Pending users see only self and forbidden lifecycle actions are never advertised.

using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Operators;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Domain.Accounts;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Event.ControlPlane.API.Platform;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class OperatorAdministrationContractTests
{
    private static readonly Guid OperatorId =
        Guid.Parse("01980fce-a000-7000-8000-000000000001");

    [Test]
    public async Task EnrollmentAndAdministrationRoutes_UseDistinctPoliciesAndRegisteredRelations()
    {
        await using var app = BuildApp();

        var endpoints = Endpoints(app).ToDictionary(
            endpoint => $"/{endpoint.RoutePattern.RawText}",
            StringComparer.Ordinal);
        var self = endpoints["/api/operators/me"];
        await Assert.That(self.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
                .Single().Policy)
            .IsEqualTo(ControlPlaneJwtAuthenticationExtensions.HumanEnrollmentPolicy);

        foreach (var route in endpoints.Where(pair => pair.Key != "/api/operators/me"))
        {
            await Assert.That(route.Value.Metadata
                    .GetOrderedMetadata<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
                    .Single().Policy)
                .IsEqualTo(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy);
        }

        foreach (var endpoint in endpoints.Values.Where(endpoint =>
                     endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods
                         .Any(method => !HttpMethods.IsGet(method)) == true))
        {
            await Assert.That(endpoint.Metadata.GetMetadata<ControlPlaneMutationRelationMetadata>())
                .IsNotNull();
        }
    }

    [Test]
    public async Task OperatorResource_MaterializesOnlyApplicationApprovedActions()
    {
        var pending = OperatorResource.From(View(
            OperatorAccountStatus.Pending,
            [],
            new HashSet<OperatorAction> { OperatorAction.Activate }));
        var lastOwner = OperatorResource.From(View(
            OperatorAccountStatus.Active,
            [OperatorRole.Owner],
            new HashSet<OperatorAction>()));

        await Assert.That(pending.Links.Keys).IsEquivalentTo(["self", "activate"]);
        await Assert.That(lastOwner.Links.Keys).IsEquivalentTo(["self"]);
    }

    private static OperatorAccountView View(
        OperatorAccountStatus status,
        IReadOnlyList<OperatorRole> roles,
        IReadOnlySet<OperatorAction> actions) =>
        new(
            OperatorId,
            "opaque-keycloak-subject",
            status,
            roles,
            1,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            actions);

    private static WebApplication BuildApp()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddSingleton<ISender>(_ => null!);
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(ControlPlaneApiPlatformExtensions).Assembly);
        var app = builder.Build();
        app.MapControllers()
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);
        return app;
    }

    private static IEnumerable<RouteEndpoint> Endpoints(WebApplication app) =>
        ((IEndpointRouteBuilder)app).DataSources
        .SelectMany(source => source.Endpoints)
        .OfType<RouteEndpoint>()
        .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith(
            "api/operators",
            StringComparison.Ordinal) == true);
}

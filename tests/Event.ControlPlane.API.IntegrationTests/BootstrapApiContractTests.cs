// ABOUTME: Verifies the authenticated bootstrap HTTP surface, stable failures, and HAL affordance gating.
// ABOUTME: Proves secret-bearing requests stay bounded, redacted, rate-limited, and free of OpenAPI examples.

using System.Text.Json;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Initialization;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Features.Initialization;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class BootstrapApiContractTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Test]
    public async Task InitializationResource_AdvertisesBootstrapActionsOnlyWhileOpen()
    {
        var open = ControlPlaneInitializationResource.From(isOpen: true);
        var closed = ControlPlaneInitializationResource.From(isOpen: false);

        await Assert.That(open.Links.Keys).Contains("self");
        await Assert.That(open.Links.Keys).Contains(ControlPlaneMutationRelations.IssueBootstrapProof);
        await Assert.That(open.Links.Keys).Contains(ControlPlaneMutationRelations.ClaimFirstOwner);
        await Assert.That(open.Links.Keys).Contains(ControlPlaneMutationRelations.RotateBootstrapSecret);
        await Assert.That(closed.Links.Keys).IsEquivalentTo(["self"]);
    }

    [Test]
    public async Task BootstrapEndpoints_RequireBootstrapPolicyAndBoundedTransportMetadata()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddSingleton<ISender>(_ => null!);
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(ControlPlaneApiPlatformExtensions).Assembly);
        await using var app = builder.Build();
        app.MapControllers();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith(
                "api/initialization",
                StringComparison.Ordinal) == true)
            .ToArray();

        await Assert.That(endpoints.Length).IsEqualTo(4);
        foreach (var endpoint in endpoints)
        {
            await Assert.That(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                    .Select(value => value.Policy))
                .Contains(ControlPlaneJwtAuthenticationExtensions.HumanBootstrapPolicy);
            await Assert.That(endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName)
                .IsEqualTo(ControlPlaneApiPlatformExtensions.RegistrationRatePolicy);
            await Assert.That(endpoint.Metadata.GetMetadata<RequestTimeoutAttribute>()?.PolicyName)
                .IsEqualTo(endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(HttpMethods.Get) == true
                    ? ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy
                    : ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
        }

        var mutations = endpoints.Where(endpoint => endpoint.Metadata
            .GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(HttpMethods.Post) == true);
        foreach (var mutation in mutations)
        {
            await Assert.That(mutation.Metadata.GetOrderedMetadata<ControlPlaneMutationRelationMetadata>().Count)
                .IsEqualTo(1);
        }
    }

    [Test]
    public async Task BootstrapFailures_MapToStableSecretSafeProblems()
    {
        var cases = new (IResult Result, int Status, string Code)[]
        {
            (BootstrapHttpResults.Issue(new(BootstrapProofIssueStatus.Closed)), 409, "bootstrap_closed"),
            (BootstrapHttpResults.Issue(new(BootstrapProofIssueStatus.InvalidSecret)), 403, "bootstrap_invalid"),
            (BootstrapHttpResults.Issue(new(BootstrapProofIssueStatus.Conflict)), 409, "bootstrap_conflict"),
            (BootstrapHttpResults.Claim(new(BootstrapClaimStatus.Invalid)), 400, "bootstrap_invalid"),
            (BootstrapHttpResults.Claim(new(BootstrapClaimStatus.Expired)), 410, "bootstrap_expired"),
            (BootstrapHttpResults.Claim(new(BootstrapClaimStatus.Consumed)), 409, "bootstrap_consumed"),
            (BootstrapHttpResults.Claim(new(BootstrapClaimStatus.Conflict)), 409, "bootstrap_conflict"),
            (BootstrapHttpResults.Rotate(BootstrapSecretRotationStatus.Closed), 409, "bootstrap_closed")
        };

        foreach (var (result, status, code) in cases)
        {
            var problem = (ProblemHttpResult)result;
            await Assert.That(problem.ProblemDetails.Status).IsEqualTo(status);
            await Assert.That(problem.ProblemDetails.Extensions["code"]).IsEqualTo(code);
            await Assert.That(problem.ProblemDetails.Type).IsEqualTo(
                $"urn:event-control-plane:problem:{code}");
            await Assert.That(problem.ProblemDetails.Detail).DoesNotContain("secret-with-high-entropy");
        }
    }

    [Test]
    public async Task SecretBearingRequests_RedactStringRepresentations()
    {
        const string secret = "secret-with-high-entropy";

        await Assert.That(new IssueBootstrapProofRequest(secret).ToString()).DoesNotContain(secret);
        await Assert.That(new ClaimFirstOwnerRequest(secret).ToString()).DoesNotContain(secret);
        await Assert.That(new RotateBootstrapSecretRequest(secret, secret).ToString()).DoesNotContain(secret);
    }

    [Test]
    public async Task OpenApi_ExposesBootstrapBearerSurfaceWithoutCredentialExamples()
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/schemas/openapi.json")));
        var paths = document.RootElement.GetProperty("paths");
        var expected = new[]
        {
            "/api/initialization",
            "/api/initialization/proof",
            "/api/initialization/owner",
            "/api/initialization/secret"
        };
        foreach (var path in expected)
        {
            await Assert.That(paths.TryGetProperty(path, out _)).IsTrue();
        }

        var json = document.RootElement.GetRawText();
        await Assert.That(json).DoesNotContain("secret-with-high-entropy");
        foreach (var schemaName in new[]
                 {
                     nameof(IssueBootstrapProofRequest),
                     nameof(ClaimFirstOwnerRequest),
                     nameof(RotateBootstrapSecretRequest)
                 })
        {
            var schema = document.RootElement.GetProperty("components").GetProperty("schemas")
                .GetProperty(schemaName);
            await Assert.That(schema.GetRawText()).DoesNotContain("\"example\"");
        }
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate the repository root.");
    }
}

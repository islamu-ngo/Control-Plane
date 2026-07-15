// ABOUTME: Verifies authorization absence, denial, and dependency failure remain distinct RFC7807 responses.
// ABOUTME: Proves Cerbos readiness is coarse, fail-closed, and free of endpoint or exception details.

using System.Net;
using System.Text.Json;
using Event.ControlPlane.API.Health;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Infrastructure.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class AuthorizationFailureSemanticsTests
{
    [Test]
    [Arguments("not-found", ApplicationErrorCategory.NotFound, HttpStatusCode.NotFound, "Not Found")]
    [Arguments("denied", ApplicationErrorCategory.Authorization, HttpStatusCode.Forbidden, "Forbidden")]
    [Arguments("service-unavailable", ApplicationErrorCategory.Dependency, HttpStatusCode.ServiceUnavailable, "Authorization Service Unavailable")]
    public async Task AuthorizationFailure_MapsToDistinctStableProblem(
        string code,
        ApplicationErrorCategory category,
        HttpStatusCode expectedStatus,
        string expectedTitle)
    {
        await using WebApplication app = await StartFailureAppAsync(code, category);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        using HttpResponseMessage response = await client.GetAsync("/failure");
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        await Assert.That(response.StatusCode).IsEqualTo(expectedStatus);
        await Assert.That(problem.RootElement.GetProperty("title").GetString()).IsEqualTo(expectedTitle);
        await Assert.That(problem.RootElement.GetProperty("code").GetString()).IsEqualTo($"authorization_{code}");
        await Assert.That(problem.RootElement.GetProperty("type").GetString())
            .IsEqualTo($"urn:event-control-plane:problem:authorization_{code}");
    }

    [Test]
    public async Task CerbosReadiness_VerifiesExpectedBundleAndReportsFailuresWithoutDetails()
    {
        IOptions<CerbosOptions> options = Options.Create(new CerbosOptions
        {
            PolicyBundleVersion = "20260715_1"
        });
        var allowed = new CerbosHealthCheck(
            new StubDecisionClient(CerbosDecisionOutcome.Allow),
            options);
        var denied = new CerbosHealthCheck(
            new StubDecisionClient(CerbosDecisionOutcome.Deny),
            options);
        var unavailable = new CerbosHealthCheck(
            new StubDecisionClient(CerbosDecisionOutcome.Unavailable),
            options);
        var faulted = new CerbosHealthCheck(new StubDecisionClient(
            new InvalidOperationException("secret https://cerbos.internal:3593")), options);

        HealthCheckResult allowedResult = await allowed.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);
        HealthCheckResult deniedResult = await denied.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);
        HealthCheckResult unavailableResult = await unavailable.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);
        HealthCheckResult faultedResult = await faulted.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        await Assert.That(allowedResult.Status).IsEqualTo(HealthStatus.Healthy);
        await Assert.That(allowedResult.Data["expectedPolicyBundleVersion"]).IsEqualTo("20260715_1");
        await Assert.That(allowedResult.Data["loadedPolicyBundleVersion"]).IsEqualTo("20260715_1");
        await Assert.That(deniedResult.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(deniedResult.Description).IsEqualTo("Cerbos policy bundle version is unavailable.");
        await Assert.That(unavailableResult.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(faultedResult.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(unavailableResult.Description).IsEqualTo("Cerbos authorization is unavailable.");
        await Assert.That(faultedResult.Description).IsEqualTo("Cerbos authorization readiness failed.");
        await Assert.That(faultedResult.Description).DoesNotContain("cerbos.internal");
        await Assert.That(faultedResult.Exception).IsNull();
    }

    private static async Task<WebApplication> StartFailureAppAsync(
        string code,
        ApplicationErrorCategory category)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseSerilog((_, _, configuration) => configuration.WriteTo.Console());
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        var app = builder.Build();
        app.UseControlPlaneApiPlatform();
        app.MapGet("/failure", () => ThrowAuthorizationFailure(code, category));
        await app.StartAsync();
        return app;
    }

    private static IResult ThrowAuthorizationFailure(
        string code,
        ApplicationErrorCategory category) =>
        throw new RequestAuthorizationException(new ApplicationError(
            $"authorization_{code}",
            category,
            "The authorization request failed."));

    private sealed class StubDecisionClient : ICerbosDecisionClient
    {
        private readonly CerbosDecisionOutcome _outcome;
        private readonly Exception? _exception;

        public StubDecisionClient(CerbosDecisionOutcome outcome) => _outcome = outcome;

        public StubDecisionClient(Exception exception) => _exception = exception;

        public Task<CerbosDecisionResult> CheckAsync(
            CerbosCheck check,
            CancellationToken cancellationToken) =>
            _exception is null
                ? Task.FromResult(new CerbosDecisionResult(_outcome))
                : Task.FromException<CerbosDecisionResult>(_exception);

        public Task<CerbosBatchDecisionResult> CheckBatchAsync(
            CerbosBatchCheck check,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}

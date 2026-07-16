// ABOUTME: Verifies MVC automatic model-state failures preserve the legacy Control Plane RFC7807 contract.
// ABOUTME: Exercises missing and malformed Task 12 support-grant bodies through a real HTTP listener.

using System.Net;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Support;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class ControlPlaneMvcModelStateParityTests
{
    private const string InvalidRequestType = "urn:event-control-plane:problem:invalid_request";
    private const string InvalidRequestDetail =
        "The request body, headers, or route values are invalid.";

    [Test]
    public async Task MissingOrMalformedSupportGrantBody_ReturnsLegacyInvalidRequestProblem()
    {
        await using WebApplication app = await StartAppAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        using HttpResponseMessage missing = await client.PostAsync(
            "/api/support-grants",
            new StringContent(string.Empty, Encoding.UTF8, "application/json"));
        await AssertInvalidRequestAsync(missing);

        const string malformed = """
            {
              "customerAccountId": "01981f71-0000-7000-8000-000000000011",
              "managedEventInstanceId": "01981f71-0000-7000-8000-000000000012",
              "ticketReference": "SUP-42",
              "reason": "Bounded investigation",
              "accessMode": "not-a-support-mode",
              "actions": ["read"],
              "expiresAt": "2026-07-16T12:00:00Z"
            }
            """;
        using HttpResponseMessage invalidEnum = await client.PostAsync(
            "/api/support-grants",
            new StringContent(malformed, Encoding.UTF8, "application/json"));
        await AssertInvalidRequestAsync(invalidEnum);
    }

    private static async Task AssertInvalidRequestAsync(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync();
        using JsonDocument problem = JsonDocument.Parse(body);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        await Assert.That(problem.RootElement.GetProperty("type").GetString())
            .IsEqualTo(InvalidRequestType);
        await Assert.That(problem.RootElement.GetProperty("title").GetString())
            .IsEqualTo("Invalid Request");
        await Assert.That(problem.RootElement.GetProperty("status").GetInt32())
            .IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(problem.RootElement.GetProperty("detail").GetString())
            .IsEqualTo(InvalidRequestDetail);
        await Assert.That(problem.RootElement.GetProperty("code").GetString())
            .IsEqualTo("invalid_request");
    }

    private static async Task<WebApplication> StartAppAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseSerilog((_, _, configuration) => configuration
            .MinimumLevel.Fatal()
            .WriteTo.Console());
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(
                ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy,
                policy => policy.RequireAssertion(_ => true));
        builder.Services.AddSingleton<ICurrentActor, Task11CurrentActor>();
        builder.Services.AddSingleton<ICerbosDecisionClient>(
            new Task11RecordingDecisionClient(Task11DecisionMode.Allow));
        builder.Services.AddMediatR(configuration =>
            configuration.RegisterServicesFromAssemblyContaining<ControlPlaneMvcModelStateParityTests>());
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(SupportGrantController).Assembly);

        WebApplication app = builder.Build();
        app.UseControlPlaneApiPlatform();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }
}

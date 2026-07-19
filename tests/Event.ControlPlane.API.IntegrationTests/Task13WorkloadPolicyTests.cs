// ABOUTME: Proves actor-partitioned rate limits and bounded workload timeouts through real Kestrel HTTP.
// ABOUTME: Rejects spoofed identity/IP buckets and verifies timeout cancellation without rewriting started responses.

using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.RateLimiting;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Onboarding;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Webhooks;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Serilog;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class Task13WorkloadPolicyTests
{
    private const string ProbeTimeoutPolicy = "task-13-probe-timeout";
    private const string ClientAbortTimeoutPolicy = "task-13-client-abort";
    private const string AuthenticationOrderRatePolicy = "task-13-authentication-order";
    private const string BlockingAuthorizationPolicy = "task-13-blocking-authorization";
    private const string PartnerId = "01980e90-4a80-7000-8000-000000000001";
    private const string OtherPartnerId = "01980e90-4a80-7000-8000-000000000002";

    [Test]
    public async Task ValidatedActors_ShareTheirOwnBucket_WithoutCrossActorExhaustion()
    {
        await using var fixture = await StartAppAsync(trustLoopbackProxy: false);

        for (var index = 0; index < 29; index++)
        {
            using HttpResponseMessage accepted = await SendAsync(
                fixture.Client,
                "/human-a",
                "Bearer human:alice");
            await Assert.That(accepted.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }

        using (HttpResponseMessage shared = await SendAsync(
                   fixture.Client,
                   "/human-b",
                   "Bearer human:alice"))
        {
            await Assert.That(shared.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }

        using (HttpResponseMessage rejected = await SendAsync(
                   fixture.Client,
                   "/human-a",
                   "Bearer human:alice"))
        {
            await AssertRateLimitProblemAsync(rejected, "30");
        }

        using (HttpResponseMessage otherHuman = await SendAsync(
                   fixture.Client,
                   "/human-a",
                   "Bearer human:bob"))
        {
            await Assert.That(otherHuman.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }

        using (HttpResponseMessage partner = await SendAsync(
                   fixture.Client,
                   "/partner",
                   $"Bearer partner:{PartnerId}:alice"))
        {
            await Assert.That(partner.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }
    }

    [Test]
    public async Task MissingAuthentication_UsesRemoteIp_AndOnlyTrustedProxyForwardingSplitsRegistration()
    {
        await using (var untrusted = await StartAppAsync(trustLoopbackProxy: false))
        {
            for (var index = 0; index < 30; index++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "/human-a");
                request.Headers.TryAddWithoutValidation("X-Actor-Subject", $"spoof-{index}");
                request.Headers.TryAddWithoutValidation("X-Forwarded-For", $"198.51.100.{index + 1}");
                using HttpResponseMessage unauthorized = await untrusted.Client.SendAsync(request);
                await Assert.That(unauthorized.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            }

            using var spoof = new HttpRequestMessage(HttpMethod.Get, "/human-a");
            spoof.Headers.TryAddWithoutValidation("X-Actor-Subject", "new-bucket");
            spoof.Headers.TryAddWithoutValidation("X-Forwarded-For", "203.0.113.200");
            using HttpResponseMessage rejected = await untrusted.Client.SendAsync(spoof);
            await AssertRateLimitProblemAsync(rejected, "30");
        }

        await using var trusted = await StartAppAsync(trustLoopbackProxy: true);
        for (var index = 0; index < 10; index++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/registration");
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", "198.51.100.10");
            using HttpResponseMessage accepted = await trusted.Client.SendAsync(request);
            await Assert.That(accepted.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }

        using (var sameIpWithActor = new HttpRequestMessage(HttpMethod.Get, "/registration"))
        {
            sameIpWithActor.Headers.TryAddWithoutValidation(
                "X-Forwarded-For",
                "::ffff:198.51.100.10");
            sameIpWithActor.Headers.TryAddWithoutValidation("Authorization", "Bearer human:alice");
            using HttpResponseMessage rejected = await trusted.Client.SendAsync(sameIpWithActor);
            await AssertRateLimitProblemAsync(rejected, "10");
        }

        using (var differentForwardedIp = new HttpRequestMessage(HttpMethod.Get, "/registration"))
        {
            differentForwardedIp.Headers.TryAddWithoutValidation("X-Forwarded-For", "198.51.100.11");
            using HttpResponseMessage accepted = await trusted.Client.SendAsync(differentForwardedIp);
            await Assert.That(accepted.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }
    }

    [Test]
    public async Task ArbitraryAuthorizationValues_CannotSplitUnauthenticatedOrRegistrationIpBuckets()
    {
        await using (var unauthenticated = await StartAppAsync(trustLoopbackProxy: false))
        {
            for (var index = 0; index < 30; index++)
            {
                using HttpResponseMessage unauthorized = await SendAsync(
                    unauthenticated.Client,
                    "/human-a",
                    $"Bearer invalid-{index}");
                await Assert.That(unauthorized.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            }

            using HttpResponseMessage rejected = await SendAsync(
                unauthenticated.Client,
                "/human-a",
                "Bearer invalid-new-bucket");
            await AssertRateLimitProblemAsync(rejected, "30");
        }

        await using var registration = await StartAppAsync(trustLoopbackProxy: true);
        for (var index = 0; index < 10; index++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/registration");
            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer invalid-{index}");
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", "198.51.100.30");
            using HttpResponseMessage accepted = await registration.Client.SendAsync(request);
            await Assert.That(accepted.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }

        using var exhausted = new HttpRequestMessage(HttpMethod.Get, "/registration");
        exhausted.Headers.TryAddWithoutValidation("Authorization", "Bearer invalid-new-bucket");
        exhausted.Headers.TryAddWithoutValidation("X-Forwarded-For", "198.51.100.30");
        using HttpResponseMessage registrationRejected = await registration.Client.SendAsync(exhausted);
        await AssertRateLimitProblemAsync(registrationRejected, "10");
    }

    [Test]
    public async Task PartnerBucket_UsesBothPartnerUuidAndSubject()
    {
        await using var fixture = await StartAppAsync(trustLoopbackProxy: false);

        for (var index = 0; index < 29; index++)
        {
            using HttpResponseMessage accepted = await SendAsync(
                fixture.Client,
                "/partner-a",
                $"Bearer partner:{PartnerId}:shared-subject");
            await Assert.That(accepted.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }

        using (HttpResponseMessage sharedAcrossRoutes = await SendAsync(
                   fixture.Client,
                   "/partner-b",
                   $"Bearer partner:{PartnerId}:shared-subject"))
        {
            await Assert.That(sharedAcrossRoutes.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }

        using (HttpResponseMessage rejected = await SendAsync(
                   fixture.Client,
                   "/partner-a",
                   $"Bearer partner:{PartnerId}:shared-subject"))
        {
            await AssertRateLimitProblemAsync(rejected, "30");
        }

        using (HttpResponseMessage otherPartner = await SendAsync(
                   fixture.Client,
                   "/partner-a",
                   $"Bearer partner:{OtherPartnerId}:shared-subject"))
        {
            await Assert.That(otherPartner.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }

        using (HttpResponseMessage otherSubject = await SendAsync(
                   fixture.Client,
                   "/partner-a",
                   $"Bearer partner:{PartnerId}:other-subject"))
        {
            await Assert.That(otherSubject.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }
    }

    [Test]
    public async Task ConcurrentRequests_ExhaustOnlyTheSharedActorBucket()
    {
        await using var fixture = await StartAppAsync(trustLoopbackProxy: false);
        Task<HttpStatusCode[]> alice = Task.WhenAll(Enumerable.Range(0, 40).Select(index =>
            SendStatusAsync(index % 2 == 0 ? "/human-a" : "/human-b", "Bearer human:alice")));
        Task<HttpStatusCode[]> bob = Task.WhenAll(Enumerable.Range(0, 5).Select(index =>
            SendStatusAsync(index % 2 == 0 ? "/human-a" : "/human-b", "Bearer human:bob")));
        Task<HttpStatusCode[]> partner = Task.WhenAll(Enumerable.Range(0, 5).Select(index =>
            SendStatusAsync(
                index % 2 == 0 ? "/partner-a" : "/partner-b",
                $"Bearer partner:{PartnerId}:alice")));

        await Task.WhenAll(alice, bob, partner);

        await Assert.That(alice.Result.Count(status => status == HttpStatusCode.NoContent))
            .IsEqualTo(30);
        await Assert.That(alice.Result.Count(status => status == HttpStatusCode.TooManyRequests))
            .IsEqualTo(10);
        await Assert.That(bob.Result.All(status => status == HttpStatusCode.NoContent)).IsTrue();
        await Assert.That(partner.Result.All(status => status == HttpStatusCode.NoContent)).IsTrue();

        async Task<HttpStatusCode> SendStatusAsync(string path, string authorization)
        {
            using HttpResponseMessage response = await SendAsync(fixture.Client, path, authorization);
            return response.StatusCode;
        }
    }

    [Test]
    public async Task ReadPolicy_AdmitsExactly300_ThenWritesComplete429()
    {
        await using var fixture = await StartAppAsync(trustLoopbackProxy: false);
        HttpStatusCode[] admitted = await Task.WhenAll(Enumerable.Range(0, 300).Select(
            _ => SendStatusAsync()));

        await Assert.That(admitted.All(status => status == HttpStatusCode.NoContent)).IsTrue();
        using HttpResponseMessage rejected = await SendAsync(
            fixture.Client,
            "/human-read",
            "Bearer human:reader");
        await AssertRateLimitProblemAsync(rejected, "300");

        async Task<HttpStatusCode> SendStatusAsync()
        {
            using HttpResponseMessage response = await SendAsync(
                fixture.Client,
                "/human-read",
                "Bearer human:reader");
            return response.StatusCode;
        }
    }

    [Test]
    public async Task Authentication_CompletesBeforeRateLimitPartitioning()
    {
        await using var fixture = await StartAppAsync(trustLoopbackProxy: false);
        using HttpResponseMessage response = await SendAsync(
            fixture.Client,
            "/authentication-order",
            "Bearer human:alice");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await Assert.That(await fixture.AuthenticationOrder.RateLimiterObservedAuthentication.Task)
            .IsTrue();
    }

    [Test]
    public async Task Timeout_CancelsAuthentication_AndWritesComplete504()
    {
        await using var fixture = await StartAppAsync(trustLoopbackProxy: false);
        var stopwatch = Stopwatch.StartNew();
        using HttpResponseMessage response = await SendAsync(
            fixture.Client,
            "/slow-authentication",
            "Bearer blocking");
        stopwatch.Stop();

        await AssertTimeoutProblemAsync(response, "/slow-authentication");
        await fixture.AuthenticationOrder.AuthenticationStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await fixture.AuthenticationOrder.AuthenticationCancelled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(2));
    }

    [Test]
    public async Task Timeout_CancelsAuthorization_AndWritesComplete504()
    {
        await using var fixture = await StartAppAsync(trustLoopbackProxy: false);
        var stopwatch = Stopwatch.StartNew();
        using HttpResponseMessage response = await SendAsync(
            fixture.Client,
            "/slow-authorization",
            "Bearer human:alice");
        stopwatch.Stop();

        await AssertTimeoutProblemAsync(response, "/slow-authorization");
        await fixture.AuthenticationOrder.AuthorizationStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await fixture.AuthenticationOrder.AuthorizationCancelled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(2));
    }

    [Test]
    public async Task Timeout_CancelsHandler_Writes504_AndDoesNotRewriteAbortOrStartedStream()
    {
        await using var fixture = await StartAppAsync(trustLoopbackProxy: false);
        var stopwatch = Stopwatch.StartNew();
        using HttpResponseMessage timeout = await SendAsync(
            fixture.Client,
            "/slow",
            "Bearer human:alice");
        stopwatch.Stop();

        await AssertTimeoutProblemAsync(timeout, "/slow");
        await fixture.TimedOut.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(2));

        using var abort = new HttpRequestMessage(HttpMethod.Get, "/client-abort");
        abort.Headers.TryAddWithoutValidation("Authorization", "Bearer human:alice");
        using var abortCancellation = new CancellationTokenSource();
        Task<HttpResponseMessage> abortRequest = fixture.Client.SendAsync(abort, abortCancellation.Token);
        await fixture.ClientAbortStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var abortStopwatch = Stopwatch.StartNew();
        abortCancellation.Cancel();
        Exception? abortException = null;
        try
        {
            using HttpResponseMessage _ = await abortRequest;
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException)
        {
            abortException = exception;
        }
        await Assert.That(abortException).IsNotNull();
        await fixture.ClientAborted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        abortStopwatch.Stop();
        await Assert.That(abortStopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(2));

        using var streamRequest = new HttpRequestMessage(HttpMethod.Get, "/stream");
        streamRequest.Headers.TryAddWithoutValidation("Authorization", "Bearer human:alice");
        using HttpResponseMessage streamResponse = await fixture.Client.SendAsync(
            streamRequest,
            HttpCompletionOption.ResponseHeadersRead);
        await Assert.That(streamResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await using Stream stream = await streamResponse.Content.ReadAsStreamAsync();
        using var received = new MemoryStream();
        HttpIOException? streamEnded = null;
        try
        {
            await stream.CopyToAsync(received);
        }
        catch (HttpIOException exception)
            when (exception.HttpRequestError == HttpRequestError.ResponseEnded)
        {
            streamEnded = exception;
        }
        await fixture.StreamTimedOut.Task.WaitAsync(TimeSpan.FromSeconds(2));
        string streamBody = Encoding.UTF8.GetString(received.ToArray());
        await Assert.That(streamResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(streamEnded).IsNotNull();
        await Assert.That(streamBody).IsEqualTo("started");
        await Assert.That(streamBody).DoesNotContain("request_timeout");
        await Assert.That(streamBody).DoesNotContain("application/problem+json");
    }

    [Test]
    public async Task Catalog_AndBffClientBound_AreExact()
    {
        await using var fixture = await StartAppAsync(trustLoopbackProxy: false);
        RequestTimeoutOptions policies = fixture.App.Services
            .GetRequiredService<IOptions<RequestTimeoutOptions>>()
            .Value;

        await Assert.That(policies.Policies[ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy].Timeout)
            .IsEqualTo(TimeSpan.FromSeconds(10));
        await Assert.That(policies.Policies[ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy].Timeout)
            .IsEqualTo(TimeSpan.FromSeconds(20));
        await Assert.That(policies.Policies[ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy].Timeout)
            .IsEqualTo(TimeSpan.FromSeconds(30));
        await Assert.That(policies.Policies[ControlPlaneApiPlatformExtensions.EvidenceExportTimeoutPolicy].Timeout)
            .IsEqualTo(TimeSpan.FromSeconds(60));

        string program = await File.ReadAllTextAsync(Path.Combine(
            FindRepositoryRoot(),
            "src/Event.ControlPlane.Blazor/Program.cs"));
        await Assert.That(program).Contains("AddHttpClient<BootstrapBffService>");
        await Assert.That(program).Contains("AddHttpClient<IControlPlaneApiClient, ControlPlaneApiClient>");
        await Assert.That(program.Split("client.Timeout = TimeSpan.FromSeconds(65);", StringSplitOptions.None))
            .Count().IsEqualTo(3);
    }

    [Test]
    public async Task ProviderOperationController_CancelsOutboundProvider_AndReturns504BeforeClientBound()
    {
        await using ProviderFixture fixture = await StartProviderAppAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/portal-access");
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            $"Bearer partner:{PartnerId}:provider-subject");
        var stopwatch = Stopwatch.StartNew();
        using HttpResponseMessage response = await fixture.Client.SendAsync(request);
        stopwatch.Stop();

        await Assert.That(fixture.Client.Timeout).IsEqualTo(TimeSpan.FromSeconds(65));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.GatewayTimeout);
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        using (JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            await Assert.That(problem.RootElement.GetProperty("type").GetString())
                .IsEqualTo("urn:event-control-plane:problem:request_timeout");
            await Assert.That(problem.RootElement.GetProperty("title").GetString())
                .IsEqualTo("Gateway Timeout");
            await Assert.That(problem.RootElement.GetProperty("status").GetInt32()).IsEqualTo(504);
            await Assert.That(problem.RootElement.GetProperty("code").GetString())
                .IsEqualTo("request_timeout");
            await Assert.That(problem.RootElement.GetProperty("detail").GetString())
                .IsNotNullOrWhiteSpace();
            await Assert.That(problem.RootElement.GetProperty("instance").GetString())
                .IsEqualTo("/api/webhooks/portal-access");
            await Assert.That(problem.RootElement.GetProperty("traceId").GetString())
                .IsNotNullOrWhiteSpace();
            await Assert.That(problem.RootElement.GetProperty("timestamp").GetDateTimeOffset())
                .IsNotEqualTo(default);
            string correlationId = problem.RootElement.GetProperty("correlationId").GetString()!;
            await Assert.That(correlationId).IsNotNullOrWhiteSpace();
            await Assert.That(response.Headers.GetValues(
                    ControlPlaneApiPlatformExtensions.CorrelationHeader).Single())
                .IsEqualTo(correlationId);
        }
        await fixture.Publisher.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await fixture.Publisher.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(2));
    }

    private static async Task<WorkloadFixture> StartAppAsync(bool trustLoopbackProxy)
    {
        var timedOut = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clientAbortStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clientAborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var streamTimedOut = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var authenticationOrder = new AuthenticationOrderProbe();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseSerilog((_, _, configuration) => configuration.MinimumLevel.Fatal());
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddSingleton(authenticationOrder);
        builder.Services.AddSingleton<IAuthorizationHandler>(
            new BlockingAuthorizationHandler(authenticationOrder));
        builder.Services.AddRateLimiter(options => options.AddPolicy(
            AuthenticationOrderRatePolicy,
            context =>
            {
                authenticationOrder.RateLimiterObservedAuthentication.TrySetResult(
                    context.User.Identity?.IsAuthenticated == true
                    && context.Items[RequestContextKeys.CurrentActorKind] is
                        CurrentActorKind.HumanOperator);
                return RateLimitPartition.GetNoLimiter(AuthenticationOrderRatePolicy);
            }));
        builder.Services.PostConfigure<ForwardedHeadersOptions>(options =>
        {
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Add(trustLoopbackProxy
                ? IPAddress.Loopback
                : IPAddress.Parse("192.0.2.250"));
        });
        builder.Services.AddRequestTimeouts(options =>
        {
            options.AddPolicy(ProbeTimeoutPolicy, new RequestTimeoutPolicy
            {
                Timeout = TimeSpan.FromMilliseconds(75),
                TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
                WriteTimeoutResponse = ControlPlaneApiPlatformExtensions.WriteTimeoutProblemAsync
            });
            options.AddPolicy(ClientAbortTimeoutPolicy, TimeSpan.FromSeconds(30));
        });
        builder.Services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme =
                    ControlPlaneJwtAuthenticationExtensions.EndpointAuthenticationScheme;
                options.DefaultChallengeScheme =
                    ControlPlaneJwtAuthenticationExtensions.EndpointAuthenticationScheme;
            })
            .AddPolicyScheme(
                ControlPlaneJwtAuthenticationExtensions.EndpointAuthenticationScheme,
                ControlPlaneJwtAuthenticationExtensions.EndpointAuthenticationScheme,
                options => options.ForwardDefaultSelector =
                    ControlPlaneJwtAuthenticationExtensions.SelectAuthenticationScheme)
            .AddScheme<AuthenticationSchemeOptions, WorkloadAuthenticationHandler>(
                ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme,
                _ => { })
            .AddScheme<AuthenticationSchemeOptions, WorkloadAuthenticationHandler>(
                ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme,
                _ => { });
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy, policy =>
            {
                policy.AddAuthenticationSchemes(
                    ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme);
                policy.RequireAuthenticatedUser();
            })
            .AddPolicy(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy, policy =>
            {
                policy.AddAuthenticationSchemes(
                    ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme);
                policy.RequireAuthenticatedUser();
            })
            .AddPolicy(BlockingAuthorizationPolicy, policy =>
            {
                policy.AddAuthenticationSchemes(
                    ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme);
                policy.RequireAuthenticatedUser();
                policy.AddRequirements(new BlockingAuthorizationRequirement());
            });

        WebApplication app = builder.Build();
        app.UseControlPlaneApiPlatform();
        app.MapGet("/human-a", () => TypedResults.NoContent())
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
        app.MapGet("/human-b", () => TypedResults.NoContent())
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
        app.MapGet("/human-read", () => TypedResults.NoContent())
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy);
        app.MapGet("/partner", () => TypedResults.NoContent())
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
        app.MapGet("/partner-a", () => TypedResults.NoContent())
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
        app.MapGet("/partner-b", () => TypedResults.NoContent())
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
        app.MapGet("/registration", () => TypedResults.NoContent())
            .AllowAnonymous()
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.RegistrationRatePolicy)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
        app.MapGet("/authentication-order", () => TypedResults.NoContent())
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .RequireRateLimiting(AuthenticationOrderRatePolicy)
            .WithRequestTimeout(ProbeTimeoutPolicy);
        app.MapGet("/slow-authentication", () => TypedResults.NoContent())
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .RequireRateLimiting(AuthenticationOrderRatePolicy)
            .WithRequestTimeout(ProbeTimeoutPolicy);
        app.MapGet("/slow-authorization", () => TypedResults.NoContent())
            .RequireAuthorization(BlockingAuthorizationPolicy)
            .WithRequestTimeout(ProbeTimeoutPolicy);
        app.MapGet("/slow", async (HttpContext context) =>
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
                }
                finally
                {
                    timedOut.TrySetResult();
                }
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithRequestTimeout(ProbeTimeoutPolicy);
        app.MapGet("/client-abort", async (HttpContext context) =>
            {
                clientAbortStarted.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
                }
                finally
                {
                    clientAborted.TrySetResult();
                }
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithRequestTimeout(ClientAbortTimeoutPolicy);
        app.MapGet("/stream", async context =>
            {
                context.Response.ContentType = "text/plain";
                await context.Response.WriteAsync("started", context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
                }
                finally
                {
                    streamTimedOut.TrySetResult();
                }
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithRequestTimeout(ProbeTimeoutPolicy);
        await app.StartAsync();

        var client = new HttpClient
        {
            BaseAddress = new Uri(app.Urls.Single()),
            Timeout = TimeSpan.FromSeconds(5)
        };
        return new WorkloadFixture(
            app,
            client,
            timedOut,
            clientAbortStarted,
            clientAborted,
            streamTimedOut,
            authenticationOrder);
    }

    private static async Task<ProviderFixture> StartProviderAppAsync()
    {
        var publisher = new CancellableSvixPublisher();
        var partnerId = Guid.Parse(PartnerId);
        var now = DateTimeOffset.UtcNow;
        var partner = PartnerAccount.Create(partnerId, "Provider timeout partner", now);
        var mapping = PartnerWebhookApplication.Create(
            Guid.CreateVersion7(),
            partnerId,
            "app_provider_timeout",
            now);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseSerilog((_, _, configuration) => configuration.MinimumLevel.Fatal());
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.PostConfigure<RequestTimeoutOptions>(options =>
            options.Policies[ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy] =
                new RequestTimeoutPolicy
                {
                    Timeout = TimeSpan.FromMilliseconds(75),
                    TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
                    WriteTimeoutResponse = ControlPlaneApiPlatformExtensions.WriteTimeoutProblemAsync
                });
        builder.Services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme =
                    ControlPlaneJwtAuthenticationExtensions.EndpointAuthenticationScheme;
                options.DefaultChallengeScheme =
                    ControlPlaneJwtAuthenticationExtensions.EndpointAuthenticationScheme;
            })
            .AddPolicyScheme(
                ControlPlaneJwtAuthenticationExtensions.EndpointAuthenticationScheme,
                ControlPlaneJwtAuthenticationExtensions.EndpointAuthenticationScheme,
                options => options.ForwardDefaultSelector =
                    ControlPlaneJwtAuthenticationExtensions.SelectAuthenticationScheme)
            .AddScheme<AuthenticationSchemeOptions, WorkloadAuthenticationHandler>(
                ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme,
                _ => { })
            .AddScheme<AuthenticationSchemeOptions, WorkloadAuthenticationHandler>(
                ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme,
                _ => { });
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy, policy =>
            {
                policy.AddAuthenticationSchemes(
                    ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme);
                policy.RequireAuthenticatedUser();
            });
        var actor = new PartnerActor(partnerId);
        var partnerRepository = new PartnerRepository(partner);
        var applicationRepository = new PartnerWebhookApplicationRepository(mapping);
        var unitOfWork = new ImmediateUnitOfWork();
        var uuidGenerator = new VersionSevenUuidGenerator();
        var clock = new FixedClock(now);
        var handler = new CreateWebhookPortalAccessCommandHandler(
            actor,
            partnerRepository,
            applicationRepository,
            publisher,
            unitOfWork,
            uuidGenerator,
            clock);
        ISender sender = DispatchProxy.Create<ISender, ProviderSenderProxy>();
        ((ProviderSenderProxy)sender).Handler = handler;
        builder.Services.AddSingleton(sender);
        builder.Services.AddSingleton<ICurrentActor>(actor);
        builder.Services.AddSingleton<IPartnerAccountRepository>(partnerRepository);
        builder.Services.AddSingleton<IPartnerWebhookApplicationRepository>(applicationRepository);
        builder.Services.AddSingleton<ISvixMessagePublisher>(publisher);
        builder.Services.AddSingleton<IUnitOfWork>(unitOfWork);
        builder.Services.AddSingleton<IUuidGenerator>(uuidGenerator);
        builder.Services.AddSingleton<IClock>(clock);
        builder.Services.AddSingleton<ICerbosDecisionClient>(
            new Task11RecordingDecisionClient(Task11DecisionMode.Allow));
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(WebhookPortalController).Assembly);

        WebApplication app = builder.Build();
        app.UseControlPlaneApiPlatform();
        app.MapControllers();
        await app.StartAsync();
        var client = new HttpClient
        {
            BaseAddress = new Uri(app.Urls.Single()),
            Timeout = TimeSpan.FromSeconds(65)
        };
        return new ProviderFixture(app, client, publisher);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        string path,
        string authorization)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        return await client.SendAsync(request);
    }

    private static async Task AssertRateLimitProblemAsync(
        HttpResponseMessage response,
        string limit)
    {
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
        await Assert.That(response.Headers.RetryAfter).IsNotNull();
        await Assert.That(response.Headers.RetryAfter?.Delta > TimeSpan.Zero).IsTrue();
        await Assert.That(response.Headers.GetValues("X-RateLimit-Limit").Single()).IsEqualTo(limit);
        await Assert.That(response.Headers.GetValues("X-RateLimit-Remaining").Single()).IsEqualTo("0");
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        await Assert.That(problem.RootElement.GetProperty("type").GetString())
            .IsEqualTo("urn:event-control-plane:problem:rate-limit");
        await Assert.That(problem.RootElement.GetProperty("title").GetString())
            .IsEqualTo("Too Many Requests");
        await Assert.That(problem.RootElement.GetProperty("status").GetInt32()).IsEqualTo(429);
        await Assert.That(problem.RootElement.GetProperty("code").GetString())
            .IsEqualTo("rate_limit_exceeded");
        await Assert.That(problem.RootElement.GetProperty("detail").GetString())
            .IsEqualTo("The request rate limit was exceeded.");
        await Assert.That(problem.RootElement.GetProperty("instance").GetString())
            .IsEqualTo(response.RequestMessage?.RequestUri?.AbsolutePath);
        await Assert.That(problem.RootElement.GetProperty("traceId").GetString()).IsNotNullOrWhiteSpace();
        await Assert.That(problem.RootElement.GetProperty("timestamp").GetDateTimeOffset())
            .IsNotEqualTo(default);
        string correlationId = problem.RootElement.GetProperty("correlationId").GetString()!;
        await Assert.That(response.Headers.GetValues(
                ControlPlaneApiPlatformExtensions.CorrelationHeader).Single())
            .IsEqualTo(correlationId);
    }

    private static async Task AssertTimeoutProblemAsync(
        HttpResponseMessage response,
        string instance)
    {
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.GatewayTimeout);
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        await Assert.That(problem.RootElement.GetProperty("type").GetString())
            .IsEqualTo("urn:event-control-plane:problem:request_timeout");
        await Assert.That(problem.RootElement.GetProperty("title").GetString())
            .IsEqualTo("Gateway Timeout");
        await Assert.That(problem.RootElement.GetProperty("status").GetInt32()).IsEqualTo(504);
        await Assert.That(problem.RootElement.GetProperty("code").GetString())
            .IsEqualTo("request_timeout");
        await Assert.That(problem.RootElement.GetProperty("detail").GetString())
            .IsEqualTo("The request did not complete within its bounded timeout.");
        await Assert.That(problem.RootElement.GetProperty("instance").GetString()).IsEqualTo(instance);
        await Assert.That(problem.RootElement.GetProperty("traceId").GetString())
            .IsNotNullOrWhiteSpace();
        await Assert.That(problem.RootElement.GetProperty("timestamp").GetDateTimeOffset())
            .IsNotEqualTo(default);
        string correlationId = problem.RootElement.GetProperty("correlationId").GetString()!;
        await Assert.That(response.Headers.GetValues(
                ControlPlaneApiPlatformExtensions.CorrelationHeader).Single())
            .IsEqualTo(correlationId);
    }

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

    private sealed record WorkloadFixture(
        WebApplication App,
        HttpClient Client,
        TaskCompletionSource TimedOut,
        TaskCompletionSource ClientAbortStarted,
        TaskCompletionSource ClientAborted,
        TaskCompletionSource StreamTimedOut,
        AuthenticationOrderProbe AuthenticationOrder) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.DisposeAsync();
        }
    }

    private sealed record ProviderFixture(
        WebApplication App,
        HttpClient Client,
        CancellableSvixPublisher Publisher) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.DisposeAsync();
        }
    }

    private sealed class PartnerActor(Guid partnerAccountId) : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.PartnerMachine;
        public string Subject => "provider-subject";
        public Guid? PartnerAccountId => partnerAccountId;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>();
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>();
        public Guid? SupportGrantId => null;
    }

    private sealed class PartnerRepository(PartnerAccount partner) : IPartnerAccountRepository
    {
        public Task AcquireCapacityLockAsync(Guid partnerAccountId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<PartnerAccount?>(id == partner.Id ? partner : null);
        }

        public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(PartnerAccount value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class PartnerWebhookApplicationRepository(PartnerWebhookApplication mapping)
        : IPartnerWebhookApplicationRepository
    {
        public Task<PartnerWebhookApplication?> GetByPartnerAccountIdAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<PartnerWebhookApplication?>(
                partnerAccountId == mapping.PartnerAccountId ? mapping : null);
        }

        public Task<PartnerWebhookApplication?> GetByProviderReferenceAsync(
            string providerApplicationReference,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(
            PartnerWebhookApplication application,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class CancellableSvixPublisher : ISvixMessagePublisher
    {
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelled { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<SvixPublishResult> PublishAsync(
            SvixPublishRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SvixReconciliationResult> ReconcileAsync(
            SvixReconcileRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SvixApplicationResult> EnsureApplicationAsync(
            SvixEnsureApplicationRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public async Task<SvixPortalAccessResult> CreatePortalAccessAsync(
            SvixPortalAccessRequest request,
            CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            finally
            {
                Cancelled.TrySetResult();
            }

            return new SvixPortalAccessResult(SvixPortalAccessOutcome.Unavailable, null, null);
        }
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);
    }

    private sealed class VersionSevenUuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private sealed class BlockingAuthorizationRequirement : IAuthorizationRequirement;

    private sealed class BlockingAuthorizationHandler(AuthenticationOrderProbe probe)
        : AuthorizationHandler<BlockingAuthorizationRequirement>
    {
        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            BlockingAuthorizationRequirement requirement)
        {
            if (context.Resource is not HttpContext httpContext)
            {
                return;
            }

            probe.AuthorizationStarted.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, httpContext.RequestAborted);
            }
            finally
            {
                probe.AuthorizationCancelled.TrySetResult();
            }
        }
    }
}

public class ProviderSenderProxy : DispatchProxy
{
    public CreateWebhookPortalAccessCommandHandler Handler { get; set; } = null!;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (args is [CreateWebhookPortalAccessCommand command, CancellationToken cancellationToken])
        {
            return Handler.Handle(command, cancellationToken);
        }

        throw new NotSupportedException(targetMethod?.Name);
    }
}

public sealed class WorkloadAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AuthenticationOrderProbe? authenticationOrder = null)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string authorization = Request.Headers.Authorization.ToString();
        if (authorization == "Bearer blocking")
        {
            return WaitForCancellationAsync();
        }

        const string prefix = "Bearer ";
        if (!authorization.StartsWith(prefix, StringComparison.Ordinal))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        string[] parts = authorization[prefix.Length..].Split(':', StringSplitOptions.None);
        CurrentActorKind actorKind;
        List<Claim> claims;
        if (Scheme.Name == ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme
            && parts is ["human", { Length: > 0 } subject])
        {
            actorKind = CurrentActorKind.HumanOperator;
            claims = [new Claim("sub", subject)];
        }
        else if (Scheme.Name == ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme
                 && parts is ["partner", { Length: > 0 } partnerId, { Length: > 0 } machineSubject]
                 && Guid.TryParse(partnerId, out Guid parsedPartnerId)
                 && parsedPartnerId.Version == 7)
        {
            actorKind = CurrentActorKind.PartnerMachine;
            claims =
            [
                new Claim("sub", machineSubject),
                new Claim("partner_account_id", parsedPartnerId.ToString())
            ];
        }
        else
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid test credential."));
        }

        Context.Items[RequestContextKeys.CurrentActorKind] = actorKind;
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(principal, Scheme.Name)));

        async Task<AuthenticateResult> WaitForCancellationAsync()
        {
            authenticationOrder?.AuthenticationStarted.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, Context.RequestAborted);
                return AuthenticateResult.NoResult();
            }
            finally
            {
                authenticationOrder?.AuthenticationCancelled.TrySetResult();
            }
        }
    }
}

public sealed class AuthenticationOrderProbe
{
    public TaskCompletionSource AuthenticationStarted { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource AuthenticationCancelled { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource AuthorizationStarted { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource AuthorizationCancelled { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> RateLimiterObservedAuthentication { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

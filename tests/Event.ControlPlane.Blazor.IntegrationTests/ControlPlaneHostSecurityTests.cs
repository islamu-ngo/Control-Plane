// ABOUTME: Exercises the private host's health, authentication, logout, proxy trust, and browser headers.
// ABOUTME: Proves every environment requires canonical confidential OIDC configuration before startup.

using System.Net;
using System.Security.Claims;
using System.Text;
using Event.ControlPlane.Blazor.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Blazor.IntegrationTests;

public sealed class ControlPlaneHostSecurityTests
{
    [Test]
    public async Task UnconfiguredDevelopmentHost_FailsBeforeServingRequests()
    {
        var configuration = new Dictionary<string, string?>
        {
            ["BlazorOidc:Authority"] = string.Empty,
            ["BlazorOidc:ClientId"] = string.Empty,
            ["BlazorOidc:ClientSecret"] = string.Empty
        };
        await using var factory = new ControlPlaneApplicationFactory(overrides: configuration);
        Exception? failure = null;

        try
        {
            _ = factory.Services;
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(failure!.ToString()).Contains("BlazorOidc:Authority");
        await Assert.That(failure.ToString()).DoesNotContain("test-only-client-secret");
    }

    [Test]
    public async Task Logout_IsPostOnlyAuthorizedAndAntiforgeryProtected()
    {
        await using var factory = new ControlPlaneApplicationFactory(authenticated: true);
        using var client = factory.CreateHttpsClient();
        var endpoint = factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(candidate => candidate.RoutePattern.RawText == "/auth/signout");
        var defaultScheme = await factory.Services
            .GetRequiredService<IAuthenticationSchemeProvider>()
            .GetDefaultAuthenticateSchemeAsync();

        using var get = await client.GetAsync("/auth/signout");
        using var post = await client.PostAsync("/auth/signout", content: null);
        var methods = endpoint.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods;

        await Assert.That(methods).IsEquivalentTo([HttpMethods.Post]);
        await Assert.That(endpoint.Metadata.GetMetadata<IAuthorizeData>()).IsNotNull();
        await Assert.That(endpoint.Metadata.GetRequiredMetadata<IAntiforgeryMetadata>().RequiresValidation).IsTrue();
        await Assert.That(defaultScheme?.Name).IsEqualTo("ControlPlaneIntegrationTest");
        await Assert.That(get.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed).IsTrue();
        await Assert.That(post.Headers.Location).IsNull();
        await Assert.That(post.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task ConfiguredAuthentication_UsesConfidentialCodeFlowAndInstanceAdminPolicy()
    {
        await using var factory = new ControlPlaneApplicationFactory(
            overrides: ControlPlaneApplicationFactory.ConfiguredOidc);
        var cookies = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme);
        var oidc = factory.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(OpenIdConnectDefaults.AuthenticationScheme);
        var policy = await factory.Services.GetRequiredService<IAuthorizationPolicyProvider>()
            .GetPolicyAsync(ControlPlaneAuthenticationDefaults.InstanceAdminPolicy);
        var claim = policy!.Requirements.OfType<ClaimsAuthorizationRequirement>().Single();

        await Assert.That(cookies.Cookie.HttpOnly).IsTrue();
        await Assert.That(cookies.Cookie.SameSite).IsEqualTo(SameSiteMode.Lax);
        await Assert.That(cookies.ExpireTimeSpan).IsEqualTo(TimeSpan.FromHours(8));
        await Assert.That(cookies.SlidingExpiration).IsFalse();
        await Assert.That(cookies.SessionStore).IsNotNull();
        await Assert.That(cookies.Events.OnSigningIn).IsNotNull();
        await Assert.That(cookies.Events.OnValidatePrincipal).IsNotNull();
        await Assert.That(AdminAuthorityTicketValidator.ValidationInterval)
            .IsEqualTo(TimeSpan.FromMinutes(5));
        await Assert.That(oidc.ResponseType).IsEqualTo("code");
        await Assert.That(oidc.UsePkce).IsTrue();
        await Assert.That(oidc.SaveTokens).IsTrue();
        await Assert.That(oidc.ClientSecret).IsEqualTo("test-only-client-secret");
        await Assert.That(policy.Requirements.OfType<DenyAnonymousAuthorizationRequirement>().Any()).IsTrue();
        await Assert.That(claim.ClaimType).IsEqualTo(ControlPlaneAuthenticationDefaults.InstanceAdminClaim);
        await Assert.That(claim.AllowedValues).IsEquivalentTo(["true"]);
    }

    [Test]
    public async Task CanonicalOverview_SeparatesRootNavigationFromProtectedAuthority()
    {
        await using var authorizedFactory = new ControlPlaneApplicationFactory(
            authenticated: true,
            instanceAdmin: true);
        using var authorized = authorizedFactory.CreateHttpsClient();
        using HttpResponseMessage root = await authorized.GetAsync("/");
        using HttpResponseMessage overview = await authorized.GetAsync("/admin/instance");

        await Assert.That(root.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        await Assert.That(root.Headers.Location?.AbsolutePath).IsEqualTo("/admin/instance");
        await Assert.That(overview.StatusCode).IsEqualTo(HttpStatusCode.OK);

        await using var deniedFactory = new ControlPlaneApplicationFactory(authenticated: true);
        using var denied = deniedFactory.CreateHttpsClient();
        using HttpResponseMessage forbidden = await denied.GetAsync("/admin/instance");

        await Assert.That(forbidden.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        await Assert.That(forbidden.Headers.Location?.AbsolutePath).IsEqualTo("/forbidden");
    }

    [Test]
    public async Task SessionStore_PersistsOnlyProtectedServerTicketAcrossHostRestart()
    {
        const string accessToken = "access-token-plaintext-canary";
        const string refreshToken = "refresh-token-plaintext-canary";
        string key;
        string sessionPath;

        await using (var firstFactory = new ControlPlaneApplicationFactory(
                         overrides: ControlPlaneApplicationFactory.ConfiguredOidc))
        {
            var cookies = firstFactory.Services
                .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get(CookieAuthenticationDefaults.AuthenticationScheme);
            var dataProtection = firstFactory.Services
                .GetRequiredService<IOptions<DataProtectionOptions>>()
                .Value;
            key = await cookies.SessionStore!.StoreAsync(
                TicketWithTokens(accessToken, refreshToken),
                CancellationToken.None);
            var id = Guid.ParseExact(key["session:".Length..], "N");
            sessionPath = Path.Combine(
                ControlPlaneApplicationFactory.BffSessionDirectory,
                $"session-{id:N}.ticket");
            var persisted = await File.ReadAllBytesAsync(sessionPath);

            await Assert.That(dataProtection.ApplicationDiscriminator)
                .IsEqualTo(ControlPlaneAuthenticationDefaults.DataProtectionApplicationName);
            await Assert.That(id.Version).IsEqualTo(7);
            await Assert.That(persisted.AsSpan().IndexOf(Encoding.UTF8.GetBytes(accessToken))).IsEqualTo(-1);
            await Assert.That(persisted.AsSpan().IndexOf(Encoding.UTF8.GetBytes(refreshToken))).IsEqualTo(-1);
            if (!OperatingSystem.IsWindows())
            {
                await Assert.That(File.GetUnixFileMode(sessionPath))
                    .IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }

        await using var secondFactory = new ControlPlaneApplicationFactory(
            overrides: ControlPlaneApplicationFactory.ConfiguredOidc);
        var restartedStore = secondFactory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme)
            .SessionStore!;
        var restored = await restartedStore.RetrieveAsync(key, CancellationToken.None);

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Properties.GetTokenValue("access_token")).IsEqualTo(accessToken);
        await Assert.That(restored.Properties.GetTokenValue("refresh_token")).IsEqualTo(refreshToken);

        restored.Properties.StoreTokens(
        [
            new AuthenticationToken { Name = "access_token", Value = "rotated-access-token" },
            new AuthenticationToken { Name = "refresh_token", Value = "rotated-refresh-token" }
        ]);
        await restartedStore.RenewAsync(key, restored, CancellationToken.None);
        var renewed = await restartedStore.RetrieveAsync(key, CancellationToken.None);
        await Assert.That(renewed!.Properties.GetTokenValue("access_token"))
            .IsEqualTo("rotated-access-token");

        await restartedStore.RemoveAsync(key, CancellationToken.None);
        await Assert.That(await restartedStore.RetrieveAsync(key, CancellationToken.None)).IsNull();
        await Assert.That(File.Exists(sessionPath)).IsFalse();

        var expiredKey = await restartedStore.StoreAsync(
            TicketWithTokens("expired-access-token", "expired-refresh-token", DateTimeOffset.UtcNow.AddMinutes(-1)),
            CancellationToken.None);
        await Assert.That(await restartedStore.RetrieveAsync(expiredKey, CancellationToken.None)).IsNull();
    }

    [Arguments("BlazorOidc:Authority")]
    [Arguments("BlazorOidc:ClientId")]
    [Arguments("BlazorOidc:ClientSecret")]
    [Test]
    public async Task ProductionHost_MissingRequiredOidcValueFailsStartup(string missingKey)
    {
        var configuration = new Dictionary<string, string?>(ControlPlaneApplicationFactory.ConfiguredOidc)
        {
            [missingKey] = string.Empty
        };
        await using var factory = new ControlPlaneApplicationFactory("Production", configuration);
        Exception? failure = null;

        try
        {
            _ = factory.Services;
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(failure!.ToString()).Contains(missingKey);
        await Assert.That(failure.ToString()).DoesNotContain("test-only-client-secret");
    }

    [Test]
    public async Task DevelopmentHost_MismatchedClientIdFailsBeforeDiscovery()
    {
        var configuration = new Dictionary<string, string?>(ControlPlaneApplicationFactory.ConfiguredOidc)
        {
            ["BlazorOidc:ClientId"] = "event-control-plane-partner-automation"
        };
        await using var factory = new ControlPlaneApplicationFactory(overrides: configuration);
        Exception? failure = null;

        try
        {
            _ = factory.Services;
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(failure!.ToString()).Contains("BlazorOidc:ClientId");
    }

    [Test]
    public async Task ProductionAuthentication_UsesSecureHostCookieAndHttpsMetadata()
    {
        await using var factory = new ControlPlaneApplicationFactory(
            "Production",
            ControlPlaneApplicationFactory.ConfiguredOidc);
        var cookies = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme);
        var oidc = factory.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(OpenIdConnectDefaults.AuthenticationScheme);

        await Assert.That(cookies.Cookie.Name).StartsWith("__Host-");
        await Assert.That(cookies.Cookie.SecurePolicy).IsEqualTo(CookieSecurePolicy.Always);
        await Assert.That(cookies.Cookie.Path).IsEqualTo("/");
        await Assert.That(cookies.Cookie.Domain).IsNull();
        await Assert.That(oidc.RequireHttpsMetadata).IsTrue();
        var handler = oidc.BackchannelHttpHandler as SocketsHttpHandler;
        await Assert.That(handler).IsNotNull();
        await Assert.That(handler!.UseCookies).IsFalse();
        await Assert.That(handler.AllowAutoRedirect).IsFalse();
        await Assert.That(handler.AutomaticDecompression).IsEqualTo(DecompressionMethods.None);
        await Assert.That(handler.MaxResponseHeadersLength).IsEqualTo(16);
        await Assert.That(handler.ConnectTimeout).IsLessThanOrEqualTo(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task ProductionOidcTransports_DoNotFollowRedirectsOrLogCanaries()
    {
        const string headerCanary = "oidc-authorization-canary-must-not-forward-or-log";
        const string bodyCanary = "oidc-token-body-canary-must-not-forward-or-log";
        var targetHits = 0;
        WebApplicationBuilder targetBuilder = WebApplication.CreateBuilder();
        targetBuilder.Logging.ClearProviders();
        targetBuilder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using WebApplication target = targetBuilder.Build();
        target.MapMethods("/target", [HttpMethods.Get, HttpMethods.Post], () =>
        {
            Interlocked.Increment(ref targetHits);
            return Results.NoContent();
        });
        await target.StartAsync();
        string targetAddress = GetServerAddress(target);

        WebApplicationBuilder redirectBuilder = WebApplication.CreateBuilder();
        redirectBuilder.Logging.ClearProviders();
        redirectBuilder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using WebApplication redirect = redirectBuilder.Build();
        redirect.MapGet("/redirect302", () => Results.Redirect($"{targetAddress}/target"));
        redirect.MapPost("/redirect307", (HttpContext context) =>
        {
            context.Response.StatusCode = StatusCodes.Status307TemporaryRedirect;
            context.Response.Headers.Location = $"{targetAddress}/target";
            return Task.CompletedTask;
        });
        await redirect.StartAsync();
        string redirectAddress = GetServerAddress(redirect);

        var logs = new CollectingLoggerProvider();
        await using var factory = new ControlPlaneApplicationFactory(
            "Production",
            ControlPlaneApplicationFactory.ConfiguredOidc,
            configureServices: services => services.AddSingleton<ILoggerProvider>(logs));
        OpenIdConnectOptions oidc = factory.Services
            .GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(OpenIdConnectDefaults.AuthenticationScheme);
        using HttpClient discovery = factory.Services.GetRequiredService<IHttpClientFactory>()
            .CreateClient("ControlPlaneOidcDiscovery");
        using HttpClient token = factory.Services.GetRequiredService<IHttpClientFactory>()
            .CreateClient("ControlPlaneOidcTokenBackchannel");

        using var middlewareRequest = new HttpRequestMessage(HttpMethod.Get, $"{redirectAddress}/redirect302");
        middlewareRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            headerCanary);
        using HttpResponseMessage middlewareResponse = await oidc.Backchannel.SendAsync(middlewareRequest);
        using var discoveryRequest = new HttpRequestMessage(HttpMethod.Get, $"{redirectAddress}/redirect302");
        discoveryRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            headerCanary);
        using HttpResponseMessage discoveryResponse = await discovery.SendAsync(discoveryRequest);
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, $"{redirectAddress}/redirect307")
        {
            Content = new StringContent($"token={bodyCanary}", Encoding.UTF8, "application/x-www-form-urlencoded")
        };
        tokenRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            headerCanary);
        using HttpResponseMessage tokenResponse = await token.SendAsync(tokenRequest);

        await Assert.That(middlewareResponse.StatusCode).IsEqualTo(HttpStatusCode.Found);
        await Assert.That(discoveryResponse.StatusCode).IsEqualTo(HttpStatusCode.Found);
        await Assert.That(tokenResponse.StatusCode).IsEqualTo(HttpStatusCode.TemporaryRedirect);
        await Assert.That(Volatile.Read(ref targetHits)).IsEqualTo(0);
        await Assert.That(logs.Messages.Any(message => message.Contains(
            headerCanary,
            StringComparison.Ordinal))).IsFalse();
        await Assert.That(logs.Messages.Any(message => message.Contains(
            bodyCanary,
            StringComparison.Ordinal))).IsFalse();

        await redirect.StopAsync();
        await target.StopAsync();
    }

    private static AuthenticationTicket TicketWithTokens(
        string accessToken,
        string refreshToken,
        DateTimeOffset? expiresAt = null)
    {
        var properties = new AuthenticationProperties
        {
            IssuedUtc = DateTimeOffset.UtcNow,
            ExpiresUtc = expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(10)
        };
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = "access_token", Value = accessToken },
            new AuthenticationToken { Name = "refresh_token", Value = refreshToken }
        ]);
        return new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "operator")], "oidc")),
            properties,
            CookieAuthenticationDefaults.AuthenticationScheme);
    }

    private static string GetServerAddress(WebApplication app) => app.Services
        .GetRequiredService<IServer>()
        .Features
        .Get<IServerAddressesFeature>()!
        .Addresses
        .Single();

    private sealed class CollectingLoggerProvider : ILoggerProvider
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _messages = new();

        internal IReadOnlyCollection<string> Messages => _messages.ToArray();

        public ILogger CreateLogger(string categoryName) => new CollectingLogger(_messages);
        public void Dispose()
        {
        }

        private sealed class CollectingLogger(
            System.Collections.Concurrent.ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) => messages.Enqueue(formatter(state, exception));
        }
    }

    [Test]
    public async Task Host_UsesBoundedForwardingTrustAndBlazorCompatibleSecurityHeaders()
    {
        await using var factory = new ControlPlaneApplicationFactory(
            overrides: ControlPlaneApplicationFactory.ConfiguredOidc);
        using var client = factory.CreateHttpsClient();
        using var response = await client.GetAsync("/alive");
        var forwarded = factory.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
        var discoveryClient = factory.Services.GetRequiredService<IHttpClientFactory>()
            .CreateClient("ControlPlaneOidcDiscovery");

        await Assert.That(forwarded.ForwardLimit).IsEqualTo(1);
        await Assert.That(forwarded.KnownProxies.Count + forwarded.KnownIPNetworks.Count).IsGreaterThan(0);
        await Assert.That(discoveryClient.Timeout).IsEqualTo(TimeSpan.FromSeconds(5));
        await Assert.That(response.Headers.GetValues("Content-Security-Policy").Single())
            .Contains("script-src 'self' 'wasm-unsafe-eval'");
        await Assert.That(response.Headers.GetValues("X-Frame-Options").Single()).IsEqualTo("DENY");
        await Assert.That(response.Headers.GetValues("X-Content-Type-Options").Single()).IsEqualTo("nosniff");
    }
}

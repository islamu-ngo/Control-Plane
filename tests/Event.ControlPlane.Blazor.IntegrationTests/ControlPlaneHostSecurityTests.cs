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
using Microsoft.Extensions.DependencyInjection;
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
        await Assert.That(oidc.ResponseType).IsEqualTo("code");
        await Assert.That(oidc.UsePkce).IsTrue();
        await Assert.That(oidc.SaveTokens).IsTrue();
        await Assert.That(oidc.ClientSecret).IsEqualTo("test-only-client-secret");
        await Assert.That(policy.Requirements.OfType<DenyAnonymousAuthorizationRequirement>().Any()).IsTrue();
        await Assert.That(claim.ClaimType).IsEqualTo(ControlPlaneAuthenticationDefaults.InstanceAdminClaim);
        await Assert.That(claim.AllowedValues).IsEquivalentTo(["true"]);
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

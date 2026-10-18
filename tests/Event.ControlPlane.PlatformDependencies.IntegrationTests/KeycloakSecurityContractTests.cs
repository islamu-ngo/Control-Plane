extern alias BlazorHost;

// ABOUTME: Verifies real Keycloak login, token denial, operator lifecycle, outage, and opaque BFF storage.
// ABOUTME: Exercises production OIDC, JWT, Application, and EF behavior without an authentication bypass.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Initialization;
using Event.ControlPlane.API.Operators;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Blazor.Authentication;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Persistence;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using TUnit.Core;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

public sealed class KeycloakSecurityContractTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 14, 23, 30, 0, TimeSpan.Zero);
    private static readonly IReadOnlySet<string> FullAuthorityFailureStages = new HashSet<string>(
        [
            "graph-start",
            "owner-bootstrap",
            "first-bff-login",
            "cerbos-svix-outages",
            "provider-recovery-login",
            "human-policy",
            "second-owner",
            "bounded-revoke",
            "last-owner-conflict",
            "grant-owner-role",
            "api-relay-outage",
            "keycloak-network-pre-health-200",
            "keycloak-network-blocked-health-503",
            "keycloak-network-authority-denied",
            "keycloak-network-recovered-health-200",
            "keycloak-network-authority-restored",
            "keycloak-provider-down-direct",
            "keycloak-pre-health-200",
            "keycloak-down-health-503",
            "keycloak-authority-denied",
            "keycloak-provider-up-direct",
            "keycloak-recovered-health-200",
            "keycloak-authority-restored",
            "refresh-revocation",
            "cleanup-endpoint-closed"
        ],
        StringComparer.Ordinal);

    [Test]
    public async Task RealBlazorFactory_ConfinesManualClockToAuthorityValidation()
    {
        string stateRoot = Path.Combine(Path.GetTempPath(), $"cp-bff-clock-{Guid.CreateVersion7():N}");
        var manualClock = new ManualTimeProvider(Now);
        try
        {
            await using var factory = new RealBlazorFactory(
                "http://127.0.0.1:1/realms/ISLAMU-Control-Plane-Admin",
                new Uri("http://127.0.0.1:1"),
                stateRoot,
                manualClock);
            var oidc = factory.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
                .Get(OpenIdConnectDefaults.AuthenticationScheme);
            var cookie = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get(CookieAuthenticationDefaults.AuthenticationScheme);

            await Assert.That(ReferenceEquals(oidc.TimeProvider, manualClock)).IsFalse();
            await Assert.That(ReferenceEquals(cookie.TimeProvider, manualClock)).IsFalse();
            await Assert.That(ReferenceEquals(oidc.TimeProvider, TimeProvider.System)).IsTrue();
            await Assert.That(ReferenceEquals(cookie.TimeProvider, TimeProvider.System)).IsTrue();

            var configuration = new OpenIdConnectConfiguration
            {
                AuthorizationEndpoint =
                    "https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/auth"
            };
            oidc.Configuration = null;
            oidc.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                configuration);
            using var browser = factory.CreateHttpsClient();
            using HttpResponseMessage challenge = await browser.GetAsync("/auth/login");
            await Assert.That(challenge.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
            await Assert.That(challenge.Headers.Location?.Scheme).IsEqualTo(Uri.UriSchemeHttps);
            await Assert.That(challenge.Headers.Location?.IdnHost).IsEqualTo("identity.test");
            await Assert.That(challenge.Headers.Location?.AbsolutePath)
                .IsEqualTo("/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/auth");
            await AssertChallengeCookiesAsync(challenge);
        }
        finally
        {
            await DeleteStateRootAsync(stateRoot);
        }
    }

    [Test]
    public async Task RealBlazorFactory_HealthClientOutlivesTheServerDiscoveryBoundary()
    {
        string stateRoot = Path.Combine(Path.GetTempPath(), $"cp-bff-health-{Guid.CreateVersion7():N}");
        try
        {
            await using var factory = new RealBlazorFactory(
                "http://127.0.0.1:1/realms/ISLAMU-Control-Plane-Admin",
                new Uri("http://127.0.0.1:1"),
                stateRoot,
                new ManualTimeProvider(Now));
            using HttpClient healthClient = factory.CreateHealthClient();

            await Assert.That(healthClient.Timeout).IsEqualTo(TimeSpan.FromSeconds(10));
            using var delayedClient = new HttpClient(new DelayedUnavailableHandler())
            {
                Timeout = healthClient.Timeout
            };
            using HttpResponseMessage response = await delayedClient.GetAsync("http://localhost/health");

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            await DeleteStateRootAsync(stateRoot);
        }
    }

    [Test]
    public async Task RealBlazorFactory_OidcTransportsShareFailClosedAvailability()
    {
        string stateRoot = Path.Combine(Path.GetTempPath(), $"cp-bff-oidc-switch-{Guid.CreateVersion7():N}");
        try
        {
            await using var factory = new RealBlazorFactory(
                "http://127.0.0.1:1/realms/ISLAMU-Control-Plane-Admin",
                new Uri("http://127.0.0.1:1"),
                stateRoot,
                new ManualTimeProvider(Now));
            using HttpClient host = factory.CreateHealthClient();
            var oidc = factory.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
                .Get(OpenIdConnectDefaults.AuthenticationScheme);
            var httpClientFactory = factory.Services.GetRequiredService<IHttpClientFactory>();
            using HttpClient discovery = httpClientFactory.CreateClient("ControlPlaneOidcDiscovery");
            using HttpClient token = httpClientFactory.CreateClient(
                OidcSessionTokenService.HttpClientName);
            HttpClient[] transports = [oidc.Backchannel, discovery, token];
            var blockedTarget = new Uri("http://127.0.0.1:1/blocked");
            long forwardedBefore = factory.OidcBackchannel.ForwardedRequestCount;

            factory.OidcBackchannel.Block();
            try
            {
                foreach (HttpClient transport in transports)
                {
                    string failure = await CaptureBlockedOidcFailureAsync(
                        transport,
                        blockedTarget,
                        "plaintext-token-canary");
                    await Assert.That(failure).Contains(nameof(HttpRequestException));
                    await Assert.That(failure).DoesNotContain("plaintext-token-canary");
                    await Assert.That(failure).DoesNotContain(blockedTarget.AbsoluteUri);
                }

                await Assert.That(factory.OidcBackchannel.ForwardedRequestCount)
                    .IsEqualTo(forwardedBefore);
            }
            finally
            {
                factory.OidcBackchannel.Resume();
            }

            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            for (var index = 0; index < transports.Length; index++)
            {
                Task<string> captured = SecurityContractGraphSelectionTests.RespondOnceAsync(
                    listener,
                    "200 OK",
                    deadline.Token);
                var target = new Uri($"http://127.0.0.1:{port}/oidc-path-{index}");
                using HttpResponseMessage response = await transports[index].GetAsync(
                    target,
                    deadline.Token);
                string headers = await captured;

                await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
                await Assert.That(headers).StartsWith($"GET /oidc-path-{index} HTTP/1.1");
            }

            await Assert.That(factory.OidcBackchannel.ForwardedRequestCount)
                .IsEqualTo(forwardedBefore + transports.Length);
        }
        finally
        {
            await DeleteStateRootAsync(stateRoot);
        }
    }

    [Test]
    public async Task OidcFailureDiagnostics_ExposeOnlyStageTypesAndAllowlistedProtocolCodes()
    {
        var snapshot = OidcFailureSnapshot.Create(
            OidcStage.TokenResponseReceived,
            new InvalidOperationException(
                "not retained",
                new SecurityTokenSignatureKeyNotFoundException("not retained")),
            RealBlazorFactory.NormalizeProtocolError("temporarily_unavailable"));

        await Assert.That(snapshot.Stage).IsEqualTo(OidcStage.TokenResponseReceived);
        await Assert.That(snapshot.TypeNames)
            .IsEquivalentTo(["InvalidOperationException", "SecurityTokenSignatureKeyNotFoundException"]);
        await Assert.That(snapshot.ProtocolError).IsEqualTo("temporarily_unavailable");
        await Assert.That(RealBlazorFactory.NormalizeProtocolError("provider-specific-value"))
            .IsEqualTo("unclassified");
    }

    [Test]
    public async Task RealApiRelayBlock_TransitionsBffReadinessAndPreservesLiveness()
    {
        await using var testLock = await PlatformTestLock.AcquireAsync();
        var stateRoot = Path.Combine(Path.GetTempPath(), $"cp-api-suspend-{Guid.CreateVersion7():N}");
        string failureStage = "GraphStartup";
        HttpStatusCode? lastHealthStatus = null;
        try
        {
            await using var platform = await RealKeycloakFixture
                .StartSecurityContractAsync(stateRoot)
                .WaitAsync(TimeSpan.FromMinutes(6));
            failureStage = "GraphReady";
            Console.WriteLine("SAFE_TASK11 Stage=GraphReady");
            Uri blazorBaseUri = platform.BlazorBaseUri
                ?? throw new InvalidOperationException("The full graph exposed no Blazor endpoint.");
            using var healthClient = CreateCookieLessClient(blazorBaseUri);

            failureStage = "RelayForwarding";
            using var directApiClient = CreateCookieLessClient(
                platform.ApiBaseUri
                ?? throw new InvalidOperationException("The full graph exposed no API endpoint."));
            using var relayApiClient = CreateCookieLessClient(platform.BffApiBaseUri);
            using HttpResponseMessage directApi = await directApiClient.GetAsync("/");
            using HttpResponseMessage relayedApi = await relayApiClient.GetAsync("/");
            await Assert.That(relayedApi.StatusCode).IsEqualTo(directApi.StatusCode);
            Console.WriteLine(
                $"SAFE_TASK11 Stage=RelayForwarded; Status={(int)relayedApi.StatusCode}");
            failureStage = "AwaitInitialReadiness";
            lastHealthStatus = await WaitForBffHealthAsync(healthClient, HttpStatusCode.OK);
            failureStage = "BlockApi";
            platform.BlockApi();
            try
            {
                failureStage = "AwaitReadiness503";
                lastHealthStatus = await WaitForBffHealthAsync(
                    healthClient,
                    HttpStatusCode.ServiceUnavailable);
                failureStage = "Readiness503";
                Console.WriteLine("SAFE_TASK11 Stage=Readiness503; LastHealthStatus=503");
                failureStage = "AwaitLiveness200";
                using HttpResponseMessage alive = await healthClient.GetAsync("/alive");
                await Assert.That(alive.StatusCode).IsEqualTo(HttpStatusCode.OK);
                failureStage = "Liveness200";
                Console.WriteLine("SAFE_TASK11 Stage=Liveness200; LivenessStatus=200");
            }
            finally
            {
                failureStage = "Resume";
                platform.ResumeApi();
            }

            failureStage = "AwaitReadinessRecovered";
            lastHealthStatus = await WaitForBffHealthAsync(healthClient, HttpStatusCode.OK);
            failureStage = "ReadinessRecovered";
            Console.WriteLine(
                "SAFE_TASK11 Stage=ReadinessRecovered; LastHealthStatus=200; SameProcess=true");
        }
        catch (Exception exception)
        {
            HttpStatusCode? safeLastStatus = exception is BffHealthBoundaryException healthFailure
                ? healthFailure.LastStatus
                : lastHealthStatus;
            Console.WriteLine(
                $"SAFE_TASK11 FailureStage={failureStage}; FailureType={exception.GetType().Name}; "
                + $"LastHealthStatus={(safeLastStatus is null ? "none" : ((int)safeLastStatus).ToString())}");
            throw;
        }
        finally
        {
            await DeleteStateRootAsync(stateRoot);
        }

        await Assert.That(Directory.Exists(stateRoot)).IsFalse();
    }

    [Test]
    public async Task RealApiProcessStopStart_TransitionsBffReadinessAndPreservesLiveness()
    {
        await using var testLock = await PlatformTestLock.AcquireAsync();
        var stateRoot = Path.Combine(Path.GetTempPath(), $"cp-api-process-{Guid.CreateVersion7():N}");
        try
        {
            await using var platform = await RealKeycloakFixture
                .StartSecurityContractAsync(stateRoot)
                .WaitAsync(TimeSpan.FromMinutes(6));
            var settings = RealApiProcessSettings.FromFixture(
                platform,
                Path.Combine(stateRoot, "direct-api-runtime"));
            await using var initialApi = await RealApiProcessHost.StartAsync(settings);
            await using var blazor = new RealBlazorFactory(
                platform.Authority,
                initialApi.BaseUri,
                Path.Combine(stateRoot, "direct-api-bff"),
                TimeProvider.System);
            using var healthClient = blazor.CreateHealthClient();

            await WaitForBffHealthAsync(healthClient, HttpStatusCode.OK);
            int initialProcessId = initialApi.ProcessId;
            DateTime initialStartTime = initialApi.ProcessStartTimeUtc;
            await initialApi.StopAsync();
            await Assert.That(initialApi.HasExited).IsTrue();
            await AssertEndpointClosedAsync(initialApi.BaseUri);
            Console.WriteLine(
                $"SAFE_TASK11 DirectApiProcess=initial; ProcessId={initialProcessId}; "
                + "Exited=true; EndpointClosed=true");
            await WaitForBffHealthAsync(healthClient, HttpStatusCode.ServiceUnavailable);
            using (HttpResponseMessage alive = await healthClient.GetAsync("/alive"))
            {
                await Assert.That(alive.StatusCode).IsEqualTo(HttpStatusCode.OK);
            }

            await using var restartedApi = await RealApiProcessHost.StartAsync(
                settings,
                initialApi.BaseUri);
            await Assert.That(
                restartedApi.ProcessId != initialProcessId
                || restartedApi.ProcessStartTimeUtc != initialStartTime).IsTrue();
            await restartedApi.WaitForHealthAsync(HttpStatusCode.OK, TimeSpan.FromSeconds(30));
            await WaitForBffHealthAsync(healthClient, HttpStatusCode.OK);

            await restartedApi.StopAsync();
            await Assert.That(restartedApi.HasExited).IsTrue();
            await AssertEndpointClosedAsync(restartedApi.BaseUri);
            Console.WriteLine(
                $"SAFE_TASK11 DirectApiProcess=restarted; ProcessId={restartedApi.ProcessId}; "
                + "Exited=true; EndpointClosed=true");
        }
        finally
        {
            await DeleteStateRootAsync(stateRoot);
        }

        await Assert.That(Directory.Exists(stateRoot)).IsFalse();
        Console.WriteLine("SAFE_TASK11 DirectApiProcessTempRootAbsent=true");
    }

    [Test]
    public async Task RealKeycloakOutage_TransitionsDirectDiscoveryAndBffReadiness()
    {
        await using var testLock = await PlatformTestLock.AcquireAsync();
        var stateRoot = Path.Combine(Path.GetTempPath(), $"cp-keycloak-boundary-{Guid.CreateVersion7():N}");
        string currentStage = "graph-start";
        try
        {
            await using var platform = await RealKeycloakFixture
                .StartSecurityContractAsync(stateRoot)
                .WaitAsync(TimeSpan.FromMinutes(6));
            await using var blazor = new RealBlazorFactory(
                platform.Authority,
                platform.BffApiBaseUri,
                Path.Combine(stateRoot, "bff"),
                new ManualTimeProvider(TimeProvider.System.GetUtcNow()));
            using var healthClient = blazor.CreateHealthClient();

            currentStage = "keycloak-pre-health-200";
            await WaitForBffHealthAsync(healthClient, HttpStatusCode.OK);
            await platform.StopKeycloakAsync();
            currentStage = "keycloak-provider-down-direct";
            await AssertOidcDiscoveryAvailabilityAsync(platform.Authority, expectedAvailable: false);
            currentStage = "keycloak-down-health-503";
            await WaitForBffHealthAsync(healthClient, HttpStatusCode.ServiceUnavailable);
            using (HttpResponseMessage alive = await healthClient.GetAsync("/alive"))
            {
                await Assert.That(alive.StatusCode).IsEqualTo(HttpStatusCode.OK);
            }

            await platform.StartKeycloakAsync();
            currentStage = "keycloak-provider-up-direct";
            await AssertOidcDiscoveryAvailabilityAsync(platform.Authority, expectedAvailable: true);
            currentStage = "keycloak-recovered-health-200";
            await WaitForBffHealthAsync(healthClient, HttpStatusCode.OK);
        }
        catch (Exception exception)
        {
            Console.WriteLine(FormatFullAuthorityFailure(currentStage, exception));
            throw;
        }
        finally
        {
            await DeleteStateRootAsync(stateRoot);
        }

        await Assert.That(Directory.Exists(stateRoot)).IsFalse();
    }

    [Test]
    public async Task RealOidcNetworkBlock_PreservesOriginalTicketAndRestoresAuthority()
    {
        await using var testLock = await PlatformTestLock.AcquireAsync();
        var stateRoot = Path.Combine(Path.GetTempPath(), $"cp-oidc-network-{Guid.CreateVersion7():N}");
        string currentStage = "graph-start";
        try
        {
            await using var platform = await RealKeycloakFixture
                .StartSecurityContractAsync(stateRoot)
                .WaitAsync(TimeSpan.FromMinutes(6));
            Uri apiEndpoint = platform.ApiBaseUri
                ?? throw new InvalidOperationException("The full graph exposed no API endpoint.");
            RealKeycloakFixture.TokenSet ownerTokens = await platform.AuthorizeCodeAsync(
                "ISLAMU-Control-Plane-Admin",
                "local-development-only");
            await AssertBootstrapOwnerAsync(apiEndpoint, ownerTokens.AccessToken);
            await AssertOwnerAuthorityAsync(apiEndpoint, ownerTokens.AccessToken);
            var now = new ManualTimeProvider(TimeProvider.System.GetUtcNow());
            await using var blazor = new RealBlazorFactory(
                platform.Authority,
                platform.BffApiBaseUri,
                Path.Combine(stateRoot, "bff"),
                now);
            using var browser = blazor.CreateHttpsClient();
            BlazorLogin login = await LoginBlazorAsync(platform, blazor, browser);
            await AssertOidcNetworkOutageAndRecoveryAsync(
                platform,
                blazor,
                browser,
                login,
                now,
                stage => currentStage = stage);
        }
        catch (Exception exception)
        {
            Console.WriteLine(FormatFullAuthorityFailure(currentStage, exception));
            throw;
        }
        finally
        {
            await DeleteStateRootAsync(stateRoot);
        }

        await Assert.That(Directory.Exists(stateRoot)).IsFalse();
    }

    [Test]
    public async Task RealKeycloak_EnforcesPrivateHumanAuthorityAndFailClosedSessions()
    {
        await using var testLock = await PlatformTestLock.AcquireAsync();
        var stateRoot = Path.Combine(Path.GetTempPath(), $"cp-keycloak-{Guid.CreateVersion7():N}");
        Uri? providerEndpoint = null;
        Uri? apiEndpoint = null;
        Uri? hostedBlazorEndpoint = null;
        string currentStage = "graph-start";
        try
        {
            await using (var platform = await RealKeycloakFixture
                             .StartSecurityContractAsync(stateRoot)
                             .WaitAsync(TimeSpan.FromMinutes(6)))
            {
                providerEndpoint = platform.ProviderBaseUri;
                apiEndpoint = platform.ApiBaseUri
                    ?? throw new InvalidOperationException("The full graph exposed no API endpoint.");
                hostedBlazorEndpoint = platform.BlazorBaseUri
                    ?? throw new InvalidOperationException("The full graph exposed no Blazor endpoint.");
                currentStage = "owner-bootstrap";
                RealKeycloakFixture.TokenSet ownerTokens = await platform.AuthorizeCodeAsync(
                    "ISLAMU-Control-Plane-Admin",
                    "local-development-only");
                OperatorState owner = await AssertBootstrapOwnerAsync(
                    apiEndpoint,
                    ownerTokens.AccessToken);
                await AssertOwnerAuthorityAsync(apiEndpoint, ownerTokens.AccessToken);
                currentStage = "first-bff-login";
                var now = new ManualTimeProvider(TimeProvider.System.GetUtcNow());
                string bffRoot = Path.Combine(stateRoot, "bff");
                await using var blazor = new RealBlazorFactory(
                    platform.Authority,
                    platform.BffApiBaseUri,
                    bffRoot,
                    now);
                using var browser = blazor.CreateHttpsClient();
                BlazorLogin login = await LoginBlazorAsync(platform, blazor, browser);
                ProtectedTicketStore store = blazor.Services.GetRequiredService<ProtectedTicketStore>();

                await Assert.That(login.AuthorizationUri.Query).Contains("code_challenge_method=S256");
                await Assert.That(login.AuthorizationUri.Query).Contains("response_type=code");
                await Assert.That(login.AccessToken).IsNotNullOrWhiteSpace();
                await Assert.That(Subject(login.AccessToken)).IsEqualTo(login.Subject);
                await AssertOpaqueSessionAsync(blazor.SessionDirectory, login);
                await AssertBffAuthorityAsync(browser, store, login.SessionKey, expected: true);

                currentStage = "cerbos-svix-outages";
                await RealCerbosAuthorizationAssertions.AssertAsync(platform);
                await RealSvixAssertions.AssertAsync(platform);
                currentStage = "provider-recovery-login";
                using (var recoveredProviderBrowser = blazor.CreateHttpsClient())
                {
                    BlazorLogin recoveredProviderLogin = await LoginBlazorAsync(
                        platform,
                        blazor,
                        recoveredProviderBrowser);
                    await AssertBffAuthorityAsync(
                        recoveredProviderBrowser,
                        store,
                        recoveredProviderLogin.SessionKey,
                        expected: true);
                    await AssertOpaqueSessionAsync(
                        blazor.SessionDirectory,
                        recoveredProviderLogin);
                }

                var operatorScenario = new OperatorScenario(
                    platform.DatabaseConnectionString);
                currentStage = "human-policy";
                await AssertHumanPoliciesAsync(
                    platform.Authority,
                    login.AccessToken,
                    operatorScenario,
                    enrollmentExpected: true,
                    operatorExpected: true);
                currentStage = "second-owner";
                using (await platform.CreateOperatorUserAsync(
                           "operator-two",
                           "second-local-development-only"))
                {
                    RealKeycloakFixture.TokenSet secondTokens = await platform.AuthorizeCodeAsync(
                        "ISLAMU-Control-Plane-Admin",
                        "local-development-only",
                        "operator-two",
                        "second-local-development-only");
                    OperatorState second = await EnrollCurrentOperatorAsync(
                        apiEndpoint,
                        secondTokens.AccessToken);
                    owner = await GrantOperatorRoleAsync(
                        apiEndpoint,
                        ownerTokens.AccessToken,
                        owner,
                        OperatorRole.SupportEngineer);
                    second = await ActivateOperatorAsync(
                        apiEndpoint,
                        ownerTokens.AccessToken,
                        second,
                        [OperatorRole.Owner]);
                    owner = await RevokeOperatorRoleAsync(
                        apiEndpoint,
                        secondTokens.AccessToken,
                        owner,
                        OperatorRole.Owner);

                    currentStage = "bounded-revoke";
                    now.Advance(AdminAuthorityTicketValidator.ValidationInterval - TimeSpan.FromTicks(1));
                    await AssertBffAuthorityAsync(browser, store, login.SessionKey, expected: true);
                    now.Advance(TimeSpan.FromTicks(1));
                    await AssertBffAuthorityAsync(browser, store, login.SessionKey, expected: false);
                    currentStage = "last-owner-conflict";
                    await AssertLastOwnerCannotLoseOwnerRoleAsync(
                        apiEndpoint,
                        secondTokens.AccessToken,
                        second);
                    currentStage = "grant-owner-role";
                    owner = await GrantOperatorRoleAsync(
                        apiEndpoint,
                        secondTokens.AccessToken,
                        owner,
                        OperatorRole.Owner);
                    await AssertBffAuthorityAsync(browser, store, login.SessionKey, expected: false);
                    now.Advance(AdminAuthorityTicketValidator.ValidationInterval);
                    await AssertBffAuthorityAsync(browser, store, login.SessionKey, expected: true);
                }

                currentStage = "refresh-revocation";
                await AssertTokenDenialsAsync(platform, operatorScenario, login);
                await AssertRefreshRevocationAsync(platform, blazor);
                currentStage = "api-relay-outage";
                await AssertApiOutageAsync(
                    platform,
                    blazor,
                    browser,
                    login,
                    now);
                await AssertOidcNetworkOutageAndRecoveryAsync(
                    platform,
                    blazor,
                    browser,
                    login,
                    now,
                    stage => currentStage = stage);
            }

            currentStage = "cleanup-endpoint-closed";
            await AssertEndpointClosedAsync(providerEndpoint);
            await AssertEndpointClosedAsync(apiEndpoint);
            await AssertEndpointClosedAsync(hostedBlazorEndpoint);
        }
        catch (Exception exception)
        {
            Console.WriteLine(FormatFullAuthorityFailure(currentStage, exception));
            throw;
        }
        finally
        {
            await DeleteStateRootAsync(stateRoot);
        }

        await Assert.That(Directory.Exists(stateRoot)).IsFalse();
    }

    internal static string FormatFullAuthorityFailure(string stage, Exception exception)
    {
        string safeStage = FullAuthorityFailureStages.Contains(stage)
            ? stage
            : "unclassified";
        string safeStatus = exception is BffHealthBoundaryException { LastStatus: { } lastStatus }
            ? ((int)lastStatus).ToString(CultureInfo.InvariantCulture)
            : "none";
        return $"SAFE_TASK11 FailureStage={safeStage}; FailureType={exception.GetType().Name}; "
            + $"FailureStatus={safeStatus}";
    }

    private static async Task<BlazorLogin> LoginBlazorAsync(
        RealKeycloakFixture platform,
        RealBlazorFactory factory,
        HttpClient browser)
    {
        var existingTickets = Directory.Exists(factory.SessionDirectory)
            ? new DirectoryInfo(factory.SessionDirectory)
                .GetFiles("session-*.ticket")
                .Select(file => file.Name)
                .ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        factory.MarkOidcStage(OidcStage.ChallengeRequested);
        using var challenge = await browser.GetAsync("/auth/login");
        await Assert.That(challenge.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        factory.MarkOidcStage(OidcStage.ChallengeIssued);
        await AssertChallengeCookiesAsync(challenge);
        var authorizationUri = challenge.Headers.Location
            ?? throw new InvalidOperationException("The BFF did not start OIDC authorization.");
        var callback = await platform.SubmitLoginAsync(
            authorizationUri,
            "operator",
            "local-development-only");
        await Assert.That(callback.Scheme).IsEqualTo(Uri.UriSchemeHttps);
        await Assert.That(callback.IdnHost).IsEqualTo("localhost");
        await Assert.That(callback.IsDefaultPort).IsTrue();
        await Assert.That(callback.AbsolutePath).IsEqualTo("/signin-oidc");
        factory.MarkOidcStage(OidcStage.CallbackRequested);
        using var completion = await browser.GetAsync(callback.PathAndQuery);
        if (completion.StatusCode != HttpStatusCode.Redirect)
        {
            throw new InvalidOperationException(await DescribeCallbackFailureAsync(
                completion,
                factory));
        }

        factory.MarkOidcStage(OidcStage.Completed);
        var sessionFile = new DirectoryInfo(factory.SessionDirectory)
            .GetFiles("session-*.ticket")
            .Single(file => !existingTickets.Contains(file.Name));
        var id = Path.GetFileNameWithoutExtension(sessionFile.Name)["session-".Length..];
        var sessionKey = $"session:{id}";
        var store = factory.Services.GetRequiredService<ProtectedTicketStore>();
        var ticket = await store.RetrieveAsync(sessionKey)
            ?? throw new InvalidOperationException("The BFF did not persist its authenticated ticket.");
        var subject = ticket.Principal.FindFirstValue("sub")
            ?? ticket.Principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("The real identity token had no subject.");
        var accessToken = ticket.Properties.GetTokenValue("access_token")!;
        var idToken = ticket.Properties.GetTokenValue("id_token")!;
        var refreshToken = ticket.Properties.GetTokenValue("refresh_token")!;
        var cookie = completion.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? string.Join(";", cookies)
            : string.Empty;
        return new BlazorLogin(
            authorizationUri,
            sessionKey,
            subject,
            accessToken,
            idToken,
            refreshToken,
            cookie);
    }

    private static async Task AssertChallengeCookiesAsync(HttpResponseMessage challenge)
    {
        string[] values = challenge.Headers.TryGetValues("Set-Cookie", out var headers)
            ? headers.ToArray()
            : [];
        IList<Microsoft.Net.Http.Headers.SetCookieHeaderValue> parsed =
            Microsoft.Net.Http.Headers.SetCookieHeaderValue.ParseList(values);
        Microsoft.Net.Http.Headers.SetCookieHeaderValue[] protocolCookies = parsed
            .Where(cookie => IsProtocolCookie(cookie.Name.Value))
            .ToArray();
        DateTimeOffset wallNow = TimeProvider.System.GetUtcNow();

        await Assert.That(protocolCookies.Any(cookie =>
            cookie.Name.Value?.StartsWith(".AspNetCore.Correlation.", StringComparison.Ordinal) == true)).IsTrue();
        await Assert.That(protocolCookies.Any(cookie =>
            cookie.Name.Value?.StartsWith(".AspNetCore.OpenIdConnect.Nonce.", StringComparison.Ordinal) == true)).IsTrue();
        foreach (Microsoft.Net.Http.Headers.SetCookieHeaderValue cookie in protocolCookies)
        {
            await Assert.That(cookie.Expires).IsNotNull();
            await Assert.That(cookie.Expires!.Value).IsGreaterThan(wallNow);
        }

        var container = new CookieContainer();
        var callback = new Uri("https://localhost/signin-oidc");
        foreach (string value in values)
        {
            container.SetCookies(callback, value);
        }

        string[] retainedNames = container.GetCookies(callback)
            .Cast<Cookie>()
            .Select(cookie => cookie.Name)
            .ToArray();
        await Assert.That(retainedNames.Any(name =>
            name.StartsWith(".AspNetCore.Correlation.", StringComparison.Ordinal))).IsTrue();
        await Assert.That(retainedNames.Any(name =>
            name.StartsWith(".AspNetCore.OpenIdConnect.Nonce.", StringComparison.Ordinal))).IsTrue();
    }

    private static bool IsProtocolCookie(string? name) =>
        name?.StartsWith(".AspNetCore.Correlation.", StringComparison.Ordinal) == true
        || name?.StartsWith(".AspNetCore.OpenIdConnect.Nonce.", StringComparison.Ordinal) == true;

    private static async Task<string> DescribeCallbackFailureAsync(
        HttpResponseMessage response,
        RealBlazorFactory factory)
    {
        string mediaType = response.Content.Headers.ContentType?.MediaType ?? "none";
        int? bodyStatus = null;
        string[] fields = [];
        if (string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mediaType, "application/problem+json", StringComparison.OrdinalIgnoreCase))
        {
            await using Stream content = await response.Content.ReadAsStreamAsync();
            using JsonDocument document = await JsonDocument.ParseAsync(content);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                fields = document.RootElement.EnumerateObject()
                    .Select(property => property.Name)
                    .Take(16)
                    .ToArray();
                if (document.RootElement.TryGetProperty("status", out JsonElement status)
                    && status.TryGetInt32(out int value))
                {
                    bodyStatus = value;
                }
            }
        }

        return $"OIDC callback failed. Stage={factory.CurrentOidcStage}; "
            + $"Status={(int)response.StatusCode}; ContentType={mediaType}; "
            + $"BodyStatus={bodyStatus?.ToString() ?? "none"}; "
            + $"BodyFields=[{string.Join(',', fields)}]; {factory.OidcFailureSummary}";
    }

    private static async Task AssertOpaqueSessionAsync(string sessionDirectory, BlazorLogin login)
    {
        string id = login.SessionKey["session:".Length..];
        var file = new FileInfo(Path.Combine(sessionDirectory, $"session-{id}.ticket"));
        await Assert.That(file.Exists).IsTrue();
        var bytes = await File.ReadAllBytesAsync(file.FullName);
        await Assert.That(Contains(bytes, Encoding.UTF8.GetBytes(login.AccessToken))).IsFalse();
        await Assert.That(Contains(bytes, Encoding.UTF8.GetBytes(login.RefreshToken))).IsFalse();
        await Assert.That(Contains(bytes, Encoding.UTF8.GetBytes(login.Subject))).IsFalse();
        await Assert.That(login.BrowserCookie).DoesNotContain(login.AccessToken);
        await Assert.That(login.BrowserCookie).DoesNotContain(login.RefreshToken);
        await Assert.That(login.BrowserCookie).DoesNotContain("eyJ");
    }

    private static async Task<OperatorState> AssertBootstrapOwnerAsync(
        Uri apiBaseUri,
        string accessToken)
    {
        using var api = CreateApiClient(apiBaseUri, accessToken);
        using HttpResponseMessage issue = await api.PostAsJsonAsync(
            "api/initialization/proof",
            new IssueBootstrapProofRequest("local-development-initialization-secret"));
        issue.EnsureSuccessStatusCode();
        BootstrapProofResponse proof = await issue.Content.ReadFromJsonAsync<BootstrapProofResponse>()
            ?? throw new InvalidOperationException("The bootstrap proof response was empty.");
        using HttpResponseMessage claim = await api.PostAsJsonAsync(
            "api/initialization/owner",
            new ClaimFirstOwnerRequest(proof.Proof));
        claim.EnsureSuccessStatusCode();
        return await GetCurrentOperatorAsync(api);
    }

    private static async Task AssertOwnerAuthorityAsync(
        Uri apiBaseUri,
        string accessToken)
    {
        using var api = CreateApiClient(apiBaseUri, accessToken);
        using HttpResponseMessage response = await api.GetAsync("api/operator/authority");
        response.EnsureSuccessStatusCode();
        await using Stream content = await response.Content.ReadAsStreamAsync();
        using JsonDocument document = await JsonDocument.ParseAsync(content);
        JsonElement root = document.RootElement;

        await Assert.That(root.GetProperty("isInstanceAdmin").GetBoolean()).IsTrue();
        await Assert.That(root.GetProperty("adminTenantIds").ValueKind)
            .IsEqualTo(JsonValueKind.Array);
        await Assert.That(root.GetProperty("adminOrganizationIds").ValueKind)
            .IsEqualTo(JsonValueKind.Array);
    }

    private static async Task<OperatorState> EnrollCurrentOperatorAsync(
        Uri apiBaseUri,
        string accessToken)
    {
        using var api = CreateApiClient(apiBaseUri, accessToken);
        return await GetCurrentOperatorAsync(api);
    }

    private static async Task<OperatorState> GetCurrentOperatorAsync(HttpClient api)
    {
        using HttpResponseMessage response = await api.GetAsync("api/operators/me");
        response.EnsureSuccessStatusCode();
        return await ReadOperatorAsync(response);
    }

    private static async Task<OperatorState> ActivateOperatorAsync(
        Uri apiBaseUri,
        string actorToken,
        OperatorState target,
        IReadOnlyList<OperatorRole> roles)
    {
        using var api = CreateApiClient(apiBaseUri, actorToken);
        using HttpResponseMessage response = await api.PostAsJsonAsync(
            $"api/operators/{target.Id:D}/activate",
            new
            {
                expectedRevision = target.Revision,
                roles = roles.Select(role => role.ToString()).ToArray()
            });
        response.EnsureSuccessStatusCode();
        return await ReadOperatorAsync(response);
    }

    private static async Task<OperatorState> GrantOperatorRoleAsync(
        Uri apiBaseUri,
        string actorToken,
        OperatorState target,
        OperatorRole role)
    {
        using var api = CreateApiClient(apiBaseUri, actorToken);
        using HttpResponseMessage response = await api.PostAsJsonAsync(
            $"api/operators/{target.Id:D}/roles/{role}/grant",
            new { expectedRevision = target.Revision });
        response.EnsureSuccessStatusCode();
        return await ReadOperatorAsync(response);
    }

    private static async Task<OperatorState> RevokeOperatorRoleAsync(
        Uri apiBaseUri,
        string actorToken,
        OperatorState target,
        OperatorRole role)
    {
        using var api = CreateApiClient(apiBaseUri, actorToken);
        using HttpResponseMessage response = await api.PostAsJsonAsync(
            $"api/operators/{target.Id:D}/roles/{role}/revoke",
            new { expectedRevision = target.Revision });
        response.EnsureSuccessStatusCode();
        return await ReadOperatorAsync(response);
    }

    private static async Task AssertLastOwnerCannotLoseOwnerRoleAsync(
        Uri apiBaseUri,
        string actorToken,
        OperatorState soleOwner)
    {
        using var api = CreateApiClient(apiBaseUri, actorToken);
        using HttpResponseMessage response = await api.PostAsJsonAsync(
            $"api/operators/{soleOwner.Id:D}/roles/{OperatorRole.Owner}/revoke",
            new { expectedRevision = soleOwner.Revision });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
    }

    private static HttpClient CreateApiClient(Uri apiBaseUri, string accessToken)
    {
        var client = new HttpClient
        {
            BaseAddress = apiBaseUri,
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            accessToken);
        return client;
    }

    private static async Task<OperatorState> ReadOperatorAsync(HttpResponseMessage response)
    {
        await using Stream content = await response.Content.ReadAsStreamAsync();
        using JsonDocument document = await JsonDocument.ParseAsync(content);
        JsonElement root = document.RootElement;
        return new OperatorState(
            root.GetProperty("id").GetGuid(),
            root.GetProperty("revision").GetInt64());
    }

    private static async Task AssertBffAuthorityAsync(
        HttpClient browser,
        ProtectedTicketStore store,
        string sessionKey,
        bool expected)
    {
        using HttpResponseMessage response = await browser.GetAsync("/admin/instance");
        AuthenticationTicket ticket = await store.RetrieveAsync(sessionKey)
            ?? throw new InvalidOperationException("The BFF authority ticket disappeared.");
        bool ticketAuthorized = ticket.Principal.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true");

        if (expected)
        {
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }
        else
        {
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
            await Assert.That(response.Headers.Location?.AbsolutePath).IsEqualTo("/forbidden");
        }

        await Assert.That(ticketAuthorized).IsEqualTo(expected);
    }

    private static async Task AssertTokenDenialsAsync(
        RealKeycloakFixture platform,
        OperatorScenario scenario,
        BlazorLogin login)
    {
        var wrongIssuer = await platform.AuthorizeCodeAsync(
            "event-control-plane-wrong-issuer",
            "wrong-issuer-local-development-only",
            scope: null);
        await AssertHumanAuthenticationFailsAsync(platform.Authority, wrongIssuer.AccessToken, scenario);
        await AssertHumanAuthenticationFailsAsync(platform.Authority, login.IdToken, scenario);
        var partner = await platform.GetPartnerTokenAsync();
        await AssertHumanAuthenticationFailsAsync(platform.Authority, partner.AccessToken, scenario);

        using (await platform.DetachOperatorScopeAsync())
        {
            var noScope = await platform.AuthorizeCodeAsync(
                "ISLAMU-Control-Plane-Admin",
                "local-development-only");
            await AssertHumanPoliciesAsync(
                platform.Authority,
                noScope.AccessToken,
                scenario,
                enrollmentExpected: false,
                operatorExpected: false);
        }

        var missingSubject = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("azp", "islamu-event-control-plane"), new Claim("sid", "session-only")],
            "test"));
        await Assert.That(ControlPlaneJwtAuthenticationExtensions.RequiredSubject(missingSubject)).IsNull();
    }

    private static async Task AssertRefreshRevocationAsync(
        RealKeycloakFixture platform,
        RealBlazorFactory factory)
    {
        using var browser = factory.CreateHttpsClient();
        BlazorLogin login = await LoginBlazorAsync(platform, factory, browser);
        var store = factory.Services.GetRequiredService<ProtectedTicketStore>();
        var tokens = factory.Services.GetRequiredService<OidcSessionTokenService>();
        var ticket = await store.RetrieveAsync(login.SessionKey)
            ?? throw new InvalidOperationException("The authenticated session disappeared.");
        ExpireAccessToken(ticket);
        await store.RenewAsync(login.SessionKey, ticket);
        var refreshed = await tokens.GetAccessTokenAsync(ticket, "real-refresh", CancellationToken.None);
        await Assert.That(refreshed).IsNotNullOrWhiteSpace();

        ticket = await store.RetrieveAsync(login.SessionKey)
            ?? throw new InvalidOperationException("The refreshed session disappeared.");
        await tokens.RevokeRefreshTokenAsync(ticket, "real-revoke", CancellationToken.None);
        ExpireAccessToken(ticket);
        await store.RenewAsync(login.SessionKey, ticket);
        await Assert.That(await tokens.GetAccessTokenAsync(ticket, "revoked-refresh", CancellationToken.None))
            .IsNull();
        await Assert.That(await store.RetrieveAsync(login.SessionKey)).IsNull();
    }

    private static async Task AssertApiOutageAsync(
        RealKeycloakFixture platform,
        RealBlazorFactory factory,
        HttpClient browser,
        BlazorLogin login,
        ManualTimeProvider now)
    {
        var store = factory.Services.GetRequiredService<ProtectedTicketStore>();
        using var healthClient = factory.CreateHealthClient();
        await WaitForBffHealthAsync(healthClient, HttpStatusCode.OK);
        platform.BlockApi();
        try
        {
            await WaitForBffHealthAsync(healthClient, HttpStatusCode.ServiceUnavailable);
            now.Advance(AdminAuthorityTicketValidator.ValidationInterval);
            await AssertBffAuthorityAsync(browser, store, login.SessionKey, expected: false);
            using HttpResponseMessage alive = await healthClient.GetAsync("/alive");
            await Assert.That(alive.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }
        finally
        {
            platform.ResumeApi();
        }

        await WaitForBffHealthAsync(healthClient, HttpStatusCode.OK);
        now.Advance(AdminAuthorityTicketValidator.ValidationInterval);
        await AssertBffAuthorityAsync(browser, store, login.SessionKey, expected: true);
    }

    private static async Task AssertOidcNetworkOutageAndRecoveryAsync(
        RealKeycloakFixture platform,
        RealBlazorFactory factory,
        HttpClient browser,
        BlazorLogin login,
        ManualTimeProvider now,
        Action<string> setStage)
    {
        var store = factory.Services.GetRequiredService<ProtectedTicketStore>();
        var tokens = factory.Services.GetRequiredService<OidcSessionTokenService>();
        using var healthClient = factory.CreateHealthClient();
        AuthenticationTicket ticket = await store.RetrieveAsync(login.SessionKey)
            ?? throw new InvalidOperationException("The recovery session disappeared.");
        string? originalAccessToken = ticket.Properties.GetTokenValue("access_token");
        string? usableAccessToken = await tokens.GetAccessTokenAsync(
            ticket,
            "oidc-network-precondition",
            CancellationToken.None);
        await Assert.That(string.IsNullOrWhiteSpace(usableAccessToken)).IsFalse();
        await Assert.That(string.Equals(
            usableAccessToken,
            originalAccessToken,
            StringComparison.Ordinal)).IsTrue();
        setStage("keycloak-network-pre-health-200");
        await WaitForBffHealthAsync(healthClient, HttpStatusCode.OK);
        factory.OidcBackchannel.Block();
        try
        {
            setStage("keycloak-network-blocked-health-503");
            await WaitForBffHealthAsync(healthClient, HttpStatusCode.ServiceUnavailable);
            now.Advance(AdminAuthorityTicketValidator.ValidationInterval);
            setStage("keycloak-network-authority-denied");
            await AssertBffAuthorityAsync(browser, store, login.SessionKey, expected: false);
            AuthenticationTicket persistedDenial = await store.RetrieveAsync(login.SessionKey)
                ?? throw new InvalidOperationException("The denied recovery session disappeared.");
            await Assert.That(persistedDenial.Principal.HasClaim(
                ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
                "true")).IsFalse();
            using HttpResponseMessage alive = await healthClient.GetAsync("/alive");
            await Assert.That(alive.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }
        finally
        {
            factory.OidcBackchannel.Resume();
        }

        setStage("keycloak-network-recovered-health-200");
        await WaitForBffHealthAsync(healthClient, HttpStatusCode.OK);
        now.Advance(AdminAuthorityTicketValidator.ValidationInterval);
        setStage("keycloak-network-authority-restored");
        await AssertBffAuthorityAsync(browser, store, login.SessionKey, expected: true);
        AuthenticationTicket restoredTicket = await store.RetrieveAsync(login.SessionKey)
            ?? throw new InvalidOperationException("The restored recovery session disappeared.");
        await Assert.That(ProtectedTicketStore.TryGetSessionKey(
            restoredTicket,
            out string? restoredSessionKey)).IsTrue();
        await Assert.That(restoredSessionKey).IsEqualTo(login.SessionKey);
        await Assert.That(string.Equals(
            restoredTicket.Properties.GetTokenValue("access_token"),
            originalAccessToken,
            StringComparison.Ordinal)).IsTrue();
        using var recoveredBrowser = factory.CreateHttpsClient();
        BlazorLogin recovered = await LoginBlazorAsync(platform, factory, recoveredBrowser);
        setStage("keycloak-network-authority-restored");
        await AssertBffAuthorityAsync(recoveredBrowser, store, recovered.SessionKey, expected: true);
        await AssertOpaqueSessionAsync(factory.SessionDirectory, recovered);
    }

    internal static async Task AssertOidcDiscoveryAvailabilityAsync(
        string authority,
        bool expectedAvailable)
    {
        using var client = CreateCookieLessClient(new Uri($"{authority.TrimEnd('/')}/"));
        try
        {
            using HttpResponseMessage response = await client.GetAsync(
                ".well-known/openid-configuration");
            if (response.IsSuccessStatusCode == expectedAvailable)
            {
                return;
            }
        }
        catch (Exception exception) when (
            !expectedAvailable && exception is HttpRequestException or TaskCanceledException)
        {
            return;
        }

        throw new InvalidOperationException("OIDC discovery did not reach the required boundary.");
    }

    private static async Task<HttpStatusCode> WaitForBffHealthAsync(
        HttpClient browser,
        HttpStatusCode expected)
    {
        DateTimeOffset deadline = TimeProvider.System.GetUtcNow().AddSeconds(30);
        HttpStatusCode? lastStatus = null;
        string failureType = "none";
        var attempts = 0;
        while (TimeProvider.System.GetUtcNow() < deadline)
        {
            attempts++;
            try
            {
                using HttpResponseMessage response = await browser.GetAsync("/health");
                lastStatus = response.StatusCode;
                failureType = "none";
                if (response.StatusCode == expected)
                {
                    return response.StatusCode;
                }
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TaskCanceledException)
            {
                failureType = exception.GetType().Name;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }

        throw new BffHealthBoundaryException(expected, attempts, lastStatus, failureType);
    }

    private static async Task<string> CaptureBlockedOidcFailureAsync(
        HttpClient client,
        Uri target,
        string bearerToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, target);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        try
        {
            using HttpResponseMessage response = await client.SendAsync(request);
            return $"UnexpectedStatus={(int)response.StatusCode}";
        }
        catch (HttpRequestException exception)
        {
            return exception.ToString();
        }
    }

    private static HttpClient CreateCookieLessClient(Uri baseUri) =>
        new(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        })
        {
            BaseAddress = baseUri,
            Timeout = TimeSpan.FromSeconds(5)
        };

    private static async Task AssertHumanAuthenticationFailsAsync(
        string authority,
        string token,
        ICurrentActorEnricher enricher)
    {
        await using var provider = CreateJwtProvider(authority, enricher);
        await using var scope = provider.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token).ToString();
        var authentication = await context.AuthenticateAsync(
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme);
        await Assert.That(authentication.Succeeded).IsFalse();
    }

    private static async Task AssertHumanPoliciesAsync(
        string authority,
        string token,
        ICurrentActorEnricher enricher,
        bool enrollmentExpected,
        bool operatorExpected)
    {
        await using var provider = CreateJwtProvider(authority, enricher);
        await using var scope = provider.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token).ToString();
        var authentication = await context.AuthenticateAsync(
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme);
        await Assert.That(authentication.Succeeded).IsTrue();
        var principal = authentication.Principal
            ?? throw new InvalidOperationException("The real access token produced no principal.");
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var enrollment = await authorization.AuthorizeAsync(
            principal,
            context,
            ControlPlaneJwtAuthenticationExtensions.HumanEnrollmentPolicy);
        var ordinary = await authorization.AuthorizeAsync(
            principal,
            context,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy);
        if (operatorExpected)
        {
            await Assert.That(context.Items[RequestContextKeys.CurrentActorKind])
                .IsEqualTo(CurrentActorKind.HumanOperator);
            var profile = context.Items[RequestContextKeys.CurrentActorProfile] as CurrentActorProfile
                ?? throw new InvalidOperationException("JWT validation did not attach an operator profile.");
            await Assert.That(profile.OperatorStatus).IsEqualTo(OperatorAccountStatus.Active);
            await Assert.That(profile.Roles.Count).IsGreaterThan(0);
            await Assert.That(principal.IsInRole("control-plane-operator")).IsTrue();
            await Assert.That(principal.Claims
                    .Where(claim => claim.Type is "scope" or "scp")
                    .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
                .Contains("control-plane.operator");
        }
        await Assert.That(enrollment.Succeeded).IsEqualTo(enrollmentExpected);
        await Assert.That(ordinary.Succeeded).IsEqualTo(operatorExpected);
    }

    private static ServiceProvider CreateJwtProvider(
        string authority,
        ICurrentActorEnricher enricher)
    {
        var values = new Dictionary<string, string?>
        {
            ["ApiJwt:Authority"] = authority,
            ["ApiJwt:Audience"] = "event-control-plane-api",
            ["ApiJwt:AuthorizedParties:0"] = "islamu-event-control-plane",
            ["PartnerMachineJwt:Authority"] = authority,
            ["PartnerMachineJwt:Audience"] = "event-control-plane-api",
            ["PartnerMachineJwt:AuthorizedParties:0"] = "event-control-plane-partner-automation"
        };
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton(enricher);
        services.AddControlPlaneJwtAuthentication(
            new ConfigurationBuilder().AddInMemoryCollection(values).Build(),
            new TestEnvironment());
        return services.BuildServiceProvider();
    }

    private static void ExpireAccessToken(AuthenticationTicket ticket) =>
        ticket.Properties.UpdateTokenValue(
            "expires_at",
            TimeProvider.System.GetUtcNow().AddMinutes(-1).ToString("O"));

    private static bool Contains(byte[] source, byte[] value) =>
        source.AsSpan().IndexOf(value) >= 0;

    private static async Task AssertEndpointClosedAsync(Uri? endpoint)
    {
        if (endpoint is null)
        {
            throw new InvalidOperationException("A required runtime endpoint was not captured.");
        }

        for (var attempt = 0; attempt < 20; attempt++)
        {
            using var connection = new TcpClient();
            try
            {
                await connection.ConnectAsync(endpoint.IdnHost, endpoint.Port)
                    .WaitAsync(TimeSpan.FromMilliseconds(250));
            }
            catch (Exception exception) when (exception is SocketException or TimeoutException)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }

        throw new InvalidOperationException("A security-contract listener remained reachable after disposal.");
    }

    private static async Task DeleteStateRootAsync(string stateRoot)
    {
        for (var attempt = 0; attempt < 20 && Directory.Exists(stateRoot); attempt++)
        {
            try
            {
                Directory.Delete(stateRoot, recursive: true);
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250));
            }
        }

        if (Directory.Exists(stateRoot))
        {
            throw new IOException("The isolated security-contract state root could not be removed.");
        }
    }

    private static string Subject(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var document = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String(payload));
        return document.RootElement.GetProperty("sub").GetString()
            ?? throw new InvalidOperationException("The real token had no subject.");
    }

    private static ControlPlaneDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options);

    private sealed record OperatorState(Guid Id, long Revision);

    private sealed record BlazorLogin(
        Uri AuthorizationUri,
        string SessionKey,
        string Subject,
        string AccessToken,
        string IdToken,
        string RefreshToken,
        string BrowserCookie);

    private enum OidcStage
    {
        None,
        ChallengeRequested,
        ChallengeIssued,
        CallbackRequested,
        MessageReceived,
        AuthorizationCodeReceived,
        TokenResponseReceived,
        TokenValidated,
        UserInformationReceived,
        TicketReceived,
        Completed
    }

    private sealed class RealBlazorFactory(
        string authority,
        Uri apiBaseUri,
        string stateRoot,
          TimeProvider timeProvider)
          : WebApplicationFactory<BlazorHost::Program>
      {
          private static readonly IReadOnlySet<string> AllowedProtocolErrors = new HashSet<string>(
              [
                  "access_denied",
                  "invalid_client",
                  "invalid_grant",
                  "invalid_request",
                  "server_error",
                  "temporarily_unavailable"
              ],
              StringComparer.Ordinal);
          private OidcFailureSnapshot? _oidcFailure;
          private string? _protocolError;

          internal string SessionDirectory { get; } = Path.Combine(stateRoot, "sessions");
          internal OidcBackchannelAvailability OidcBackchannel { get; } = new();
          internal OidcStage CurrentOidcStage { get; private set; }
          internal string OidcFailureSummary => _oidcFailure is null
              ? "FailureTypes=[]; ProtocolError=none"
              : $"FailedAfter={_oidcFailure.Stage}; "
                + $"FailureTypes=[{string.Join('>', _oidcFailure.TypeNames)}]; "
                + $"ProtocolError={_oidcFailure.ProtocolError ?? "none"}";

          internal void MarkOidcStage(OidcStage stage)
          {
              CurrentOidcStage = stage;
              if (stage == OidcStage.ChallengeRequested)
              {
                  _oidcFailure = null;
                  _protocolError = null;
              }
          }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("BlazorOidc:Authority", authority);
            builder.UseSetting("BlazorOidc:ClientId", "islamu-event-control-plane");
            builder.UseSetting("BlazorOidc:ClientSecret", "local-development-only");
            builder.UseSetting("ControlPlaneApi:BaseUrl", apiBaseUri.AbsoluteUri);
            builder.UseSetting("BffSession:KeyDirectory", Path.Combine(stateRoot, "keys"));
              builder.UseSetting("BffSession:SessionDirectory", SessionDirectory);
              builder.ConfigureTestServices(services =>
              {
                  services.Configure<OpenIdConnectOptions>(
                      OpenIdConnectDefaults.AuthenticationScheme,
                      options => options.BackchannelHttpHandler =
                          OidcBackchannel.CreatePrimaryHandler());
                  services.AddHttpClient("ControlPlaneOidcDiscovery")
                      .AddHttpMessageHandler(OidcBackchannel.CreateDelegatingHandler);
                  services.AddHttpClient(OidcSessionTokenService.HttpClientName)
                      .AddHttpMessageHandler(OidcBackchannel.CreateDelegatingHandler);
                  services.RemoveAll<AdminAuthorityTicketValidator>();
                  services.AddScoped(serviceProvider => new AdminAuthorityTicketValidator(
                      serviceProvider.GetRequiredService<ProtectedTicketStore>(),
                      serviceProvider.GetRequiredService<OidcSessionTokenService>(),
                      serviceProvider.GetRequiredService<AdminAuthorityClaimsEnricher>(),
                      timeProvider,
                      serviceProvider.GetRequiredService<ILogger<AdminAuthorityTicketValidator>>()));
                  services.PostConfigure<OpenIdConnectOptions>(
                      OpenIdConnectDefaults.AuthenticationScheme,
                      options =>
                      {
                          options.TimeProvider = TimeProvider.System;
                          OpenIdConnectEvents events = options.Events;
                          var onMessageReceived = events.OnMessageReceived;
                          events.OnMessageReceived = context =>
                          {
                              MarkOidcStage(OidcStage.MessageReceived);
                              _protocolError = NormalizeProtocolError(context.ProtocolMessage?.Error);
                              return onMessageReceived(context);
                          };
                          var onAuthorizationCodeReceived = events.OnAuthorizationCodeReceived;
                          events.OnAuthorizationCodeReceived = context =>
                          {
                              MarkOidcStage(OidcStage.AuthorizationCodeReceived);
                              return onAuthorizationCodeReceived(context);
                          };
                          var onTokenResponseReceived = events.OnTokenResponseReceived;
                          events.OnTokenResponseReceived = context =>
                          {
                              MarkOidcStage(OidcStage.TokenResponseReceived);
                              return onTokenResponseReceived(context);
                          };
                          var onTokenValidated = events.OnTokenValidated;
                          events.OnTokenValidated = context =>
                          {
                              MarkOidcStage(OidcStage.TokenValidated);
                              return onTokenValidated(context);
                          };
                          var onUserInformationReceived = events.OnUserInformationReceived;
                          events.OnUserInformationReceived = context =>
                          {
                              MarkOidcStage(OidcStage.UserInformationReceived);
                              return onUserInformationReceived(context);
                          };
                          var onTicketReceived = events.OnTicketReceived;
                          events.OnTicketReceived = context =>
                          {
                              MarkOidcStage(OidcStage.TicketReceived);
                              return onTicketReceived(context);
                          };
                          var onRemoteFailure = events.OnRemoteFailure;
                          events.OnRemoteFailure = context =>
                          {
                              _oidcFailure = OidcFailureSnapshot.Create(
                                  CurrentOidcStage,
                                  context.Failure,
                                  _protocolError);
                              return onRemoteFailure(context);
                          };
                      });
                  services.PostConfigure<CookieAuthenticationOptions>(
                      CookieAuthenticationDefaults.AuthenticationScheme,
                      options => options.TimeProvider = TimeProvider.System);
              });
          }

          internal HttpClient CreateHttpsClient() =>
            CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true,
                  BaseAddress = new Uri("https://localhost")
              });

          internal HttpClient CreateHealthClient()
          {
              HttpClient client = CreateClient(new WebApplicationFactoryClientOptions
              {
                  AllowAutoRedirect = false,
                  HandleCookies = false,
                  BaseAddress = new Uri("https://localhost")
              });
              client.Timeout = TimeSpan.FromSeconds(10);
              return client;
          }

          internal static string? NormalizeProtocolError(string? value) =>
              string.IsNullOrWhiteSpace(value)
                  ? null
                  : AllowedProtocolErrors.Contains(value)
                      ? value
                      : "unclassified";
      }

    private sealed class OidcBackchannelAvailability
    {
        private int _blocked;
        private long _forwardedRequestCount;

        internal long ForwardedRequestCount => Interlocked.Read(ref _forwardedRequestCount);

        internal void Block() => Volatile.Write(ref _blocked, 1);

        internal void Resume() => Volatile.Write(ref _blocked, 0);

        internal DelegatingHandler CreateDelegatingHandler() =>
            new FailClosedOidcBackchannelHandler(this);

        internal HttpMessageHandler CreatePrimaryHandler() =>
            new FailClosedOidcBackchannelHandler(this)
            {
                InnerHandler = new HttpClientHandler
                {
                    AllowAutoRedirect = false,
                    UseCookies = false
                }
            };

        internal void BeforeForward()
        {
            if (Volatile.Read(ref _blocked) != 0)
            {
                throw new HttpRequestException("The test OIDC backchannel is unavailable.");
            }

            Interlocked.Increment(ref _forwardedRequestCount);
        }
    }

    private sealed class FailClosedOidcBackchannelHandler(
        OidcBackchannelAvailability availability) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            availability.BeforeForward();
            return base.SendAsync(request, cancellationToken);
        }
    }

    private sealed record OidcFailureSnapshot(
        OidcStage Stage,
        IReadOnlyList<string> TypeNames,
        string? ProtocolError)
    {
        internal static OidcFailureSnapshot Create(
            OidcStage stage,
            Exception? failure,
            string? protocolError)
        {
            var types = new List<string>();
            for (Exception? current = failure; current is not null && types.Count < 8; current = current.InnerException)
            {
                types.Add(current.GetType().Name);
            }

            return new(
                stage,
                types,
                protocolError);
        }
    }

    internal sealed class BffHealthBoundaryException(
        HttpStatusCode expected,
        int attempts,
        HttpStatusCode? lastStatus,
        string failureType)
        : TimeoutException(
            $"The BFF health state did not reach the expected boundary. Expected={(int)expected}; "
            + $"Attempts={attempts}; LastStatus={(lastStatus is null ? "none" : ((int)lastStatus).ToString())}; "
            + $"FailureType={failureType}.")
    {
        internal HttpStatusCode? LastStatus { get; } = lastStatus;
    }

    private sealed class DelayedUnavailableHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }
    }

      private sealed class ManualTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
        internal void Advance(TimeSpan duration) => utcNow += duration;
    }

    private sealed class OperatorScenario(string connectionString)
        : ICurrentActorEnricher
    {
        private readonly FixedClock _clock = new();

        public async Task<CurrentActorProfile> EnrichHumanAsync(
            string subject,
            Guid? requestedSupportGrantId,
            CancellationToken cancellationToken)
        {
            await using var context = CreateContext(connectionString);
            var enricher = new CurrentActorEnricher(
                new OperatorAccountRepository(context),
                new SupportGrantRepository(context),
                new ControlPlaneUnitOfWork(context),
                new Version7UuidGenerator(),
                _clock);
            return await enricher.EnrichHumanAsync(
                subject,
                requestedSupportGrantId,
                cancellationToken);
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class Version7UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "PlatformDependenciesTests";
        public string WebRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

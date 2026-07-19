// ABOUTME: Exercises opaque protected-ticket bearer continuity across Interactive Server circuit activities.
// ABOUTME: Proves the generated client path remains isolated, stack-safe, and fail-closed without HttpContext.

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Event.ControlPlane.Blazor.Api;
using Event.ControlPlane.Blazor.Authentication;
using Event.ControlPlane.Blazor.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.Blazor.IntegrationTests;

public sealed class CircuitBearerContinuityTests
{
    [Test]
    public async Task AdapterGeneratedClientForwardsCurrentProtectedSessionWithNullHttpContext()
    {
        using var harness = new SessionHarness();
        var session = await harness.StoreAsync("operator-a", "server-token-a", "circuit-a");
        var capture = new PartnerContextHandler();
        using var client = harness.CreateClient(capture);
        var adapter = new FleetControlPlaneApiAdapter(
            new ControlPlaneApiClient(client),
            NullLogger<FleetControlPlaneApiAdapter>.Instance);

        using (harness.Ambient.BeginActivity(session))
        {
            var result = await adapter.GetContextAsync();
            await Assert.That(result.IsSuccess).IsTrue();
        }

        await Assert.That(capture.Authorization).IsEqualTo("Bearer server-token-a");
        await Assert.That(capture.Uri).IsEqualTo("https://api.test/api/partners");
    }

    [Test]
    public async Task AmbientActivitiesRestoreNestedAndParallelSessionIdentity()
    {
        using var harness = new SessionHarness();
        var first = await harness.StoreAsync("operator-a", "server-token-a", "circuit-a");
        var second = await harness.StoreAsync("operator-b", "server-token-b", "circuit-b");
        var capture = new AuthorizationCaptureHandler();
        using var client = harness.CreateClient(capture);

        using (harness.Ambient.BeginActivity(first))
        {
            await client.GetAsync("outer-before");
            try
            {
                using var inner = harness.Ambient.BeginActivity(second);
                await client.GetAsync("inner");
                throw new InvalidOperationException("scope-test");
            }
            catch (InvalidOperationException)
            {
                await client.GetAsync("outer-after");
            }

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            try
            {
                using var interrupted = harness.Ambient.BeginActivity(second);
                await Task.FromCanceled(cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                await Assert.That(harness.Ambient.Current?.CircuitId).IsEqualTo("circuit-a");
            }
        }

        await Task.WhenAll(
            SendInActivityAsync(harness.Ambient, client, first, "parallel-a"),
            SendInActivityAsync(harness.Ambient, client, second, "parallel-b"));

        await Assert.That(capture.Authorization["/outer-before"]).IsEqualTo("Bearer server-token-a");
        await Assert.That(capture.Authorization["/inner"]).IsEqualTo("Bearer server-token-b");
        await Assert.That(capture.Authorization["/outer-after"]).IsEqualTo("Bearer server-token-a");
        await Assert.That(capture.Authorization["/parallel-a"]).IsEqualTo("Bearer server-token-a");
        await Assert.That(capture.Authorization["/parallel-b"]).IsEqualTo("Bearer server-token-b");
        await Assert.That(harness.Ambient.Current).IsNull();
    }

    [Test]
    public async Task WrongSubjectRemovedCorruptAndMissingSessionsForwardNoAuthorization()
    {
        using var harness = new SessionHarness();
        var current = await harness.StoreAsync("operator-a", "server-token-a", "circuit-a");
        var removed = await harness.StoreAsync("operator-b", "server-token-b", "circuit-b");
        var corrupt = await harness.StoreAsync("operator-c", "server-token-c", "circuit-c");
        var expiredTicket = Ticket("operator-d", "server-token-d");
        expiredTicket.Properties.ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
        var expired = new CircuitSessionReference(
            await harness.Store.StoreAsync(expiredTicket, CancellationToken.None),
            "operator-d",
            "circuit-d");
        await harness.Store.RemoveSessionAsync(removed.SessionKey, CancellationToken.None);
        await File.WriteAllBytesAsync(harness.TicketPath(corrupt.SessionKey), [0x01, 0x02, 0x03]);
        var capture = new AuthorizationCaptureHandler();
        using var client = harness.CreateClient(capture);

        await SendInActivityAsync(
            harness.Ambient,
            client,
            current with { Subject = "operator-b" },
            "wrong-subject",
            callerAuthorization: "forged");
        await SendInActivityAsync(harness.Ambient, client, removed, "removed");
        await SendInActivityAsync(harness.Ambient, client, corrupt, "corrupt");
        await SendInActivityAsync(harness.Ambient, client, expired, "expired");
        await client.GetAsync("missing");

        await Assert.That(capture.Authorization.Values.All(string.IsNullOrEmpty)).IsTrue();
    }

    [Test]
    public async Task HttpRequestAuthenticationTakesPrecedenceAndFailureDoesNotUseCircuitState()
    {
        using var harness = new SessionHarness();
        var circuit = await harness.StoreAsync("operator-a", "circuit-token", "circuit-a");
        var requestTicket = Ticket("operator-b", "request-token");
        var authenticated = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton<IAuthenticationService>(new StubAuthenticationService(
                    AuthenticateResult.Success(requestTicket)))
                .BuildServiceProvider()
        };
        var capture = new AuthorizationCaptureHandler();
        using var client = harness.CreateClient(capture, authenticated);

        using (harness.Ambient.BeginActivity(circuit))
        {
            await client.GetAsync("request-wins");
        }

        var unauthenticated = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton<IAuthenticationService>(new StubAuthenticationService(
                    AuthenticateResult.NoResult()))
                .BuildServiceProvider()
        };
        using var anonymousClient = harness.CreateClient(capture, unauthenticated);
        using (harness.Ambient.BeginActivity(circuit))
        {
            await anonymousClient.GetAsync("request-fails-closed");
        }

        await Assert.That(capture.Authorization["/request-wins"]).IsEqualTo("Bearer request-token");
        await Assert.That(capture.Authorization["/request-fails-closed"]).IsEmpty();
    }

    [Test]
    public async Task ConcurrentCircuitCallsShareProtectedTicketRefreshLeaseAndCas()
    {
        var provider = new OidcRefreshHandler();
        using var harness = new SessionHarness(provider);
        var properties = new AuthenticationProperties
        {
            IssuedUtc = DateTimeOffset.UtcNow,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1)
        };
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = "access_token", Value = "expired-circuit-token" },
            new AuthenticationToken { Name = "refresh_token", Value = "refresh-circuit-token" },
            new AuthenticationToken
            {
                Name = "expires_at",
                Value = DateTimeOffset.UtcNow.AddMinutes(-1).ToString("O", CultureInfo.InvariantCulture)
            }
        ]);
        var key = await harness.Store.StoreAsync(new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "operator-a")], "oidc")),
            properties,
            CookieAuthenticationDefaults.AuthenticationScheme));
        var session = new CircuitSessionReference(key, "operator-a", "circuit-a");
        var capture = new AuthorizationCaptureHandler();
        using var client = harness.CreateClient(capture);

        await Task.WhenAll(
            SendInActivityAsync(harness.Ambient, client, session, "refresh-a"),
            SendInActivityAsync(harness.Ambient, client, session, "refresh-b"));

        await Assert.That(capture.Authorization["/refresh-a"]).IsEqualTo("Bearer rotated-circuit-token");
        await Assert.That(capture.Authorization["/refresh-b"]).IsEqualTo("Bearer rotated-circuit-token");
        await Assert.That(provider.TokenRequests).IsEqualTo(1);
        var refreshed = await harness.Store.RetrieveAsync(key, CancellationToken.None);
        await Assert.That(refreshed!.Properties.GetTokenValue("access_token"))
            .IsEqualTo("rotated-circuit-token");
    }

    [Test]
    public async Task CircuitCloseClearsOnlyLocalReferenceAndHostRegistersScopedHandler()
    {
        using var harness = new SessionHarness();
        var ticket = Ticket("operator-a", "server-token-a");
        var key = await harness.Store.StoreAsync(ticket, CancellationToken.None);
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton<IAuthenticationService>(new StubAuthenticationService(
                    AuthenticateResult.Success(ticket)))
                .BuildServiceProvider()
        };
        var handler = new ControlPlaneCircuitHandler(
            new HttpContextAccessor { HttpContext = context },
            harness.Ambient,
            NullLogger<ControlPlaneCircuitHandler>.Instance);
        await handler.CaptureAsync("circuit-a", CancellationToken.None);

        using (handler.BeginActivity())
        {
            await Assert.That(harness.Ambient.Current?.SessionKey).IsEqualTo(key);
        }

        handler.Clear("circuit-a");
        using (handler.BeginActivity())
        {
            await Assert.That(harness.Ambient.Current).IsNull();
        }

        await Assert.That(await harness.Store.RetrieveAsync(key, CancellationToken.None)).IsNotNull();

        await using var factory = new ControlPlaneApplicationFactory();
        using var serviceScope = factory.Services.CreateScope();
        var registered = serviceScope.ServiceProvider.GetServices<CircuitHandler>();
        await Assert.That(registered.OfType<ControlPlaneCircuitHandler>()).HasSingleItem();
    }

    [Test]
    public async Task ClosingOneCircuitKeepsSecondCircuitForSharedProtectedTicketAuthorized()
    {
        using var harness = new SessionHarness();
        var ticket = Ticket("operator-a", "server-token-a");
        var key = await harness.Store.StoreAsync(ticket, CancellationToken.None);
        var first = await CaptureCircuitAsync(harness, ticket, "circuit-a");
        var second = await CaptureCircuitAsync(harness, ticket, "circuit-b");
        var capture = new AuthorizationCaptureHandler();
        using var client = harness.CreateClient(capture);

        using (first.BeginActivity())
        {
            await client.GetAsync("first-before-close");
        }

        using (second.BeginActivity())
        {
            await client.GetAsync("second-before-close");
        }

        first.Clear("circuit-a");
        using (first.BeginActivity())
        {
            await client.GetAsync("first-after-close");
        }

        using (second.BeginActivity())
        {
            await client.GetAsync("second-after-close");
        }

        await Assert.That(capture.Authorization["/first-before-close"])
            .IsEqualTo("Bearer server-token-a");
        await Assert.That(capture.Authorization["/second-before-close"])
            .IsEqualTo("Bearer server-token-a");
        await Assert.That(capture.Authorization["/first-after-close"]).IsEmpty();
        await Assert.That(capture.Authorization["/second-after-close"])
            .IsEqualTo("Bearer server-token-a");
        await Assert.That(await harness.Store.RetrieveAsync(key, CancellationToken.None)).IsNotNull();
    }

    [Test]
    public async Task MismatchedCircuitIdCannotClearAnotherCircuitsAuthority()
    {
        using var harness = new SessionHarness();
        var ticket = Ticket("operator-a", "server-token-a");
        await harness.Store.StoreAsync(ticket, CancellationToken.None);
        var handler = await CaptureCircuitAsync(harness, ticket, "circuit-a");
        var capture = new AuthorizationCaptureHandler();
        using var client = harness.CreateClient(capture);

        handler.Clear("circuit-b");
        using (handler.BeginActivity())
        {
            await client.GetAsync("after-wrong-id-close");
        }

        handler.Clear("circuit-a");
        using (handler.BeginActivity())
        {
            await client.GetAsync("after-matching-id-close");
        }

        await Assert.That(capture.Authorization["/after-wrong-id-close"])
            .IsEqualTo("Bearer server-token-a");
        await Assert.That(capture.Authorization["/after-matching-id-close"]).IsEmpty();
    }

    [Test]
    public async Task DetachedWorkLosesAuthorityAfterActivityDisposeAndCircuitClose()
    {
        using var harness = new SessionHarness();
        var session = await harness.StoreAsync("operator-a", "server-token-a", "circuit-a");
        var capture = new AuthorizationCaptureHandler();
        using var client = harness.CreateClient(capture);
        var activityStarted = NewGate();
        var releaseActivity = NewGate();
        Task detachedActivity;

        using (harness.Ambient.BeginActivity(session))
        {
            detachedActivity = SendAfterGateAsync(
                client,
                "detached-after-dispose",
                activityStarted,
                releaseActivity);
            await activityStarted.Task;
        }

        releaseActivity.SetResult();
        await detachedActivity;

        var ticket = await harness.Store.RetrieveAsync(session.SessionKey, CancellationToken.None)
            ?? throw new InvalidOperationException("The circuit session disappeared.");
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton<IAuthenticationService>(new StubAuthenticationService(
                    AuthenticateResult.Success(ticket)))
                .BuildServiceProvider()
        };
        var circuitHttpContext = new HttpContextAccessor { HttpContext = context };
        var circuitHandler = new ControlPlaneCircuitHandler(
            circuitHttpContext,
            harness.Ambient,
            NullLogger<ControlPlaneCircuitHandler>.Instance);
        await circuitHandler.CaptureAsync("circuit-a", CancellationToken.None);
        circuitHttpContext.HttpContext = null;
        var closeStarted = NewGate();
        var releaseClose = NewGate();
        Task detachedAfterClose;

        using (circuitHandler.BeginActivity())
        {
            detachedAfterClose = SendAfterGateAsync(
                client,
                "detached-after-close",
                closeStarted,
                releaseClose);
            await closeStarted.Task;
            circuitHandler.Clear("circuit-a");
            releaseClose.SetResult();
            await detachedAfterClose;
        }

        await Assert.That(capture.Authorization["/detached-after-dispose"]).IsEmpty();
        await Assert.That(capture.Authorization["/detached-after-close"]).IsEmpty();
        await Assert.That(await harness.Store.RetrieveAsync(
            session.SessionKey,
            CancellationToken.None)).IsNotNull();
    }

    [Test]
    public async Task FailedPhysicalLogoutDeletionStillRevokesOpenCircuitAndRestartedStore()
    {
        var deletionAttempts = 0;
        using var harness = new SessionHarness(deleteTicket: _ =>
        {
            Interlocked.Increment(ref deletionAttempts);
            throw new IOException("injected-ticket-delete-failure");
        });
        var session = await harness.StoreAsync("operator-a", "server-token-a", "circuit-a");
        IOException? failure = null;

        try
        {
            await harness.Store.RemoveSessionAsync(session.SessionKey, CancellationToken.None);
        }
        catch (IOException exception)
        {
            failure = exception;
        }

        var capture = new AuthorizationCaptureHandler();
        using var client = harness.CreateClient(capture);
        await SendInActivityAsync(
            harness.Ambient,
            client,
            session,
            "failed-delete-open-circuit",
            callerAuthorization: "forged");
        var restartedStore = harness.ReopenStore();

        await Assert.That(failure).IsNotNull();
        await Assert.That(deletionAttempts).IsEqualTo(1);
        await Assert.That(File.Exists(harness.TicketPath(session.SessionKey))).IsTrue();
        await Assert.That(capture.Authorization["/failed-delete-open-circuit"]).IsEmpty();
        await Assert.That(await restartedStore.RetrieveAsync(
            session.SessionKey,
            CancellationToken.None)).IsNull();
    }

    private static Task SendAfterGateAsync(
        HttpClient client,
        string path,
        TaskCompletionSource started,
        TaskCompletionSource release) =>
        Task.Run(async () =>
        {
            started.SetResult();
            await release.Task;
            using var response = await client.GetAsync(path);
        });

    private static TaskCompletionSource NewGate() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task<ControlPlaneCircuitHandler> CaptureCircuitAsync(
        SessionHarness harness,
        AuthenticationTicket ticket,
        string circuitId)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton<IAuthenticationService>(new StubAuthenticationService(
                    AuthenticateResult.Success(ticket)))
                .BuildServiceProvider()
        };
        var accessor = new HttpContextAccessor { HttpContext = context };
        var handler = new ControlPlaneCircuitHandler(
            accessor,
            harness.Ambient,
            NullLogger<ControlPlaneCircuitHandler>.Instance);
        await handler.CaptureAsync(circuitId, CancellationToken.None);
        accessor.HttpContext = null;
        return handler;
    }

    private static async Task SendInActivityAsync(
        CircuitSessionAccessor ambient,
        HttpClient client,
        CircuitSessionReference session,
        string path,
        string? callerAuthorization = null)
    {
        using var activity = ambient.BeginActivity(session);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (callerAuthorization is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", callerAuthorization);
        }

        using var response = await client.SendAsync(request);
    }

    private static AuthenticationTicket Ticket(string subject, string accessToken)
    {
        var properties = new AuthenticationProperties
        {
            IssuedUtc = DateTimeOffset.UtcNow,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1)
        };
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = "access_token", Value = accessToken },
            new AuthenticationToken
            {
                Name = "expires_at",
                Value = DateTimeOffset.UtcNow.AddMinutes(10).ToString("O", CultureInfo.InvariantCulture)
            }
        ]);
        return new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", subject)], "oidc")),
            properties,
            CookieAuthenticationDefaults.AuthenticationScheme);
    }

    private sealed class SessionHarness : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateDirectory(Path.Combine(
            Path.GetTempPath(),
            nameof(CircuitBearerContinuityTests),
            Guid.CreateVersion7().ToString("N")));

        private readonly HttpClient? _backchannelClient;

        internal SessionHarness(
            HttpMessageHandler? oidcHandler = null,
            Action<string>? deleteTicket = null)
        {
            var provider = CreateDataProtectionProvider();
            Store = new ProtectedTicketStore(
                provider,
                _directory,
                NullLogger<ProtectedTicketStore>.Instance,
                timeProvider: null,
                deleteTicket);
            _backchannelClient = oidcHandler is null ? null : new HttpClient(oidcHandler);
            var oidc = oidcHandler is null
                ? new BlazorOidcOptions()
                : new BlazorOidcOptions
                {
                    Authority = "https://identity.test/realms/ISLAMU-Control-Plane-Admin",
                    ClientId = BlazorOidcOptions.CanonicalClientId,
                    ClientSecret = "test-only-client-secret"
                };
            Tokens = new OidcSessionTokenService(
                Store,
                oidc,
                oidcHandler is null
                    ? null
                    : OidcAuthorityBoundary.Create(oidc.Authority!, isDevelopment: false),
                new StubHttpClientFactory(_backchannelClient),
                NullLogger<OidcSessionTokenService>.Instance);
        }

        internal CircuitSessionAccessor Ambient { get; } = new();
        internal ProtectedTicketStore Store { get; }
        internal OidcSessionTokenService Tokens { get; }

        internal async Task<CircuitSessionReference> StoreAsync(
            string subject,
            string accessToken,
            string circuitId)
        {
            var key = await Store.StoreAsync(Ticket(subject, accessToken), CancellationToken.None);
            return new CircuitSessionReference(key, subject, circuitId);
        }

        internal HttpClient CreateClient(
            HttpMessageHandler innerHandler,
            HttpContext? httpContext = null) =>
            new(new UserAccessTokenHandler(
                new HttpContextAccessor { HttpContext = httpContext },
                Tokens,
                Ambient)
            {
                InnerHandler = innerHandler
            })
            {
                BaseAddress = new Uri("https://api.test/")
            };

        internal string TicketPath(string key)
        {
            var id = Guid.ParseExact(key["session:".Length..], "N");
            return Path.Combine(_directory.FullName, $"session-{id:N}.ticket");
        }

        internal ProtectedTicketStore ReopenStore() =>
            new(
                CreateDataProtectionProvider(),
                _directory,
                NullLogger<ProtectedTicketStore>.Instance);

        private IDataProtectionProvider CreateDataProtectionProvider() =>
            DataProtectionProvider.Create(
                new DirectoryInfo(Path.Combine(_directory.FullName, "keys")),
                options => options.SetApplicationName("circuit-bearer-tests"));

        public void Dispose()
        {
            _backchannelClient?.Dispose();
            if (_directory.Exists)
            {
                _directory.Delete(recursive: true);
            }
        }
    }

    private sealed class StubHttpClientFactory(HttpClient? client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            client ?? throw new InvalidOperationException(
                "A usable stored token must not call the OIDC provider.");
    }

    private sealed class OidcRefreshHandler : HttpMessageHandler
    {
        private int _tokenRequests;

        internal int TokenRequests => Volatile.Read(ref _tokenRequests);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                return JsonAsync(
                    """
                    {
                      "issuer":"https://identity.test/realms/ISLAMU-Control-Plane-Admin",
                      "token_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/token"
                    }
                    """);
            }

            Interlocked.Increment(ref _tokenRequests);
            return JsonAsync(
                """
                {
                  "access_token":"rotated-circuit-token",
                  "refresh_token":"rotated-refresh-token",
                  "token_type":"Bearer",
                  "expires_in":600
                }
                """);
        }

        private static Task<HttpResponseMessage> JsonAsync(string json) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
    }

    private sealed class AuthorizationCaptureHandler : HttpMessageHandler
    {
        internal ConcurrentDictionary<string, string> Authorization { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Yield();
            Authorization[request.RequestUri!.AbsolutePath] =
                request.Headers.Authorization?.ToString() ?? string.Empty;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }

    private sealed class PartnerContextHandler : HttpMessageHandler
    {
        internal string? Authorization { get; private set; }
        internal string? Uri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.ToString();
            Uri = request.RequestUri?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"partner":null,"_links":{}}""",
                    Encoding.UTF8,
                    "application/json")
            });
        }
    }

    private sealed class StubAuthenticationService(AuthenticateResult result) : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(result);

        public Task ChallengeAsync(
            HttpContext context,
            string? scheme,
            AuthenticationProperties? properties) => Task.CompletedTask;

        public Task ForbidAsync(
            HttpContext context,
            string? scheme,
            AuthenticationProperties? properties) => Task.CompletedTask;

        public Task SignInAsync(
            HttpContext context,
            string? scheme,
            ClaimsPrincipal principal,
            AuthenticationProperties? properties) => Task.CompletedTask;

        public Task SignOutAsync(
            HttpContext context,
            string? scheme,
            AuthenticationProperties? properties) => Task.CompletedTask;
    }
}

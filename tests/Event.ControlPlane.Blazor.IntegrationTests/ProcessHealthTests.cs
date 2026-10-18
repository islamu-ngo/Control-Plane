// ABOUTME: Proves the Interactive Server readiness dependencies and private metrics listener.
// ABOUTME: Keeps process liveness separate from API, session-storage, and shutdown readiness.

using System.Net;
using Event.ControlPlane.Blazor.Authentication;
using Event.ControlPlane.Blazor.Health;
using Event.ControlPlane.ServiceDefaults;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Blazor.IntegrationTests;

public sealed class ProcessHealthTests
{
    [Test]
    public async Task BlazorHost_RegistersOnlyProcessLivenessAndRequiredReadiness()
    {
        await using var factory = new ControlPlaneApplicationFactory();
        HealthCheckServiceOptions options = factory.Services
            .GetRequiredService<IOptions<HealthCheckServiceOptions>>()
            .Value;

        string[] live = options.Registrations
            .Where(registration => registration.Tags.Contains("live"))
            .Select(registration => registration.Name)
            .Order()
            .ToArray();
        string[] ready = options.Registrations
            .Where(registration => registration.Tags.Contains("ready"))
            .Select(registration => registration.Name)
            .Order()
            .ToArray();

        await Assert.That(live).IsEquivalentTo(["self"]);
        await Assert.That(ready).IsEquivalentTo(
        [
            "control-plane-api",
            "data-protection-key-storage",
            "host-stopping",
            "oidc-discovery",
            "protected-ticket-storage"
        ]);
    }

    [Test]
    public async Task DataProtectionKeyReadiness_RealHostFailsClosedAndRecovers()
    {
        string root = Path.Combine(Path.GetTempPath(), $"control-plane-key-health-{Guid.NewGuid():N}");
        string keys = Path.Combine(root, "keys");
        string sessions = Path.Combine(root, "sessions");
        string backup = Path.Combine(root, "key-backup");
        const string canary = "health-response-must-not-expose-this-secret";
        Directory.CreateDirectory(keys);
        Directory.CreateDirectory(sessions);
        var provider = DataProtectionProvider.Create(new DirectoryInfo(keys));
        _ = provider.CreateProtector("process-health-test").Protect(canary);

        var configuration = new Dictionary<string, string?>
        {
            ["BffSession:KeyDirectory"] = keys,
            ["BffSession:SessionDirectory"] = sessions
        };
        await using var factory = new ControlPlaneApplicationFactory(
            environment: "Production",
            overrides: configuration,
            configureServices: services => services.PostConfigure<HealthCheckServiceOptions>(options =>
            {
                foreach (HealthCheckRegistration registration in options.Registrations
                    .Where(registration => registration.Name is "control-plane-api" or "oidc-discovery")
                    .ToArray())
                {
                    options.Registrations.Remove(registration);
                }
            }));
        using var client = factory.CreateHttpsClient();

        try
        {
            using HttpResponseMessage initial = await client.GetAsync("/health");
            CopyDirectory(keys, backup);
            Directory.Delete(keys, recursive: true);

            using HttpResponseMessage alive = await client.GetAsync("/alive");
            using HttpResponseMessage unavailable = await client.GetAsync("/health");
            string unavailableBody = await unavailable.Content.ReadAsStringAsync();

            CopyDirectory(backup, keys);
            using HttpResponseMessage recovered = await client.GetAsync("/health");
            string recoveredBody = await recovered.Content.ReadAsStringAsync();

            foreach (string keyFile in Directory.EnumerateFiles(keys, "key-*.xml"))
            {
                File.Delete(keyFile);
            }

            using HttpResponseMessage missingKeyMaterial = await client.GetAsync("/health");
            string missingKeyMaterialBody = await missingKeyMaterial.Content.ReadAsStringAsync();
            CopyDirectory(backup, keys);
            using HttpResponseMessage keyMaterialRecovered = await client.GetAsync("/health");

            HttpResponseMessage? inaccessible = null;
            HttpResponseMessage? writableAgain = null;
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(keys, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                try
                {
                    inaccessible = await client.GetAsync("/health");
                }
                finally
                {
                    File.SetUnixFileMode(
                        keys,
                        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }

                writableAgain = await client.GetAsync("/health");
            }

            await Assert.That(initial.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(alive.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(unavailable.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
            await Assert.That(recovered.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(missingKeyMaterial.StatusCode)
                .IsEqualTo(HttpStatusCode.ServiceUnavailable);
            await Assert.That(keyMaterialRecovered.StatusCode).IsEqualTo(HttpStatusCode.OK);
            if (inaccessible is not null && writableAgain is not null)
            {
                await Assert.That(inaccessible.StatusCode)
                    .IsEqualTo(HttpStatusCode.ServiceUnavailable);
                await Assert.That(writableAgain.StatusCode).IsEqualTo(HttpStatusCode.OK);
                inaccessible.Dispose();
                writableAgain.Dispose();
            }

            await Assert.That(unavailableBody).DoesNotContain(keys);
            await Assert.That(unavailableBody).DoesNotContain(canary);
            await Assert.That(recoveredBody).DoesNotContain(keys);
            await Assert.That(recoveredBody).DoesNotContain(canary);
            await Assert.That(missingKeyMaterialBody).DoesNotContain(keys);
            await Assert.That(missingKeyMaterialBody).DoesNotContain(canary);
            await Assert.That(Directory.EnumerateFiles(keys, "*.readiness-probe")).IsEmpty();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Test]
    public async Task ApiReadiness_TransitionsOnFailureAndRecovery()
    {
        var handler = new MutableResponseHandler(HttpStatusCode.ServiceUnavailable);
        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.test/")
        };
        var check = new ControlPlaneApiHealthCheck(client);

        HealthCheckResult unavailable = await check.CheckHealthAsync(
            new HealthCheckContext(),
            CancellationToken.None);
        handler.StatusCode = HttpStatusCode.OK;
        HealthCheckResult recovered = await check.CheckHealthAsync(
            new HealthCheckContext(),
            CancellationToken.None);

        await Assert.That(unavailable.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(recovered.Status).IsEqualTo(HealthStatus.Healthy);
    }

    [Test]
    public async Task OidcReadiness_TransitionsOnFailureAndRecoveryWithoutAffectingLiveness()
    {
        var handler = new MutableOidcDiscoveryHandler(HttpStatusCode.ServiceUnavailable);
        await using var factory = new ControlPlaneApplicationFactory(
            configureServices: services =>
            {
                services.AddHttpClient("ControlPlaneOidcDiscovery")
                    .ConfigurePrimaryHttpMessageHandler(() => handler);
                services.PostConfigure<HealthCheckServiceOptions>(options =>
                {
                    HealthCheckRegistration api = options.Registrations.Single(
                        registration => registration.Name == "control-plane-api");
                    options.Registrations.Remove(api);
                });
            });
        using var client = factory.CreateHttpsClient();

        using HttpResponseMessage unavailable = await client.GetAsync("/health");
        using HttpResponseMessage alive = await client.GetAsync("/alive");
        handler.StatusCode = HttpStatusCode.OK;
        using HttpResponseMessage recovered = await client.GetAsync("/health");
        handler.Document = MutableOidcDiscoveryHandler.HostileIssuerDocument;
        using HttpResponseMessage hostileIssuer = await client.GetAsync("/health");
        handler.Document = MutableOidcDiscoveryHandler.OffBoundaryAuthorizationDocument;
        using HttpResponseMessage offBoundaryAuthorization = await client.GetAsync("/health");
        handler.Document = MutableOidcDiscoveryHandler.OffBoundaryTokenDocument;
        using HttpResponseMessage offBoundaryToken = await client.GetAsync("/health");
        handler.Document = MutableOidcDiscoveryHandler.MissingJwksDocument;
        using HttpResponseMessage missingJwks = await client.GetAsync("/health");
        handler.Document = MutableOidcDiscoveryHandler.OffBoundaryJwksDocument;
        using HttpResponseMessage offBoundaryJwks = await client.GetAsync("/health");
        handler.Document = MutableOidcDiscoveryHandler.OversizedValidDocument;
        using HttpResponseMessage declaredOversize = await client.GetAsync("/health");
        handler.UseChunkedContent = true;
        using HttpResponseMessage chunkedOversize = await client.GetAsync("/health");
        handler.UseChunkedContent = false;
        handler.Document = MutableOidcDiscoveryHandler.ValidDocument;
        using HttpResponseMessage boundaryRecovered = await client.GetAsync("/health");

        await Assert.That(unavailable.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(alive.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(recovered.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(hostileIssuer.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(offBoundaryAuthorization.StatusCode)
            .IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(offBoundaryToken.StatusCode)
            .IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(missingJwks.StatusCode)
            .IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(offBoundaryJwks.StatusCode)
            .IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(declaredOversize.StatusCode)
            .IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(chunkedOversize.StatusCode)
            .IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(boundaryRecovered.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task OidcReadiness_RejectsNonJsonDiscoveryDocuments()
    {
        var handler = new MutableOidcDiscoveryHandler(HttpStatusCode.OK)
        {
            MediaType = "text/plain"
        };
        await using var factory = new ControlPlaneApplicationFactory(
            configureServices: services =>
            {
                services.AddHttpClient("ControlPlaneOidcDiscovery")
                    .ConfigurePrimaryHttpMessageHandler(() => handler);
                services.PostConfigure<HealthCheckServiceOptions>(options =>
                {
                    HealthCheckRegistration api = options.Registrations.Single(
                        registration => registration.Name == "control-plane-api");
                    options.Registrations.Remove(api);
                });
            });
        using var client = factory.CreateHttpsClient();

        using HttpResponseMessage result = await client.GetAsync("/health");

        await Assert.That(result.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
    }

    [Test]
    public async Task OidcReadiness_PropagatesCallerCancellation()
    {
        var handler = new CancellationAwareOidcHandler();
        await using var factory = new ControlPlaneApplicationFactory(
            configureServices: services => services.AddHttpClient("ControlPlaneOidcDiscovery")
                .ConfigurePrimaryHttpMessageHandler(() => handler));
        HealthCheckService health = factory.Services.GetRequiredService<HealthCheckService>();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        async Task InvokeAsync() => _ = await health.CheckHealthAsync(
            registration => registration.Name == "oidc-discovery",
            cancellation.Token);

        await Assert.That(InvokeAsync).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task ProtectedTicketReadiness_WritesReadsDeletesAndRecovers()
    {
        string root = Path.Combine(Path.GetTempPath(), $"control-plane-health-{Guid.NewGuid():N}");
        string sessions = Path.Combine(root, "sessions");
        Directory.CreateDirectory(sessions);
        var provider = DataProtectionProvider.Create(new DirectoryInfo(Path.Combine(root, "keys")));
        var store = new ProtectedTicketStore(
            provider,
            new DirectoryInfo(sessions),
            NullLogger<ProtectedTicketStore>.Instance);
        var check = new ProtectedTicketStoreHealthCheck(
            store,
            NullLogger<ProtectedTicketStoreHealthCheck>.Instance);
        var concurrentStore = new ProtectedTicketStore(
            provider,
            new DirectoryInfo(sessions),
            NullLogger<ProtectedTicketStore>.Instance);
        var concurrentCheck = new ProtectedTicketStoreHealthCheck(
            concurrentStore,
            NullLogger<ProtectedTicketStoreHealthCheck>.Instance);

        try
        {
            HealthCheckResult initial = await check.CheckHealthAsync(
                new HealthCheckContext(),
                CancellationToken.None);
            Directory.Delete(sessions, recursive: true);
            HealthCheckResult unavailable = await check.CheckHealthAsync(
                new HealthCheckContext(),
                CancellationToken.None);
            Directory.CreateDirectory(sessions);
            HealthCheckResult recovered = await check.CheckHealthAsync(
                new HealthCheckContext(),
                CancellationToken.None);
            for (var attempt = 0; attempt < 100; attempt++)
            {
                HealthCheckResult repeated = await check.CheckHealthAsync(
                    new HealthCheckContext(),
                    CancellationToken.None);
                await Assert.That(repeated.Status).IsEqualTo(HealthStatus.Healthy);
            }

            HealthCheckResult[] concurrent = await Task.WhenAll(Enumerable.Range(0, 32)
                .Select(index => (index % 2 == 0 ? check : concurrentCheck).CheckHealthAsync(
                    new HealthCheckContext(),
                    CancellationToken.None)));

            await Assert.That(initial.Status).IsEqualTo(HealthStatus.Healthy);
            await Assert.That(unavailable.Status).IsEqualTo(HealthStatus.Unhealthy);
            await Assert.That(recovered.Status).IsEqualTo(HealthStatus.Healthy);
            await Assert.That(concurrent.All(result => result.Status == HealthStatus.Healthy)).IsTrue();
            await Assert.That(Directory.EnumerateFiles(sessions, "session-*.ticket")).IsEmpty();
            await Assert.That(Directory.EnumerateFiles(sessions, "session-*.revoked")).IsEmpty();
            await Assert.That(Directory.EnumerateFiles(sessions, "*.tmp")).IsEmpty();
            await Assert.That(Directory.EnumerateFiles(sessions, "session-*.refresh.lock")).IsEmpty();
            await Assert.That(Directory.EnumerateFiles(sessions, ".readiness.lock").Count())
                .IsLessThanOrEqualTo(1);
            await Assert.That(Directory.EnumerateFiles(sessions).Count())
                .IsLessThanOrEqualTo(1);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task HostStoppingReadiness_FailsWhenShutdownBegins()
    {
        using var lifetime = new TestApplicationLifetime();
        var check = new HostStoppingHealthCheck(lifetime);

        HealthCheckResult running = await check.CheckHealthAsync(
            new HealthCheckContext(),
            CancellationToken.None);
        lifetime.StopApplication();
        HealthCheckResult stopping = await check.CheckHealthAsync(
            new HealthCheckContext(),
            CancellationToken.None);

        await Assert.That(running.Status).IsEqualTo(HealthStatus.Healthy);
        await Assert.That(stopping.Status).IsEqualTo(HealthStatus.Unhealthy);
    }

    [Test]
    public async Task ServiceDefaults_CanOmitOidcReadinessForMigrationHost()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddControlPlaneServiceDefaults(includeOidcReadiness: false);
        await using var app = builder.Build();
        HealthCheckServiceOptions options = app.Services
            .GetRequiredService<IOptions<HealthCheckServiceOptions>>()
            .Value;

        string[] live = options.Registrations
            .Where(registration => registration.Tags.Contains("live"))
            .Select(registration => registration.Name)
            .ToArray();
        string[] ready = options.Registrations
            .Where(registration => registration.Tags.Contains("ready"))
            .Select(registration => registration.Name)
            .ToArray();

        await Assert.That(live).IsEquivalentTo(["self"]);
        await Assert.That(ready).IsEmpty();
    }

    [Test]
    public async Task MetricsEndpoint_IsPrivateToManagementPort9090()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, 0);
            options.Listen(IPAddress.Loopback, ControlPlaneServiceDefaultsExtensions.ManagementPort);
        });
        builder.AddControlPlaneServiceDefaults(includeOidcReadiness: false);
        await using var app = builder.Build();
        app.MapControlPlaneTelemetryEndpoints();
        await app.StartAsync();

        try
        {
            string publicAddress = app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!
                .Addresses.Single(address =>
                    new Uri(address).Port != ControlPlaneServiceDefaultsExtensions.ManagementPort);
            using var client = new HttpClient();
            using HttpResponseMessage publicResponse = await client.GetAsync($"{publicAddress}/metrics");
            using HttpResponseMessage managementResponse = await client.GetAsync(
                $"http://127.0.0.1:{ControlPlaneServiceDefaultsExtensions.ManagementPort}/metrics");

            await Assert.That(publicResponse.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            await Assert.That(managementResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    private sealed class MutableResponseHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        internal HttpStatusCode StatusCode { get; set; } = statusCode;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(StatusCode));
    }

    private sealed class MutableOidcDiscoveryHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        internal const string ValidDocument =
            """
            {
              "issuer":"https://identity.test/realms/ISLAMU-Control-Plane-Admin",
              "authorization_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/auth",
              "token_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/token",
              "jwks_uri":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/certs"
            }
            """;
        internal const string HostileIssuerDocument =
            """
            {
              "issuer":"https://identity.attacker.invalid/realms/ISLAMU-Control-Plane-Admin",
              "authorization_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/auth",
              "token_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/token",
              "jwks_uri":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/certs"
            }
            """;
        internal const string OffBoundaryAuthorizationDocument =
            """
            {
              "issuer":"https://identity.test/realms/ISLAMU-Control-Plane-Admin",
              "authorization_endpoint":"https://identity.test/realms/other/protocol/openid-connect/auth",
              "token_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/token",
              "jwks_uri":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/certs"
            }
            """;
        internal const string OffBoundaryTokenDocument =
            """
            {
              "issuer":"https://identity.test/realms/ISLAMU-Control-Plane-Admin",
              "authorization_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/auth",
              "token_endpoint":"https://identity.test/realms/other/protocol/openid-connect/token",
              "jwks_uri":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/certs"
            }
            """;
        internal const string MissingJwksDocument =
            """
            {
              "issuer":"https://identity.test/realms/ISLAMU-Control-Plane-Admin",
              "authorization_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/auth",
              "token_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/token"
            }
            """;
        internal const string OffBoundaryJwksDocument =
            """
            {
              "issuer":"https://identity.test/realms/ISLAMU-Control-Plane-Admin",
              "authorization_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/auth",
              "token_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/token",
              "jwks_uri":"https://identity.attacker.invalid/keys"
            }
            """;
        internal static string OversizedValidDocument => ValidDocument[..^1]
            + ",\"padding\":\""
            + new string('x', 33 * 1024)
            + "\"}";

        internal HttpStatusCode StatusCode { get; set; } = statusCode;
        internal string Document { get; set; } = ValidDocument;
        internal bool UseChunkedContent { get; set; }
        internal string MediaType { get; set; } = "application/json";

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            HttpContent content = UseChunkedContent
                ? new ChunkedJsonContent(Document)
                : new StringContent(Document, System.Text.Encoding.UTF8, MediaType);
            return Task.FromResult(new HttpResponseMessage(StatusCode) { Content = content });
        }
    }

    private sealed class CancellationAwareOidcHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Unreachable after caller cancellation.");
        }
    }

    private sealed class ChunkedJsonContent : HttpContent
    {
        private readonly byte[] _body;

        public ChunkedJsonContent(string body)
        {
            _body = System.Text.Encoding.UTF8.GetBytes(body);
            Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(_body).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }
    }

    private sealed class TestApplicationLifetime : IHostApplicationLifetime, IDisposable
    {
        private readonly CancellationTokenSource _stopping = new();

        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => _stopping.Token;
        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => _stopping.Cancel();
        public void Dispose() => _stopping.Dispose();
    }
}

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

            await Assert.That(initial.Status).IsEqualTo(HealthStatus.Healthy);
            await Assert.That(unavailable.Status).IsEqualTo(HealthStatus.Unhealthy);
            await Assert.That(recovered.Status).IsEqualTo(HealthStatus.Healthy);
            await Assert.That(Directory.EnumerateFiles(sessions, "session-*.ticket")).IsEmpty();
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

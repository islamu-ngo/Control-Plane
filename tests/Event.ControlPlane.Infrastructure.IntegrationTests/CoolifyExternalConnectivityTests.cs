// ABOUTME: Provides an opt-in real external Coolify connectivity proof through production infrastructure.
// ABOUTME: Keeps Coolify externally owned while exercising encrypted connector credentials and validation.

using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Infrastructure;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class CoolifyExternalConnectivityTests
{
    [Test]
    public async Task RealExternalCoolify_ValidatesThroughProtectedConnectorCredential()
    {
        var endpoint = Environment.GetEnvironmentVariable("CONTROL_PLANE_COOLIFY_TEST_ENDPOINT");
        var token = Environment.GetEnvironmentVariable("CONTROL_PLANE_COOLIFY_TEST_TOKEN");
        var team = Environment.GetEnvironmentVariable("CONTROL_PLANE_COOLIFY_TEST_TEAM");
        if (string.IsNullOrWhiteSpace(endpoint)
            || string.IsNullOrWhiteSpace(token)
            || string.IsNullOrWhiteSpace(team))
        {
            Skip.Test(
                "Set CONTROL_PLANE_COOLIFY_TEST_ENDPOINT, CONTROL_PLANE_COOLIFY_TEST_TOKEN, and CONTROL_PLANE_COOLIFY_TEST_TEAM to run the external Coolify probe.");
        }

        var root = Path.Combine(Path.GetTempPath(), $"cp-coolify-real-{Guid.CreateVersion7():N}");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["CredentialProtection:KeyDirectory"] = Path.Combine(root, "keys"),
                    ["CredentialProtection:CredentialDirectory"] = Path.Combine(root, "credentials"),
                    ["ControlPlaneInitialization:DeploymentSecret"] = "coolify-real-probe-deployment-secret",
                    ["EventStack:ApiImageRepository"] = "example/control-plane-api",
                    ["EventStack:BlazorImageRepository"] = "example/control-plane-blazor",
                    ["EventStack:MigrationImageRepository"] = "example/control-plane-migration",
                    ["EventStack:ControlPlanePublicUrl"] = "https://control-plane.example",
                    ["Svix:Endpoint"] = "https://svix.example",
                    ["Svix:AuthToken"] = "coolify-real-probe-svix-token",
                    ["Cerbos:Endpoint"] = "https://cerbos.example",
                    ["Cerbos:PolicyBundleVersion"] = "20260715_1"
                })
                .Build();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControlPlaneInfrastructure(configuration);
            await using ServiceProvider provider = services.BuildServiceProvider();
            var credentialStore = provider.GetRequiredService<IConnectorCredentialStore>();
            var client = provider.GetRequiredService<ICoolifyClient>();
            var reference = await credentialStore.StoreAsync(token!.AsMemory(), CancellationToken.None);

            var result = await client.ValidateConnectionAsync(
                new Uri(endpoint!, UriKind.Absolute),
                team!,
                reference,
                CancellationToken.None);

            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(result.Value!.ProviderVersion).IsNotNullOrWhiteSpace();
            string credentialDirectory = Path.Combine(root, "credentials");
            string ciphertext = string.Concat(
                Directory.GetFiles(credentialDirectory).Select(path =>
                    Encoding.UTF8.GetString(File.ReadAllBytes(path))));
            await Assert.That(ciphertext).DoesNotContain(token!);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}

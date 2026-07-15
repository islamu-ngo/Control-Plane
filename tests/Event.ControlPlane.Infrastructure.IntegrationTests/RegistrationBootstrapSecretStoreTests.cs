// ABOUTME: Verifies restart-safe bootstrap secrets use purpose-isolated encrypted storage.
// ABOUTME: Confirms deterministic reuse, rotation, ciphertext-at-rest, and immediate revocation.

using Event.ControlPlane.Application.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class RegistrationBootstrapSecretStoreTests
{
    [Test]
    public async Task DeploymentStore_InitializesOnceRotatesAndSurvivesRestart()
    {
        const string initial = "initial-deployment-secret-32-bytes";
        const string replacement = "replacement-deployment-secret-32";
        var root = Path.Combine(Path.GetTempPath(), $"control-plane-initialization-{Guid.NewGuid():N}");
        var keys = Path.Combine(root, "keys");
        var credentials = Path.Combine(root, "credentials");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CredentialProtection:KeyDirectory"] = keys,
                ["CredentialProtection:CredentialDirectory"] = credentials,
                ["ControlPlaneInitialization:DeploymentSecret"] = initial,
                ["Svix:Endpoint"] = "https://svix.invalid",
                ["Svix:AuthToken"] = "disposable-svix-token-32-characters"
            })
            .Build();

        try
        {
            await using (var provider = BuildProvider(configuration))
            {
                var store = provider.GetRequiredService<IDeploymentBootstrapSecretStore>();
                var observed = await store.UseAsync(
                    (secret, _) => Task.FromResult(secret.ToString()),
                    CancellationToken.None);
                await Assert.That(observed).IsEqualTo(initial);

                await store.RotateAsync(replacement.AsMemory(), CancellationToken.None);
            }

            await using (var provider = BuildProvider(configuration))
            {
                var store = provider.GetRequiredService<IDeploymentBootstrapSecretStore>();
                var observed = await store.UseAsync(
                    (secret, _) => Task.FromResult(secret.ToString()),
                    CancellationToken.None);
                var file = Directory.GetFiles(credentials, "deployment-bootstrap.credential").Single();
                var ciphertext = await File.ReadAllBytesAsync(file);

                await Assert.That(observed).IsEqualTo(replacement);
                await Assert.That(System.Text.Encoding.UTF8.GetString(ciphertext)).DoesNotContain(initial);
                await Assert.That(System.Text.Encoding.UTF8.GetString(ciphertext)).DoesNotContain(replacement);
            }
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
    public async Task Store_ReusesEncryptedChallengeSecretAndRevokesIt()
    {
        var root = Path.Combine(Path.GetTempPath(), $"control-plane-registration-{Guid.NewGuid():N}");
        var keys = Path.Combine(root, "keys");
        var credentials = Path.Combine(root, "credentials");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["CredentialProtection:KeyDirectory"] = keys,
                    ["CredentialProtection:CredentialDirectory"] = credentials,
                    ["Svix:Endpoint"] = "https://svix.invalid",
                    ["Svix:AuthToken"] = "disposable-svix-token-32-characters"
                })
                .Build();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControlPlaneInfrastructure(configuration);
            await using var provider = services.BuildServiceProvider();
            var store = provider.GetRequiredService<IRegistrationBootstrapSecretStore>();
            var challengeId = Guid.CreateVersion7();

            var first = await store.UseOrCreateAsync(
                challengeId,
                (secret, _) => Task.FromResult(secret.ToString()),
                CancellationToken.None);
            var second = await store.UseOrCreateAsync(
                challengeId,
                (secret, _) => Task.FromResult(secret.ToString()),
                CancellationToken.None);
            var file = Directory.GetFiles(credentials).Single();
            var ciphertext = await File.ReadAllBytesAsync(file);

            await Assert.That(second).IsEqualTo(first);
            await Assert.That(Path.GetFileName(file)).StartsWith("registration-bootstrap-");
            await Assert.That(System.Text.Encoding.UTF8.GetString(ciphertext)).DoesNotContain(first);

            await store.RevokeAsync(challengeId, CancellationToken.None);
            await Assert.That(File.Exists(file)).IsFalse();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static ServiceProvider BuildProvider(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControlPlaneInfrastructure(configuration);
        return services.BuildServiceProvider();
    }
}

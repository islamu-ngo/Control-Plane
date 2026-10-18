// ABOUTME: Verifies restart-safe bootstrap secrets use purpose-isolated encrypted storage.
// ABOUTME: Confirms deterministic reuse, rotation, ciphertext-at-rest, and immediate revocation.

using Event.ControlPlane.Application.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class RegistrationBootstrapSecretStoreTests
{
    [Test]
    public async Task DeploymentStore_FinalExistsRestartRemovesOnlyOwnedInitializationTemps()
    {
        const string initial = "initial-deployment-secret-after-sigkill";
        var root = Path.Combine(Path.GetTempPath(), $"control-plane-initialization-restart-{Guid.NewGuid():N}");
        var keys = Path.Combine(root, "keys");
        var credentials = Path.Combine(root, "credentials");
        var unrelated = Path.Combine(credentials, ".unrelated.credential.tmp");
        var outside = Path.Combine(root, "outside-canary");
        var stale = Path.Combine(
            credentials,
            $".deployment-bootstrap.credential.{Guid.CreateVersion7():N}.tmp");
        var staleLink = Path.Combine(
            credentials,
            $".deployment-bootstrap.credential.{Guid.CreateVersion7():N}.tmp");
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
            Directory.CreateDirectory(credentials);
            await using (var provider = BuildProvider(configuration))
            {
                var store = provider.GetRequiredService<IDeploymentBootstrapSecretStore>();
                var observed = await store.UseAsync(
                    new DeploymentBootstrapCredentialReference(
                        Event.ControlPlane.Domain.Accounts.ControlPlaneInitialization
                            .InitialDeploymentSecretCredentialReference),
                    (secret, _) => Task.FromResult(secret.ToString()),
                    CancellationToken.None);

                await Assert.That(observed).IsEqualTo(initial);
            }

            await File.WriteAllBytesAsync(stale, [1, 2, 3]);
            await File.WriteAllTextAsync(unrelated, "unrelated");
            await File.WriteAllTextAsync(outside, "outside");
            if (!OperatingSystem.IsWindows())
            {
                File.CreateSymbolicLink(staleLink, outside);
            }

            await using var restartedProvider = BuildProvider(configuration);
            var restartedStore = restartedProvider.GetRequiredService<IDeploymentBootstrapSecretStore>();
            var restartedSecret = await restartedStore.UseAsync(
                new DeploymentBootstrapCredentialReference(
                    Event.ControlPlane.Domain.Accounts.ControlPlaneInitialization
                        .InitialDeploymentSecretCredentialReference),
                (secret, _) => Task.FromResult(secret.ToString()),
                CancellationToken.None);

            await Assert.That(restartedSecret).IsEqualTo(initial);
            await Assert.That(Directory.GetFiles(
                credentials,
                ".deployment-bootstrap.credential.*.tmp")).IsEmpty();
            await Assert.That(File.Exists(unrelated)).IsTrue();
            await Assert.That(await File.ReadAllTextAsync(outside)).IsEqualTo("outside");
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
    public async Task DeploymentStore_StagesVersionedReplacementAndSurvivesRestart()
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
        DeploymentBootstrapCredentialReference candidate = default;

        try
        {
            await using (var provider = BuildProvider(configuration))
            {
                var store = provider.GetRequiredService<IDeploymentBootstrapSecretStore>();
                var observed = await store.UseAsync(
                    new DeploymentBootstrapCredentialReference(
                        Event.ControlPlane.Domain.Accounts.ControlPlaneInitialization
                            .InitialDeploymentSecretCredentialReference),
                    (secret, _) => Task.FromResult(secret.ToString()),
                    CancellationToken.None);
                await Assert.That(observed).IsEqualTo(initial);

                candidate = store.ReserveReference();
                await store.StoreAsync(candidate, replacement.AsMemory(), CancellationToken.None);
            }

            await using (var provider = BuildProvider(configuration))
            {
                var store = provider.GetRequiredService<IDeploymentBootstrapSecretStore>();
                var observed = await store.UseAsync(
                    candidate,
                    (secret, _) => Task.FromResult(secret.ToString()),
                    CancellationToken.None);
                var file = Directory.GetFiles(credentials, "deployment-bootstrap-*.credential").Single();
                var ciphertext = await File.ReadAllBytesAsync(file);

                await Assert.That(observed).IsEqualTo(replacement);
                await Assert.That(System.Text.Encoding.UTF8.GetString(ciphertext)).DoesNotContain(initial);
                await Assert.That(System.Text.Encoding.UTF8.GetString(ciphertext)).DoesNotContain(replacement);
                await Assert.That(Directory.GetFiles(credentials, "*.tmp")).IsEmpty();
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
    public async Task ConnectorStore_MaterializesExactReservedReferenceAndDeletesIdempotently()
    {
        const string secret = "connector-secret-canary-never-plaintext";
        var root = Path.Combine(Path.GetTempPath(), $"control-plane-connector-{Guid.NewGuid():N}");
        var credentials = Path.Combine(root, "credentials");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["CredentialProtection:KeyDirectory"] = Path.Combine(root, "keys"),
                    ["CredentialProtection:CredentialDirectory"] = credentials,
                    ["Svix:Endpoint"] = "https://svix.invalid",
                    ["Svix:AuthToken"] = "disposable-svix-token-32-characters"
                })
                .Build();
            await using var provider = BuildProvider(configuration);
            var store = provider.GetRequiredService<IConnectorCredentialStore>();
            var reference = store.ReserveReference();

            await store.StoreAsync(reference, secret.AsMemory(), CancellationToken.None);
            var observed = await store.UseAsync(
                reference,
                (credential, _) => Task.FromResult(credential.ToString()),
                CancellationToken.None);
            var file = Directory.GetFiles(credentials, "connector-*.credential").Single();
            var payload = await File.ReadAllBytesAsync(file);

            await Assert.That(observed).IsEqualTo(secret);
            await Assert.That(System.Text.Encoding.UTF8.GetString(payload)).DoesNotContain(secret);
            await store.RevokeAsync(reference, CancellationToken.None);
            await store.RevokeAsync(reference, CancellationToken.None);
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

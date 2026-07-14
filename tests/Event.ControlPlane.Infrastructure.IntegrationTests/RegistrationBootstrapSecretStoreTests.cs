// ABOUTME: Verifies restart-safe registration bootstrap secrets use a purpose-isolated encrypted store.
// ABOUTME: Confirms deterministic challenge reuse, ciphertext-at-rest, and immediate revocation.

using Event.ControlPlane.Application.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class RegistrationBootstrapSecretStoreTests
{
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
                    ["CredentialProtection:CredentialDirectory"] = credentials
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
}

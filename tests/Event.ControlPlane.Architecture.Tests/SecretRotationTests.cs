// ABOUTME: Locks the provider-specific mandatory credential rotation contract and protected-store behavior.
// ABOUTME: Prevents indefinite overlap, plaintext persistence, generic rotators, and unrecoverable replacement order.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class SecretRotationTests
{
    [Test]
    public async Task MandatoryCredentials_HaveProviderSpecificRecoverableRotationWithoutPlaintext()
    {
        string root = RepositoryRoot();
        string runbook = await File.ReadAllTextAsync(Path.Combine(root, "docs", "SECRET_ROTATION.md"));
        string svixStore = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.Infrastructure",
            "Webhooks",
            "ProtectedSvixAuthTokenStore.cs"));
        string coolifyRotation = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.Application",
            "Features",
            "InfrastructureConnections",
            "CreateAndRotateCoolifyConnectionHandlers.cs"));
        string keycloakProvisioner = await File.ReadAllTextAsync(Path.Combine(
            root,
            "docker",
            "keycloak",
            "provision-control-plane-client.sh"));

        foreach (string required in new[]
        {
            "PostgreSQL",
            "Keycloak administrator",
            "Keycloak browser client",
            "Keycloak partner automation client",
            "Svix API token",
            "Coolify connector token",
            "first-owner deployment secret",
            "Cerbos has no application credential",
            "verify before revocation",
            "known recoverable state",
            "old credential"
        })
        {
            await Assert.That(runbook).Contains(required);
        }

        foreach (string forbidden in new[]
        {
            "generic credential rotator",
            "plaintext secret file",
            "disable verification",
            "provider fallback",
            "keep both credentials permanently",
            "log the secret"
        })
        {
            await Assert.That(runbook).DoesNotContain(forbidden);
        }

        await Assert.That(svixStore).Contains("FixedTimeEquals");
        await Assert.That(svixStore).Contains("File.Move(temporaryPath, Path, overwrite: true)");
        await Assert.That(svixStore).Contains("CryptographicOperations.ZeroMemory");
        await Assert.That(coolifyRotation).Contains("ValidateConnectionAsync");
        await Assert.That(coolifyRotation.IndexOf("ValidateConnectionAsync", StringComparison.Ordinal))
            .IsLessThan(coolifyRotation.IndexOf("ReplaceCredentialReference", StringComparison.Ordinal));
        await Assert.That(coolifyRotation.IndexOf("ReplaceCredentialReference", StringComparison.Ordinal))
            .IsLessThan(coolifyRotation.IndexOf(
                "QueueDeleteInCurrentTransactionAsync",
                StringComparison.Ordinal));
        await Assert.That(coolifyRotation).Contains("CredentialFileKind.Connector");
        await Assert.That(coolifyRotation).DoesNotContain("credentialStore.RevokeAsync");
        await Assert.That(keycloakProvisioner).Contains("write_secret_patch");
        await Assert.That(keycloakProvisioner).Contains(": > \"$TEMP_DIRECTORY/bff-secret.json\"");
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Repository root was not found.");
    }
}

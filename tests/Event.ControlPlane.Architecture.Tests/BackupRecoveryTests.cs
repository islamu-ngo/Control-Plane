// ABOUTME: Guards the coordinated Control Plane recovery-set contract, not proof of a restore.
// ABOUTME: Requires complete integrity-checked artifacts and rejects partial or falsely claimed provider backups.

using System.Text.Json;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class BackupRecoveryTests
{
    [Test]
    public async Task RecoveryContract_RequiresCompleteCoordinatedArtifacts()
    {
        string root = FindRepositoryRoot();
        string contractPath = Path.Combine(root, "deploy/backup/control-plane-recovery-set.json");

        await Assert.That(File.Exists(contractPath)).IsTrue();

        using JsonDocument document = JsonDocument.Parse(await File.ReadAllTextAsync(contractPath));
        JsonElement contract = document.RootElement;
        await Assert.That(contract.GetProperty("schemaVersion").GetInt32()).IsEqualTo(1);
        await Assert.That(contract.GetProperty("contract").GetString()).IsEqualTo("mandatory-v1");
        string[] required = contract.GetProperty("requiredArtifacts")
            .EnumerateArray().Select(item => item.GetString()!).ToArray();
        await Assert.That(required).IsEquivalentTo([
            "control-plane.dump",
            "api-data-protection-keys.tgz",
            "api-credentials.tgz",
            "bff-data-protection-keys.tgz",
            "bff-sessions.tgz",
            "images.txt",
            "migrations.txt",
            "recovery-contract.json",
            "cerbos-policy-bundle.tgz",
            "cerbos-bundle-version.txt",
            "topology-contract.json",
            "provider-recovery-evidence.txt",
            "SHA256SUMS"
        ]);
        string[] excluded = contract.GetProperty("excludedArtifacts")
            .EnumerateArray().Select(item => item.GetString()!).ToArray();
        await Assert.That(excluded).Contains("plaintext-secrets");
        await Assert.That(excluded).Contains("external-provider-logs");
        await Assert.That(excluded).Contains("external-provider-databases");

        await Assert.That(contract.GetProperty("restoreOrder").EnumerateArray().Select(item => item.GetString()!).ToArray())
            .IsEquivalentTo(["integrity", "postgresql", "api-data-protection-and-credentials", "bff-data-protection-and-sessions",
                "migrations-and-provider-convergence", "api-and-workers", "blazor", "disposable-behavioral-drill"]);
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException("Repository root was not found.");
    }
}

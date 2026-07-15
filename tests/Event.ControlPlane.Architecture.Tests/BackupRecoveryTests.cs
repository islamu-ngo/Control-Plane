// ABOUTME: Guards the coordinated Control Plane recovery-set contract and disposable recovery drill.
// ABOUTME: Requires complete integrity-checked artifacts and rejects partial or falsely claimed provider backups.

using System.Diagnostics;
using System.Text.Json;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class BackupRecoveryTests
{
    [Test]
    public async Task RecoverySet_IsCompleteBeforeMutationAndRunsTheRealProviderDrill()
    {
        string root = FindRepositoryRoot();
        string contractPath = Path.Combine(root, "deploy/backup/control-plane-recovery-set.json");
        string validatorPath = Path.Combine(root, "scripts/validate-control-plane-recovery-set.sh");
        string drillPath = Path.Combine(root, "scripts/run-control-plane-recovery-drill.sh");

        await Assert.That(File.Exists(contractPath)).IsTrue();
        await Assert.That(File.Exists(validatorPath)).IsTrue();
        await Assert.That(File.Exists(drillPath)).IsTrue();

        using JsonDocument document = JsonDocument.Parse(await File.ReadAllTextAsync(contractPath));
        JsonElement contract = document.RootElement;
        await Assert.That(contract.GetProperty("schemaVersion").GetInt32()).IsEqualTo(1);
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

        string validator = await File.ReadAllTextAsync(validatorPath);
        await Assert.That(validator).Contains("sha256sum --check");
        await Assert.That(validator).Contains("Partial recovery set refused");
        await Assert.That(validator).Contains("BUNDLE_VERSION");
        await Assert.That(validator).DoesNotContain("docker compose");

        string drill = await File.ReadAllTextAsync(drillPath);
        await Assert.That(drill).Contains("validate-control-plane-recovery-set.sh");
        await Assert.That(drill).Contains("Event.ControlPlane.PlatformDependencies.IntegrationTests.csproj");
        await Assert.That(drill).Contains("--configuration Release");

        string providerTest = await File.ReadAllTextAsync(Path.Combine(
            root,
            "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/KeycloakSecurityContractTests.cs"));
        await Assert.That(providerTest).Contains("RealCerbosAuthorizationAssertions.AssertAsync");
        await Assert.That(providerTest).Contains("RealSvixAssertions.AssertAsync");
        await Assert.That(providerTest).Contains("AssertBootstrapOwnerAsync");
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

// ABOUTME: Guards the consolidated mandatory dependency operations handoff and provider ownership contract.
// ABOUTME: Requires one provider per capability, executable evidence links, and no selector or fallback guidance.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class MandatoryStackDocumentationTests
{
    [Test]
    public async Task MandatoryStack_HasOneDiscoverableProviderPerCapabilityAndNoFallback()
    {
        string root = FindRepositoryRoot();
        string guidePath = Path.Combine(root, "docs/MANDATORY_STACK_OPERATIONS.md");
        await Assert.That(File.Exists(guidePath)).IsTrue();

        string guide = await File.ReadAllTextAsync(guidePath);
        foreach (string required in new[]
        {
            "PostgreSQL", "Keycloak", "Cerbos", "Svix", "Coolify",
            "one provider per capability", "public Event applications remain independent",
            "control-plane-topologies.json", "mandatory-dependencies.json",
            "mandatory-failure-matrix.json", "control-plane-recovery-set.json",
            "check-mandatory-dependency-versions.sh", "check-mandatory-failure-matrix.sh",
            "run-control-plane-recovery-drill.sh", "SECRET_ROTATION.md",
            "PRODUCTION_OPERATIONS.md", "authorization_service_unavailable",
            "expectedPolicyBundleVersion", "loadedPolicyBundleVersion"
        })
        {
            await Assert.That(guide).Contains(required);
        }

        string normalized = guide.ToLowerInvariant();
        foreach (string forbidden in new[]
        {
            "provider selector", "provider fallback", "local auth mode",
            "disable cerbos", "serve cached allows", "alternate webhook sender",
            "public management port"
        })
        {
            await Assert.That(normalized).DoesNotContain(forbidden);
        }

        string readme = await File.ReadAllTextAsync(Path.Combine(root, "README.md"));
        await Assert.That(readme).Contains("docs/MANDATORY_STACK_OPERATIONS.md");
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

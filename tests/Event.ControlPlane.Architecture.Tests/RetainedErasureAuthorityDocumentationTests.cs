// ABOUTME: Guards the optional retained-erasure authority operator and recovery boundary.
// ABOUTME: Rejects secret activation, false restore assurance, and Control Plane recovery-set ownership.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class RetainedErasureAuthorityDocumentationTests
{
    [Test]
    public async Task ManagedEventRetainedAuthority_IsOptionalSecretSafeAndOutsideControlPlaneRecovery()
    {
        string root = FindRepositoryRoot();
        string architecture = await ReadAsync(root, "docs/ARCHITECTURE.md");
        string operations = await ReadAsync(root, "docs/OPERATIONS.md");
        string production = await ReadAsync(root, "docs/PRODUCTION_OPERATIONS.md");
        string security = await ReadAsync(root, "docs/SECURITY.md");
        string compatibility = await ReadAsync(root, "docs/VERSION_COMPATIBILITY.md");

        foreach (string required in new[]
        {
            "exactly two modes: `ApplicationDatabase` (the default) and explicit `RetainedAuthority`",
            "location-privacy-authority-postgres",
            "location-privacy-authority-postgres-data",
            "cannot prevent physical-location PII from reappearing",
            "independently retained and restored",
            "pre-traffic replay succeeds",
            "not a component of the Control Plane recovery set"
        })
        {
            await Assert.That(architecture).Contains(required);
        }

        foreach (string required in new[]
        {
            "Secret presence never selects retained mode",
            "There is no automatic fallback, automatic downgrade, or hot switch",
            "keep the authority database and its backups",
            "loses independent replay protection for future erasures and restores"
        })
        {
            await Assert.That(operations + production).Contains(required);
        }

        foreach (string required in new[]
        {
            "opaque secret reference",
            "transient deployment environment",
            "LocationPrivacy__ErasureDurability__Mode",
            "ConnectionStrings__LocationPrivacyAuthority",
            "Event migration service and API",
            "Event UI, public responses, health details, logs, audits, or evidence"
        })
        {
            await Assert.That(security).Contains(required);
        }

        await Assert.That(compatibility).Contains("Provisioning and redeploy are unavailable");
        await Assert.That(compatibility).Contains("source/schema/immutable-image/migration-lineage");
        await Assert.That(compatibility)
            .Contains("Current `RetainedAuthority` manifest assumptions still require alignment");

        string recoverySet = await ReadAsync(root, "deploy/backup/control-plane-recovery-set.json");
        string topologies = await ReadAsync(root, "deploy/coolify/control-plane-topologies.json");
        string versions = await ReadAsync(root, "deploy/versions/mandatory-dependencies.json");
        foreach (string contract in new[] { recoverySet, topologies, versions })
        {
            await Assert.That(contract).DoesNotContain("LocationPrivacyAuthority");
            await Assert.That(contract).DoesNotContain("location-privacy-authority");
        }

        string normalized = (architecture + operations + production + security + compatibility)
            .ToLowerInvariant();
        foreach (string forbidden in new[]
        {
            "applicationdatabase is disabled",
            "default-disabled",
            "historical backups are erased",
            "secret presence activates retained mode",
            "authority database is part of the control plane recovery set",
            "every event release supports retainedauthority"
        })
        {
            await Assert.That(normalized).DoesNotContain(forbidden);
        }
    }

    private static Task<string> ReadAsync(string root, string relativePath) =>
        File.ReadAllTextAsync(Path.Combine(root, relativePath));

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

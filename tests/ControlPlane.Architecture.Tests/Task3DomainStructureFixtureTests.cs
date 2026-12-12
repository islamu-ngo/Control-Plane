// ABOUTME: Verifies Task 3 Domain files own at most one substantial top-level type.
// ABOUTME: Exercises the focused-file predicate against an isolated invalid multi-primary fixture.

using System.Text.RegularExpressions;

namespace ControlPlane.Architecture.Tests;

public sealed class Task3DomainStructureFixtureTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static readonly string[] FocusedFiles =
    [
        "src/ControlPlane.Domain/Evidence/AuditEntry.cs",
        "src/ControlPlane.Domain/Evidence/CommercialAttributionEntry.cs",
        "src/ControlPlane.Domain/Messaging/IdempotencyRecord.cs",
        "src/ControlPlane.Domain/Messaging/OutboxMessage.cs",
        "src/ControlPlane.Domain/Observability/BackupSnapshot.cs",
        "src/ControlPlane.Domain/Observability/Incident.cs",
        "src/ControlPlane.Domain/Observability/IncidentTimelineEntry.cs",
        "src/ControlPlane.Domain/Observability/InstanceSnapshot.cs",
        "src/ControlPlane.Domain/Observability/ProviderReconciliationDriftCode.cs",
        "src/ControlPlane.Domain/Observability/ProviderReconciliationEvidenceCodes.cs",
        "src/ControlPlane.Domain/Observability/ProviderReconciliationSnapshot.cs",
        "src/ControlPlane.Domain/Onboarding/ClientOnboardingOrder.cs",
        "src/ControlPlane.Domain/Onboarding/ClientOnboardingOrderEvent.cs",
        "src/ControlPlane.Domain/Onboarding/CustomerProvisioningProfileCanonicalizer.cs",
        "src/ControlPlane.Domain/Onboarding/CustomerProvisioningSecretReferences.cs",
        "src/ControlPlane.Domain/Onboarding/CustomerProvisioningStorageMode.cs",
        "src/ControlPlane.Domain/Onboarding/EventAuthorizationMode.cs",
        "src/ControlPlane.Domain/Onboarding/EventModulePolicy.cs",
        "src/ControlPlane.Domain/Onboarding/EventTenantInitialSetting.cs",
        "src/ControlPlane.Domain/Onboarding/EventTenantProvisioningDefaults.cs",
        "src/ControlPlane.Domain/Onboarding/EventTenantQuotaPolicy.cs",
        "src/ControlPlane.Domain/Onboarding/ManagedTenantBinding.cs",
        "src/ControlPlane.Domain/Operations/OperationAttempt.cs",
        "src/ControlPlane.Domain/Operations/ProvisioningOperation.cs",
        "src/ControlPlane.Domain/Operations/ProvisioningOperationSteps.cs",
        "src/ControlPlane.Domain/Registration/MachineCredentialMetadata.cs",
        "src/ControlPlane.Domain/Registration/RegistrationChallenge.cs"
    ];

    private static readonly string[] RetiredBroadFiles =
    [
        "src/ControlPlane.Domain/Evidence/Evidence.cs",
        "src/ControlPlane.Domain/Messaging/Messaging.cs",
        "src/ControlPlane.Domain/Observability/Observability.cs",
        "src/ControlPlane.Domain/Onboarding/ClientOnboarding.cs",
        "src/ControlPlane.Domain/Onboarding/CustomerProvisioningPolicy.cs",
        "src/ControlPlane.Domain/Registration/Registration.cs"
    ];

    [Test]
    public async Task Task3DomainFiles_HaveAtMostOneSubstantialTypeAndRetireBroadFiles()
    {
        foreach (var relativePath in FocusedFiles)
        {
            var path = Path.Combine(RepositoryRoot, relativePath);
            await Assert.That(File.Exists(path)).IsTrue();
            await Assert.That(IsFocusedSource(File.ReadAllText(path))).IsTrue();
        }

        foreach (var relativePath in RetiredBroadFiles)
        {
            await Assert.That(File.Exists(Path.Combine(RepositoryRoot, relativePath))).IsFalse();
        }
    }

    [Test]
    public async Task InvalidMultiPrimaryDomainFixture_IsRejected()
    {
        var fixture = Path.Combine(
            RepositoryRoot,
            "tests/ControlPlane.Architecture.Tests/Fixtures/task-3-domain-multi-primary.invalid.txt");

        await Assert.That(File.Exists(fixture)).IsTrue();
        await Assert.That(IsFocusedSource(File.ReadAllText(fixture))).IsFalse();
    }

    private static bool IsFocusedSource(string source) =>
        SubstantialTopLevelTypePattern().Matches(source).Count <= 1;

    private static Regex SubstantialTopLevelTypePattern() =>
        new(
            @"^(?:(?:public|internal|file|private|protected|sealed|abstract|static|partial|readonly|ref|unsafe)\s+)*(?:class|record(?:\s+(?:class|struct))?|struct|interface)\s+[A-Za-z_]",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate ControlPlane.slnx.");
    }
}

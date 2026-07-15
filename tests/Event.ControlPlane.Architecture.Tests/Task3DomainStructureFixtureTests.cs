// ABOUTME: Verifies Task 3 Domain files own at most one substantial top-level type.
// ABOUTME: Exercises the focused-file predicate against an isolated invalid multi-primary fixture.

using System.Text.RegularExpressions;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class Task3DomainStructureFixtureTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static readonly string[] FocusedFiles =
    [
        "src/Event.ControlPlane.Domain/Evidence/AuditEntry.cs",
        "src/Event.ControlPlane.Domain/Evidence/CommercialAttributionEntry.cs",
        "src/Event.ControlPlane.Domain/Messaging/IdempotencyRecord.cs",
        "src/Event.ControlPlane.Domain/Messaging/OutboxMessage.cs",
        "src/Event.ControlPlane.Domain/Observability/BackupSnapshot.cs",
        "src/Event.ControlPlane.Domain/Observability/Incident.cs",
        "src/Event.ControlPlane.Domain/Observability/IncidentTimelineEntry.cs",
        "src/Event.ControlPlane.Domain/Observability/InstanceSnapshot.cs",
        "src/Event.ControlPlane.Domain/Observability/ProviderReconciliationDriftCode.cs",
        "src/Event.ControlPlane.Domain/Observability/ProviderReconciliationEvidenceCodes.cs",
        "src/Event.ControlPlane.Domain/Observability/ProviderReconciliationSnapshot.cs",
        "src/Event.ControlPlane.Domain/Onboarding/ClientOnboardingOrder.cs",
        "src/Event.ControlPlane.Domain/Onboarding/ClientOnboardingOrderEvent.cs",
        "src/Event.ControlPlane.Domain/Onboarding/CustomerProvisioningProfileCanonicalizer.cs",
        "src/Event.ControlPlane.Domain/Onboarding/CustomerProvisioningSecretReferences.cs",
        "src/Event.ControlPlane.Domain/Onboarding/CustomerProvisioningStorageMode.cs",
        "src/Event.ControlPlane.Domain/Onboarding/EventAuthorizationMode.cs",
        "src/Event.ControlPlane.Domain/Onboarding/EventModulePolicy.cs",
        "src/Event.ControlPlane.Domain/Onboarding/EventTenantInitialSetting.cs",
        "src/Event.ControlPlane.Domain/Onboarding/EventTenantProvisioningDefaults.cs",
        "src/Event.ControlPlane.Domain/Onboarding/EventTenantQuotaPolicy.cs",
        "src/Event.ControlPlane.Domain/Onboarding/ManagedTenantBinding.cs",
        "src/Event.ControlPlane.Domain/Operations/OperationAttempt.cs",
        "src/Event.ControlPlane.Domain/Operations/ProvisioningOperation.cs",
        "src/Event.ControlPlane.Domain/Operations/ProvisioningOperationSteps.cs",
        "src/Event.ControlPlane.Domain/Registration/MachineCredentialMetadata.cs",
        "src/Event.ControlPlane.Domain/Registration/RegistrationChallenge.cs"
    ];

    private static readonly string[] RetiredBroadFiles =
    [
        "src/Event.ControlPlane.Domain/Evidence/Evidence.cs",
        "src/Event.ControlPlane.Domain/Messaging/Messaging.cs",
        "src/Event.ControlPlane.Domain/Observability/Observability.cs",
        "src/Event.ControlPlane.Domain/Onboarding/ClientOnboarding.cs",
        "src/Event.ControlPlane.Domain/Onboarding/CustomerProvisioningPolicy.cs",
        "src/Event.ControlPlane.Domain/Registration/Registration.cs"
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
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/task-3-domain-multi-primary.invalid.txt");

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
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }
}

// ABOUTME: Guards mandatory dependency health, worker admission, and private telemetry semantics.
// ABOUTME: Prevents public metrics, provider fallback, and high-cardinality operational labels.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class CrossStackHealthConfigurationTests
{
    [Test]
    public async Task ProcessHealth_IsRegisteredOnlyForDependenciesOwnedByEachHost()
    {
        string root = FindRepositoryRoot();
        string migrationProgram = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.MigrationService",
            "Program.cs"));
        string blazorProgram = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.Blazor",
            "Program.cs"));

        await Assert.That(migrationProgram)
            .Contains("AddControlPlaneServiceDefaults(includeOidcReadiness: false)");
        await Assert.That(blazorProgram).Contains("AddCheck<ControlPlaneApiHealthCheck>");
        await Assert.That(blazorProgram).Contains("AddCheck<ProtectedTicketStoreHealthCheck>");
        await Assert.That(blazorProgram).Contains("AddCheck<HostStoppingHealthCheck>");
    }

    [Test]
    public async Task MandatoryHealth_IsFailClosedDegradedAndPrivatelyObservable()
    {
        string root = FindRepositoryRoot();
        string apiProgram = await File.ReadAllTextAsync(
            Path.Combine(root, "src", "Event.ControlPlane.API", "Program.cs"));
        string health = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.API",
            "Health",
            "ControlPlaneOperationalHealth.cs"));
        string svixHealth = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.API",
            "Health",
            "SvixHealthCheck.cs"));
        string webhookWorker = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.API",
            "Webhooks",
            "OutboundWebhookPublicationWorker.cs"));
        string operationWorker = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.API",
            "Operations",
            "ProvisioningOperationRunner.cs"));
        string cleanupWorker = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.API",
            "ManagedInstances",
            "RegistrationChallengeCleanupWorker.cs"));
        string credentialCleanupWorker = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.API",
            "Security",
            "CredentialFileIntentWorker.cs"));
        string defaults = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.ServiceDefaults",
            "ControlPlaneServiceDefaultsExtensions.cs"));
        string telemetry = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src",
            "Event.ControlPlane.Application",
            "Observability",
            "ControlPlaneTelemetry.cs"));

        await Assert.That(apiProgram).Contains("AddCheck<SvixHealthCheck>");
        await Assert.That(apiProgram).Contains("failureStatus: HealthStatus.Degraded");
        await Assert.That(health).Contains("svix-publication");
        await Assert.That(health).Contains("entry.Status == HealthStatus.Healthy");
        await Assert.That(svixHealth).Contains("durable events remain queued");
        await Assert.That(webhookWorker).Contains("readinessGate.CanClaimAsync");
        await Assert.That(credentialCleanupWorker).Contains("readinessGate.CanClaimAsync");
        await Assert.That(health).Contains("CredentialFileCleanup");
        await Assert.That(telemetry).Contains("credential_file_intents");
        await Assert.That(defaults).Contains("LocalPort == ManagementPort");
        await Assert.That(defaults).Contains("Results.NotFound()");
        await Assert.That(telemetry).DoesNotContain("partner.id");
        await Assert.That(telemetry).DoesNotContain("customer.id");
        await Assert.That(telemetry).DoesNotContain("event.id");
        await Assert.That(telemetry).DoesNotContain("operation.id");
        await Assert.That(operationWorker).DoesNotContain("LogError(exception");
        await Assert.That(cleanupWorker).DoesNotContain("LogError(exception");
        await Assert.That(credentialCleanupWorker).DoesNotContain("LogError(exception");
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Repository root was not found.");
    }
}

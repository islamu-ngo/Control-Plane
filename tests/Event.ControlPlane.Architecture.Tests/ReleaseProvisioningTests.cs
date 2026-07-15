// ABOUTME: Guards additive one-shot provisioning and dependency-blocking release order.
// ABOUTME: Requires Keycloak, Cerbos, migrations, and Svix application convergence before API startup.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class ReleaseProvisioningTests
{
    [Test]
    public async Task MandatoryProvisioning_IsConvergentSecretSafeAndBlocksDependents()
    {
        string root = FindRepositoryRoot();
        string keycloak = await File.ReadAllTextAsync(
            Path.Combine(root, "docker", "keycloak", "provision-control-plane-client.sh"));
        string registration = await File.ReadAllTextAsync(
            Path.Combine(root, "src", "Event.ControlPlane.Infrastructure", "InfrastructureServicesRegistration.cs"));
        string migration = await File.ReadAllTextAsync(
            Path.Combine(root, "src", "Event.ControlPlane.MigrationService", "DatabaseMigrationWorker.cs"));
        string appHost = await File.ReadAllTextAsync(
            Path.Combine(root, "src", "Event.ControlPlane.AppHost", "Program.cs"));
        string compose = await File.ReadAllTextAsync(Path.Combine(root, "compose.production.yaml"));

        await Assert.That(keycloak).Contains("ensure_realm_role");
        await Assert.That(keycloak).Contains("ensure_api_client");
        await Assert.That(keycloak).DoesNotContain("delete realms");
        await Assert.That(keycloak).DoesNotContain("import");
        await Assert.That(registration).Contains("AddControlPlaneSvixPublisher");
        await Assert.That(migration).Contains("EnsureApplicationAsync");
        await Assert.That(migration).Contains("PartnerWebhookApplications");
        await Assert.That(migration).DoesNotContain("AuthToken");
        await Assert.That(appHost).Contains("WaitForCompletion(migrationService)");
        await Assert.That(appHost).Contains("Svix__AuthToken");
        await Assert.That(compose).Contains("Svix__AuthToken: ${SVIX_AUTH_TOKEN:?set SVIX_AUTH_TOKEN}");
        await Assert.That(compose).Contains("control-plane-migrationservice:\n        condition: service_completed_successfully");
        await Assert.That(compose).Contains("cerbos-policy-validation:\n        condition: service_completed_successfully");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
    }
}

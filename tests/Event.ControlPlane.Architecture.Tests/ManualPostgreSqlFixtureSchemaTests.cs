// ABOUTME: Keeps hand-maintained PostgreSQL test schemas aligned with the current EF initialization model.
// ABOUTME: Prevents provider and recovery tests from failing before their intended security assertions run.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class ManualPostgreSqlFixtureSchemaTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private const string RecoveryFixturePath =
        "tests/Event.ControlPlane.Persistence.IntegrationTests/LastOwnerRecoveryPostgreSqlTests.cs";

    [Test]
    public async Task InitializationTablesIncludeTheDeploymentSecretCredentialContract()
    {
        string source = File.ReadAllText(Path.Combine(RepositoryRoot, RecoveryFixturePath));

        await Assert.That(source)
            .Contains("deployment_secret_credential_reference varchar(500) NOT NULL");
        await Assert.That(source)
            .Contains("ck_control_plane_initialization_deployment_secret_reference");
        await Assert.That(source)
            .Contains("^deployment-bootstrap:[0-9a-f]{{32}}$");
    }

    [Test]
    public async Task LastOwnerRecoveryAuditAllowsSystemRowsWithoutPartnerAttribution()
    {
        string source = File.ReadAllText(Path.Combine(
            RepositoryRoot,
            RecoveryFixturePath));

        await Assert.That(source).Contains("partner_account_id uuid NULL");
        await Assert.That(source).DoesNotContain("partner_account_id uuid NOT NULL");
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException("Unable to locate the Event Control Plane repository root.");
    }
}

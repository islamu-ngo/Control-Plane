// ABOUTME: Verifies PostgreSQL persistence metadata for operator identity and one-time initialization.
// ABOUTME: Locks typed roles, bootstrap proof hashes, singleton constraints, and migration presence.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class OperatorPersistenceModelTests
{
    [Test]
    public async Task Model_MapsOperatorAggregateAndSingletonConstraints()
    {
        await using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var account = model.FindEntityType(typeof(OperatorAccount))!;
        var assignment = model.FindEntityType(typeof(OperatorRoleAssignment))!;
        var initialization = model.FindEntityType(typeof(ControlPlaneInitialization))!;
        var proof = model.FindEntityType(typeof(BootstrapProof))!;

        await Assert.That(account.GetTableName()).IsEqualTo("operator_accounts");
        await Assert.That(account.FindProperty(nameof(OperatorAccount.KeycloakSubject))!.GetMaxLength())
            .IsEqualTo(200);
        await Assert.That(account.GetIndexes().Single(index => index.IsUnique).Properties
                .Select(property => property.Name))
            .IsEquivalentTo([nameof(OperatorAccount.KeycloakSubject)]);
        await Assert.That(account.FindProperty("xmin")!.IsConcurrencyToken).IsTrue();

        await Assert.That(assignment.GetTableName()).IsEqualTo("operator_role_assignments");
        await Assert.That(assignment.FindPrimaryKey()!.Properties.Select(property => property.Name))
            .IsEquivalentTo(
                [nameof(OperatorRoleAssignment.OperatorAccountId), nameof(OperatorRoleAssignment.Role)]);
        await Assert.That(assignment.GetForeignKeys().Single().DeleteBehavior)
            .IsEqualTo(DeleteBehavior.Cascade);

        await Assert.That(initialization.GetTableName()).IsEqualTo("control_plane_initialization");
        await Assert.That(initialization.FindProperty("xmin")!.IsConcurrencyToken).IsTrue();
        await Assert.That(initialization.GetCheckConstraints().Select(constraint => constraint.Name!))
            .IsEquivalentTo(
                [
                    "ck_control_plane_initialization_singleton",
                    "ck_control_plane_initialization_revision",
                    "ck_control_plane_initialization_closed_state",
                    "ck_control_plane_initialization_deployment_secret_reference"
                ]);
        var initializationSeed = initialization.GetSeedData().Single();
        await Assert.That(initializationSeed[nameof(ControlPlaneInitialization.Id)])
            .IsEqualTo(ControlPlaneInitialization.SingletonId);
        await Assert.That(initializationSeed[
                nameof(ControlPlaneInitialization.DeploymentSecretCredentialReference)])
            .IsEqualTo(ControlPlaneInitialization.InitialDeploymentSecretCredentialReference);

        await Assert.That(proof.GetTableName()).IsEqualTo("bootstrap_proofs");
        await Assert.That(proof.FindPrimaryKey()!.Properties.Select(property => property.Name))
            .IsEquivalentTo(["_proofHash"]);
        await Assert.That(proof.FindProperty("_proofHash")!.GetMaxLength())
            .IsEqualTo(BootstrapProof.ProofHashLength);
        await Assert.That(proof.FindProperty(nameof(BootstrapProof.Subject))!.GetMaxLength())
            .IsEqualTo(200);
    }

    [Test]
    public async Task Model_ContainsFocusedOperatorPersistenceMigration()
    {
        await using var context = CreateContext();

        await Assert.That(context.Database.GetMigrations())
            .Contains(migration => migration.EndsWith("_AddBootstrapProofs", StringComparison.Ordinal));
    }

    private static ControlPlaneDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseNpgsql("Host=localhost;Database=control_plane_model_tests")
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ControlPlaneDbContext(options);
    }
}

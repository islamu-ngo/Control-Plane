// ABOUTME: Locks the relational columns required to persist managed Event erasure-durability intent.
// ABOUTME: Keeps the generated migration lane explicit while proving the runtime EF model owns both values.

using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class RetainedErasureAuthorityPersistenceContractTests
{
    private const string PreviousMigration = "20260719190507_AddWebhookPublicationBusinessCorrelation";
    private const string MigrationName = "AddRetainedErasureAuthorityDeploymentIntent";
    private const string ErasureDurabilityConstraint =
        "(desired_location_privacy_erasure_durability_mode = 'ApplicationDatabase' AND desired_location_privacy_authority_secret_ref IS NULL) OR (desired_location_privacy_erasure_durability_mode = 'RetainedAuthority' AND desired_location_privacy_authority_secret_ref IS NOT NULL)";

    [Test]
    public async Task RuntimeModel_MapsModeAndOpaqueAuthorityReferenceToDeploymentColumns()
    {
        await using var context = new ControlPlaneDbContext(
            new DbContextOptionsBuilder<ControlPlaneDbContext>()
                .UseNpgsql("Host=127.0.0.1;Database=unused;Username=unused;Password=unused")
                .Options);
        var specification = context.Model.FindEntityType(typeof(EventDeploymentSpecification))!;
        var secrets = context.Model.FindEntityType(typeof(EventSecretReferences))!;

        var durabilityMode = specification.FindProperty(
            nameof(EventDeploymentSpecification.LocationPrivacyErasureDurabilityMode))!;
        await Assert.That(durabilityMode.GetColumnName())
            .IsEqualTo("desired_location_privacy_erasure_durability_mode");
        await Assert.That(durabilityMode.GetMaxLength()).IsEqualTo(30);
        await Assert.That(durabilityMode.IsNullable).IsFalse();
        await Assert.That(durabilityMode.GetDefaultValue())
            .IsEqualTo(LocationPrivacyErasureDurabilityMode.ApplicationDatabase);
        var authorityReference = secrets.FindProperty(
            nameof(EventSecretReferences.LocationPrivacyAuthority))!;
        await Assert.That(authorityReference.GetColumnName())
            .IsEqualTo("desired_location_privacy_authority_secret_ref");
        await Assert.That(authorityReference.GetMaxLength()).IsEqualTo(500);
        await Assert.That(authorityReference.IsNullable).IsTrue();

        var constraint = context.GetService<IDesignTimeModel>().Model
            .FindEntityType(typeof(EventDeployment))!
            .GetCheckConstraints()
            .Single(value => value.Name == "ck_event_deployments_erasure_durability");
        await Assert.That(constraint.Sql).IsEqualTo(ErasureDurabilityConstraint);
    }

    [Test]
    public async Task LatestMigration_BackfillsAndConstrainsIntentBeforeGuardingDowngrade()
    {
        await using var context = new ControlPlaneDbContext(
            new DbContextOptionsBuilder<ControlPlaneDbContext>()
                .UseNpgsql("Host=127.0.0.1;Database=unused;Username=unused;Password=unused")
                .Options);
        var migrations = context.Database.GetMigrations().ToArray();
        var latestMigration = migrations[^1];
        await Assert.That(latestMigration).EndsWith($"_{MigrationName}");

        var migrator = context.GetService<IMigrator>();
        var up = migrator.GenerateScript(PreviousMigration, latestMigration);
        var down = migrator.GenerateScript(latestMigration, PreviousMigration);

        var addMode = up.IndexOf(
            "ADD desired_location_privacy_erasure_durability_mode character varying(30)",
            StringComparison.Ordinal);
        var backfill = up.IndexOf(
            "UPDATE event_deployments SET desired_location_privacy_erasure_durability_mode = 'ApplicationDatabase'",
            StringComparison.Ordinal);
        var requireMode = up.IndexOf(
            "ALTER COLUMN desired_location_privacy_erasure_durability_mode SET NOT NULL",
            StringComparison.Ordinal);
        var constraint = up.IndexOf(ErasureDurabilityConstraint, StringComparison.Ordinal);
        await Assert.That(addMode).IsGreaterThanOrEqualTo(0);
        await Assert.That(backfill).IsGreaterThan(addMode);
        await Assert.That(requireMode).IsGreaterThan(backfill);
        await Assert.That(constraint).IsGreaterThan(requireMode);
        await Assert.That(up).Contains("DEFAULT 'ApplicationDatabase'");
        await Assert.That(up).Contains(
            "ADD desired_location_privacy_authority_secret_ref character varying(500)");

        var downgradeGuard = down.IndexOf(
            "RAISE EXCEPTION 'Cannot downgrade retained erasure authority deployment intent.'",
            StringComparison.Ordinal);
        var firstDrop = down.IndexOf("DROP COLUMN", StringComparison.Ordinal);
        await Assert.That(down).Contains(
            "desired_location_privacy_erasure_durability_mode = 'RetainedAuthority'");
        await Assert.That(down).Contains(
            "desired_location_privacy_authority_secret_ref IS NOT NULL");
        await Assert.That(downgradeGuard).IsGreaterThanOrEqualTo(0);
        await Assert.That(firstDrop).IsGreaterThan(downgradeGuard);
        await Assert.That(down).Contains("SELECT 1");
        await Assert.That(down).DoesNotContain(
            "SELECT desired_location_privacy_authority_secret_ref");
        await Assert.That(down).DoesNotContain("RAISE NOTICE");
        await Assert.That(down).DoesNotContain("USING DETAIL");
    }
}

// ABOUTME: Maps the narrow credential-file cleanup ledger with optimistic claim fencing.
// ABOUTME: Enforces kind/reference identity, bounded retry evidence, and one live intent per file.

using Event.ControlPlane.Domain.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class CredentialFileIntentConfiguration : IEntityTypeConfiguration<CredentialFileIntent>
{
    public void Configure(EntityTypeBuilder<CredentialFileIntent> builder)
    {
        builder.ConfigureRoot("credential_file_intents");
        builder.Property(entity => entity.Kind).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.Purpose).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.CredentialReference)
            .HasMaxLength(CredentialFileIntent.MaximumReferenceLength)
            .IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.DueAt).IsRequired();
        builder.Property(entity => entity.ClaimOwner)
            .HasMaxLength(CredentialFileIntent.MaximumClaimOwnerLength);
        builder.Property(entity => entity.LastFailureCode)
            .HasMaxLength(CredentialFileIntent.MaximumFailureCodeLength);
        builder.HasIndex(entity => new { entity.Kind, entity.CredentialReference })
            .IsUnique()
            .HasDatabaseName("ux_credential_file_intents_kind_reference");
        builder.HasIndex(entity => new
        {
            entity.Status,
            entity.DueAt,
            entity.ClaimExpiresAt,
            entity.CreatedAt
        }).HasDatabaseName("ix_credential_file_intents_due");
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_credential_file_intents_attempt_count",
                "attempt_count >= 0");
            table.HasCheckConstraint(
                "ck_credential_file_intents_due",
                "due_at >= created_at");
            table.HasCheckConstraint(
                "ck_credential_file_intents_claim",
                "(status = 'Claimed') = (claim_owner IS NOT NULL AND claimed_at IS NOT NULL "
                + "AND claim_expires_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_credential_file_intents_state",
                "status IN ('Pending', 'Claimed') AND purpose IN ('Staged', 'Delete') "
                + "AND (purpose <> 'Staged' OR status = 'Pending')");
            table.HasCheckConstraint(
                "ck_credential_file_intents_reference",
                "(kind = 'Connector' AND credential_reference ~ '^connector:[0-9a-f]{32}$') OR "
                + "(kind = 'Machine' AND credential_reference ~ '^machine:[0-9a-f]{32}$') OR "
                + "(kind = 'DeploymentBootstrap' "
                + "AND credential_reference ~ '^deployment-bootstrap:[0-9a-f]{32}$')");
        });
    }
}

// ABOUTME: Maps ControlPlaneInitialization through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class ControlPlaneInitializationConfiguration
    : IEntityTypeConfiguration<ControlPlaneInitialization>
{
    private static readonly DateTimeOffset InitialCreatedAt =
        new(2026, 7, 14, 0, 0, 0, TimeSpan.Zero);

    public void Configure(EntityTypeBuilder<ControlPlaneInitialization> builder)
    {
        builder.ToTable("control_plane_initialization");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).ValueGeneratedNever();
        builder.Property<uint>("xmin").IsRowVersion();
        builder.Property(entity => entity.IsClosed).IsRequired();
        builder.Property(entity => entity.DeploymentSecretCredentialReference)
            .HasMaxLength(500)
            .IsRequired();
        builder.Property(entity => entity.Revision).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.UpdatedAt).IsRequired();
        builder.HasOne<OperatorAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.ClosedByOperatorAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_control_plane_initialization_singleton",
                $"id = {ControlPlaneInitialization.SingletonId}");
            table.HasCheckConstraint("ck_control_plane_initialization_revision", "revision > 0");
            table.HasCheckConstraint(
                "ck_control_plane_initialization_deployment_secret_reference",
                "deployment_secret_credential_reference ~ '^deployment-bootstrap:[0-9a-f]{32}$'");
            table.HasCheckConstraint(
                "ck_control_plane_initialization_closed_state",
                "(is_closed AND closed_at IS NOT NULL AND closed_by_operator_account_id IS NOT NULL) OR "
                + "(NOT is_closed AND closed_at IS NULL AND closed_by_operator_account_id IS NULL)");
        });
        builder.HasData(new
        {
            Id = ControlPlaneInitialization.SingletonId,
            IsClosed = false,
            DeploymentSecretCredentialReference =
                ControlPlaneInitialization.InitialDeploymentSecretCredentialReference,
            ClosedByOperatorAccountId = (Guid?)null,
            ClosedAt = (DateTimeOffset?)null,
            Revision = 1L,
            CreatedAt = InitialCreatedAt,
            UpdatedAt = InitialCreatedAt
        });
    }
}

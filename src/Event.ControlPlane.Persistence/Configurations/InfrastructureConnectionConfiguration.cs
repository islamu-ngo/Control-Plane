// ABOUTME: Maps Coolify connection metadata without persisting connector credentials themselves.
// ABOUTME: Stores only opaque credential references and a bounded PostgreSQL capability array.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class InfrastructureConnectionConfiguration : IEntityTypeConfiguration<InfrastructureConnection>
{
    public void Configure(EntityTypeBuilder<InfrastructureConnection> builder)
    {
        builder.ConfigureRoot("infrastructure_connections");
        builder.Property(entity => entity.Endpoint)
            .HasConversion(ConfigurationConventions.UriConverter)
            .HasMaxLength(2_048)
            .IsRequired();
        builder.Property(entity => entity.TeamReference).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.CredentialReference).HasMaxLength(500).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.LastSuccessfulValidationAt);
        builder.Property(entity => entity.LastValidationErrorCode).HasMaxLength(100);
        builder.Property(entity => entity.ProviderVersion).HasMaxLength(100);
        builder.Property(entity => entity.CapabilitySnapshotVersion);
        builder.Property(entity => entity.CapabilitySnapshotObservedAt);
        builder.Property(entity => entity.DeclaredTokenPermissions).ConfigureEnumSet().IsRequired();
        builder.Property(entity => entity.Capabilities).ConfigureStringSet().IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new
        {
            entity.PartnerAccountId,
            entity.Endpoint,
            entity.TeamReference
        }).IsUnique();
        builder.HasIndex(entity => new { entity.Status, entity.LastValidatedAt });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_infrastructure_connections_capability_snapshot",
                "(provider_version IS NULL AND capability_snapshot_version IS NULL "
                + "AND capability_snapshot_observed_at IS NULL) OR "
                + "(provider_version IS NOT NULL AND capability_snapshot_version > 0 "
                + "AND capability_snapshot_observed_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_infrastructure_connections_token_permissions",
                "declared_token_permissions <@ ARRAY['Read', 'ReadSensitive', 'Write', 'Deploy']::text[] "
                + "AND cardinality(array_positions(declared_token_permissions, 'Read')) <= 1 "
                + "AND cardinality(array_positions(declared_token_permissions, 'ReadSensitive')) <= 1 "
                + "AND cardinality(array_positions(declared_token_permissions, 'Write')) <= 1 "
                + "AND cardinality(array_positions(declared_token_permissions, 'Deploy')) <= 1");
        });
    }
}

public sealed class ManagedInstanceProviderResourceBindingConfiguration
    : IEntityTypeConfiguration<ManagedInstanceProviderResourceBinding>
{
    public void Configure(EntityTypeBuilder<ManagedInstanceProviderResourceBinding> builder)
    {
        builder.ConfigureRoot("managed_instance_provider_resource_bindings");
        builder.Property(entity => entity.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.Role).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.ExternalReference).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Ownership).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.FirstObservedAt).IsRequired();
        builder.Property(entity => entity.LastObservedAt).IsRequired();
        builder.Ignore(entity => entity.CanMutate);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ManagedEventInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InfrastructureConnection>()
            .WithMany()
            .HasForeignKey(entity => entity.InfrastructureConnectionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProvisioningOperation>()
            .WithMany()
            .HasForeignKey(entity => entity.CreatedByOperationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new
        {
            entity.ManagedEventInstanceId,
            entity.Kind,
            entity.Role
        }).IsUnique();
        builder.HasIndex(entity => new
        {
            entity.InfrastructureConnectionId,
            entity.Kind,
            entity.ExternalReference
        });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_managed_instance_provider_bindings_freshness",
                "last_observed_at >= first_observed_at");
            table.HasCheckConstraint(
                "ck_managed_instance_provider_bindings_role",
                "(kind IN ('Server', 'Project', 'Environment') AND role = 'Placement') "
                + "OR (kind = 'Service' AND role = 'Runtime') "
                + "OR (kind = 'Database' AND role = 'Data')");
            table.HasCheckConstraint(
                "ck_managed_instance_provider_bindings_ownership",
                "(ownership = 'PreExisting' AND created_by_operation_id IS NULL) "
                + "OR (ownership = 'CreatedByControlPlane' AND created_by_operation_id IS NOT NULL)");
        });
    }
}

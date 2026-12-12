// ABOUTME: Maps ManagedInstanceProviderResourceBinding through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using ControlPlane.Domain.Accounts;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Infrastructure;
using ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ControlPlane.Persistence.Configurations;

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

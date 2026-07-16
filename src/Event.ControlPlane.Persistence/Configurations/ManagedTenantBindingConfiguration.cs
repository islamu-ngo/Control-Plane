// ABOUTME: Maps ManagedTenantBinding through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class ManagedTenantBindingConfiguration
    : IEntityTypeConfiguration<ManagedTenantBinding>
{
    public void Configure(EntityTypeBuilder<ManagedTenantBinding> builder)
    {
        builder.ConfigureRoot("managed_tenant_bindings");
        builder.Property(entity => entity.TenantSlug).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.LastObservedAt).IsRequired();
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ManagedEventInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProvisioningOperation>()
            .WithMany()
            .HasForeignKey(entity => entity.ProvisioningOperationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.ManagedEventInstanceId, entity.EventTenantId }).IsUnique();
        builder.HasIndex(entity => entity.ProvisioningOperationId).IsUnique();
        builder.HasIndex(entity => new { entity.CustomerAccountId, entity.Status });
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_managed_tenant_bindings_freshness",
            "last_observed_at >= created_at"));
    }
}

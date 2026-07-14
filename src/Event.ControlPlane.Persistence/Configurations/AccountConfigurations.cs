// ABOUTME: Maps partner and customer account aggregates to constrained PostgreSQL tables.
// ABOUTME: Enforces the single active partner boundary and stable customer attribution indexes.

using Event.ControlPlane.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class PartnerAccountConfiguration : IEntityTypeConfiguration<PartnerAccount>
{
    public void Configure(EntityTypeBuilder<PartnerAccount> builder)
    {
        builder.ConfigureRoot("partner_accounts");
        builder.Property(entity => entity.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.Revision).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.OwnsOne(
            entity => entity.CapacityPolicy,
            policy =>
            {
                policy.Property(value => value.MaximumActiveCustomers)
                    .HasColumnName("capacity_maximum_active_customers")
                    .IsRequired();
                policy.Property(value => value.MaximumManagedInstancesPerCustomer)
                    .HasColumnName("capacity_maximum_managed_instances_per_customer")
                    .IsRequired();
                policy.Property(value => value.MaximumActiveOperations)
                    .HasColumnName("capacity_maximum_active_operations")
                    .IsRequired();
                policy.Property(value => value.MaximumActiveOnboardingPerCustomer)
                    .HasColumnName("capacity_maximum_active_onboarding_per_customer")
                    .IsRequired();
                policy.Property(value => value.MaximumProviderProfilesPerCustomer)
                    .HasColumnName("capacity_maximum_provider_profiles_per_customer")
                    .IsRequired();
                policy.Property(value => value.MaximumActiveOperationsPerDeployment)
                    .HasColumnName("capacity_maximum_active_operations_per_deployment")
                    .IsRequired();
            });
        builder.HasIndex(entity => entity.Status)
            .IsUnique()
            .HasFilter("status = 'Active'");
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_partner_accounts_revision",
            "revision > 0"));
    }
}

public sealed class CustomerAccountConfiguration : IEntityTypeConfiguration<CustomerAccount>
{
    public void Configure(EntityTypeBuilder<CustomerAccount> builder)
    {
        builder.ConfigureRoot("customer_accounts");
        builder.Property(entity => entity.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.ExternalReference).HasMaxLength(100);
        builder.Property(entity => entity.CommercialAttributionReference).HasMaxLength(100);
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.Revision).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.PartnerAccountId, entity.ExternalReference })
            .IsUnique()
            .HasFilter("external_reference IS NOT NULL");
        builder.HasIndex(entity => new { entity.PartnerAccountId, entity.Status });
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_customer_accounts_revision",
            "revision > 0"));
    }
}

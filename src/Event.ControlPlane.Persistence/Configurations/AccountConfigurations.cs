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

public sealed class OperatorAccountConfiguration : IEntityTypeConfiguration<OperatorAccount>
{
    public void Configure(EntityTypeBuilder<OperatorAccount> builder)
    {
        builder.ConfigureRoot("operator_accounts");
        builder.Property(entity => entity.KeycloakSubject).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.Revision).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.UpdatedAt).IsRequired();
        builder.HasIndex(entity => entity.KeycloakSubject)
            .IsUnique()
            .HasDatabaseName("ux_operator_accounts_keycloak_subject");
        builder.HasMany(entity => entity.RoleAssignments)
            .WithOne()
            .HasForeignKey(assignment => assignment.OperatorAccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(entity => entity.RoleAssignments)
            .HasField("_roleAssignments")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("ck_operator_accounts_revision", "revision > 0");
            table.HasCheckConstraint(
                "ck_operator_accounts_status",
                "status IN ('Pending', 'Active', 'Disabled')");
        });
    }
}

public sealed class OperatorRoleAssignmentConfiguration : IEntityTypeConfiguration<OperatorRoleAssignment>
{
    public void Configure(EntityTypeBuilder<OperatorRoleAssignment> builder)
    {
        builder.ToTable("operator_role_assignments");
        builder.HasKey(entity => new { entity.OperatorAccountId, entity.Role });
        builder.Property(entity => entity.OperatorAccountId).ValueGeneratedNever();
        builder.Property(entity => entity.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(entity => entity.AssignedAt).IsRequired();
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_operator_role_assignments_role",
            "role IN ('Owner', 'Administrator', 'OperationsEngineer', 'SupportEngineer', 'Auditor')"));
    }
}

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
                "ck_control_plane_initialization_closed_state",
                "(is_closed AND closed_at IS NOT NULL AND closed_by_operator_account_id IS NOT NULL) OR "
                + "(NOT is_closed AND closed_at IS NULL AND closed_by_operator_account_id IS NULL)");
        });
        builder.HasData(new
        {
            Id = ControlPlaneInitialization.SingletonId,
            IsClosed = false,
            ClosedByOperatorAccountId = (Guid?)null,
            ClosedAt = (DateTimeOffset?)null,
            Revision = 1L,
            CreatedAt = InitialCreatedAt,
            UpdatedAt = InitialCreatedAt
        });
    }
}

public sealed class BootstrapProofConfiguration : IEntityTypeConfiguration<BootstrapProof>
{
    public void Configure(EntityTypeBuilder<BootstrapProof> builder)
    {
        builder.ToTable("bootstrap_proofs");
        builder.Ignore(entity => entity.ProofHash);
        builder.Property<byte[]>("_proofHash")
            .HasColumnName("proof_hash")
            .HasMaxLength(BootstrapProof.ProofHashLength)
            .IsRequired()
            .ValueGeneratedNever();
        builder.HasKey("_proofHash");
        builder.Property(entity => entity.Subject).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.ExpiresAt).IsRequired();
        builder.HasIndex(entity => new { entity.Subject, entity.ExpiresAt });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_bootstrap_proofs_hash_length",
                $"octet_length(proof_hash) = {BootstrapProof.ProofHashLength}");
            table.HasCheckConstraint(
                "ck_bootstrap_proofs_consumption",
                "consumed_at IS NULL OR consumed_at < expires_at");
        });
    }
}

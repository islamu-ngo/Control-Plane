// ABOUTME: Maps ClientOnboardingTenantPreview through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class ClientOnboardingTenantPreviewConfiguration
    : IEntityTypeConfiguration<ClientOnboardingTenantPreview>
{
    public void Configure(EntityTypeBuilder<ClientOnboardingTenantPreview> builder)
    {
        builder.ConfigureRoot("client_onboarding_tenant_previews");
        builder.Property(entity => entity.ProfileHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.DeploymentMode).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.TenantIntentJson)
            .HasColumnType("jsonb")
            .HasMaxLength(ClientOnboardingTenantPreview.MaximumTenantIntentLength)
            .IsRequired();
        builder.Property(entity => entity.EventNormalizedRequestHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.PreflightEvidenceJson)
            .HasColumnType("jsonb")
            .HasMaxLength(ClientOnboardingTenantPreview.MaximumPreflightEvidenceLength)
            .IsRequired();
        builder.Property(entity => entity.PreflightHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.PolicyEvidenceHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.PreviewHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.EventVersion).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.ManagementApiVersion).HasMaxLength(50).IsRequired();
        builder.Property(entity => entity.RegistrationState).HasMaxLength(40).IsRequired();
        builder.Property(entity => entity.EventCorrelationId).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.Ready).IsRequired();
        builder.Property(entity => entity.RequiresSchedulingRevalidation).IsRequired();
        builder.Property(entity => entity.AssessedAt).IsRequired();
        builder.Property(entity => entity.ExpiresAt).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerProvisioningProfileRevision>()
            .WithMany()
            .HasForeignKey(entity => entity.ProfileRevisionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.TargetManagedInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.PartnerAccountId, entity.RequestHash, entity.CreatedAt });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_client_onboarding_tenant_previews_hashes",
                "profile_hash ~ '^[0-9a-f]{64}$' "
                + "AND request_hash ~ '^[0-9a-f]{64}$' "
                + "AND event_normalized_request_hash ~ '^[0-9a-f]{64}$' "
                + "AND preflight_hash ~ '^[0-9a-f]{64}$' "
                + "AND policy_evidence_hash ~ '^[0-9a-f]{64}$' "
                + "AND preview_hash ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint(
                "ck_client_onboarding_tenant_previews_contract",
                "deployment_mode = 'MultiTenant' AND ready "
                + "AND requires_scheduling_revalidation "
                + "AND expires_at >= assessed_at AND created_at >= assessed_at");
        });
    }
}

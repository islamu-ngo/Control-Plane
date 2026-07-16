// ABOUTME: Maps ClientOnboardingDedicatedPreview through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class ClientOnboardingDedicatedPreviewConfiguration
    : IEntityTypeConfiguration<ClientOnboardingDedicatedPreview>
{
    public void Configure(EntityTypeBuilder<ClientOnboardingDedicatedPreview> builder)
    {
        builder.ConfigureRoot("client_onboarding_dedicated_previews");
        builder.Property(entity => entity.ProfileHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.SpecificationHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.DeploymentPreviewHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.CapabilityEvidenceHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.TargetServerUuid).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.PreviewHash).HasMaxLength(64).IsRequired();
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
        builder.HasOne<EventDeployment>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EventDeploymentRevision>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentRevisionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Infrastructure.InfrastructureConnection>()
            .WithMany()
            .HasForeignKey(entity => entity.InfrastructureConnectionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.PartnerAccountId, entity.RequestHash, entity.CreatedAt });
        builder.HasIndex(entity => new
        {
            entity.PartnerAccountId,
            entity.CustomerAccountId,
            entity.ProfileRevisionId,
            entity.DeploymentRevisionId,
            entity.RequestHash,
            entity.AssessedAt
        }).IsUnique();
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_client_onboarding_dedicated_previews_hashes",
                "profile_hash ~ '^[0-9a-f]{64}$' "
                + "AND request_hash ~ '^[0-9a-f]{64}$' "
                + "AND specification_hash ~ '^[0-9a-f]{64}$' "
                + "AND deployment_preview_hash ~ '^[0-9a-f]{64}$' "
                + "AND capability_evidence_hash ~ '^[0-9a-f]{64}$' "
                + "AND preview_hash ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint(
                "ck_client_onboarding_dedicated_previews_contract",
                "deployment_revision > 0 AND expires_at > assessed_at AND created_at >= assessed_at");
        });
    }
}

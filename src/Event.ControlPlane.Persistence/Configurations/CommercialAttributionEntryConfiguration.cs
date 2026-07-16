// ABOUTME: Maps CommercialAttributionEntry through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class CommercialAttributionEntryConfiguration
    : IEntityTypeConfiguration<CommercialAttributionEntry>
{
    public void Configure(EntityTypeBuilder<CommercialAttributionEntry> builder)
    {
        builder.ConfigureRoot("commercial_attribution_entries");
        builder.Property(entity => entity.EvidenceType).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.FactKey).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.AttributionReference).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.CorrelationId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Metadata).ConfigureMetadata().IsRequired();
        builder.Property(entity => entity.EffectiveAt).IsRequired();
        builder.Property(entity => entity.RecordedAt).IsRequired();
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EventDeployment>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new
        {
            entity.DeploymentId,
            entity.EvidenceType,
            entity.AttributionReference,
            entity.EffectiveAt
        });
        builder.HasIndex(entity => new { entity.CustomerAccountId, entity.RecordedAt });
        builder.HasIndex(entity => new { entity.PartnerAccountId, entity.RecordedAt });
        builder.HasIndex(entity => new { entity.PartnerAccountId, entity.FactKey })
            .IsUnique()
            .HasDatabaseName("ux_commercial_attribution_partner_fact_key");
        builder.HasIndex(entity => entity.CorrelationId);
    }
}

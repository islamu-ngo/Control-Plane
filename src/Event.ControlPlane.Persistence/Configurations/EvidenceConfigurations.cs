// ABOUTME: Maps immutable audit and commercial attribution evidence with bounded JSONB metadata.
// ABOUTME: Preserves append-only evidence ownership through restrictive account and deployment links.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ConfigureRoot("audit_entries");
        builder.Property(entity => entity.ActorKind).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.ActorId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Action).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.ResourceType).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.ResourceId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Outcome).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.CorrelationId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Metadata).ConfigureMetadata().IsRequired();
        builder.Property(entity => entity.OccurredAt).IsRequired();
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
        builder.HasIndex(entity => new { entity.PartnerAccountId, entity.OccurredAt });
        builder.HasIndex(entity => new { entity.CustomerAccountId, entity.OccurredAt });
        builder.HasIndex(entity => entity.OccurredAt);
        builder.HasIndex(entity => new { entity.ResourceType, entity.ResourceId, entity.OccurredAt });
        builder.HasIndex(entity => entity.CorrelationId);
    }
}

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

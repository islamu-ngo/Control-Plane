// ABOUTME: Maps AuditEntry through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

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

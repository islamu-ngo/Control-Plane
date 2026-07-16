// ABOUTME: Maps InstanceSnapshot through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class InstanceSnapshotConfiguration : IEntityTypeConfiguration<InstanceSnapshot>
{
    public void Configure(EntityTypeBuilder<InstanceSnapshot> builder)
    {
        builder.ConfigureRoot("instance_snapshots");
        builder.Property(entity => entity.HealthState).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.CompatibilityState).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.EventVersion).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.Metadata).ConfigureMetadata().IsRequired();
        builder.Property(entity => entity.ObservedAt).IsRequired();
        builder.Property(entity => entity.ReceivedAt).IsRequired();
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ManagedEventInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.ManagedEventInstanceId, entity.ObservedAt });
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_instance_snapshots_chronology",
            "received_at >= observed_at"));
    }
}

// ABOUTME: Maps BackupSnapshot through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class BackupSnapshotConfiguration : IEntityTypeConfiguration<BackupSnapshot>
{
    public void Configure(EntityTypeBuilder<BackupSnapshot> builder)
    {
        builder.ConfigureRoot("backup_snapshots");
        builder.Property(entity => entity.ProviderReference).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.RedactedErrorCode).HasMaxLength(100);
        builder.Property(entity => entity.SizeBytes);
        builder.Property(entity => entity.StartedAt).IsRequired();
        builder.Property(entity => entity.ObservedAt).IsRequired();
        builder.Property(entity => entity.CompletedAt);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ManagedEventInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.ManagedEventInstanceId, entity.ProviderReference }).IsUnique();
        builder.HasIndex(entity => new { entity.ManagedEventInstanceId, entity.ObservedAt });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("ck_backup_snapshots_size", "size_bytes IS NULL OR size_bytes >= 0");
            table.HasCheckConstraint("ck_backup_snapshots_chronology", "observed_at >= started_at");
            table.HasCheckConstraint(
                "ck_backup_snapshots_completion",
                "(status IN ('Succeeded', 'Failed')) = (completed_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_backup_snapshots_error",
                "(status = 'Failed') = (redacted_error_code IS NOT NULL)");
        });
    }
}

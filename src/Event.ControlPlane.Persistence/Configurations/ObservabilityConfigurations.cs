// ABOUTME: Maps immutable health and backup snapshots plus aggregate-owned incident timelines.
// ABOUTME: Adds freshness, provider correlation, incident scope, and chronology indexes and constraints.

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

public sealed class ProviderReconciliationSnapshotConfiguration
    : IEntityTypeConfiguration<ProviderReconciliationSnapshot>
{
    public void Configure(EntityTypeBuilder<ProviderReconciliationSnapshot> builder)
    {
        builder.ConfigureRoot("provider_reconciliation_snapshots");
        builder.Property(entity => entity.DesiredSpecificationHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.DesiredRevision).IsRequired();
        builder.Property(entity => entity.DesiredPreviewHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.DesiredStateHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.ObservedStateHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.MaterialHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.DriftCodes).ConfigureEnumSet().IsRequired();
        builder.Property(entity => entity.ServiceOwnership)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();
        builder.Property(entity => entity.ObservedAt).IsRequired();
        builder.Property(entity => entity.FreshUntil).IsRequired();
        builder.Property(entity => entity.ObservationBucket).IsRequired();
        builder.Ignore(entity => entity.IsDrifted);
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
        builder.HasOne<EventDeployment>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InfrastructureConnection>()
            .WithMany()
            .HasForeignKey(entity => entity.InfrastructureConnectionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new
        {
            entity.ManagedEventInstanceId,
            entity.MaterialHash,
            entity.ObservationBucket
        })
            .IsUnique()
            .HasDatabaseName("ux_provider_reconciliation_snapshot_material_bucket");
        builder.HasIndex(entity => new { entity.ManagedEventInstanceId, entity.ObservedAt });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_provider_reconciliation_snapshot_revision",
                "desired_revision > 0 AND observation_bucket >= 0");
            table.HasCheckConstraint(
                "ck_provider_reconciliation_snapshot_freshness",
                "fresh_until > observed_at AND fresh_until - observed_at <= INTERVAL '2 minutes'");
            table.HasCheckConstraint(
                "ck_provider_reconciliation_snapshot_drift_codes",
                "drift_codes <@ ARRAY['ProjectIdentity', 'EnvironmentIdentity', 'ServerIdentity', "
                + "'ServiceIdentity', 'ServiceName', 'ServicePlacement', 'ServiceCompose', "
                + "'ServiceEnvironment', 'ServiceEnvironmentIndeterminate', 'ServiceDomains', "
                + "'ServiceDomainsIndeterminate']::text[]");
        });
    }
}

public sealed class IncidentConfiguration : IEntityTypeConfiguration<Incident>
{
    public void Configure(EntityTypeBuilder<Incident> builder)
    {
        builder.ConfigureRoot("incidents");
        builder.Property(entity => entity.Code).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.Severity).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.Title).HasMaxLength(300).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.OpenedAt).IsRequired();
        builder.Property(entity => entity.ResolvedAt);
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
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ManagedEventInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(entity => entity.Timeline)
            .WithOne()
            .HasForeignKey("IncidentId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(entity => entity.Timeline)
            .HasField("_timeline")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(entity => new { entity.CustomerAccountId, entity.Status, entity.UpdatedAt });
        builder.HasIndex(entity => new { entity.ManagedEventInstanceId, entity.Status });
        builder.HasIndex(entity => new
            {
                entity.PartnerAccountId,
                entity.ManagedEventInstanceId,
                entity.Code
            })
            .IsUnique()
            .HasFilter("status IN ('Open', 'Acknowledged')")
            .HasDatabaseName("ix_incidents_unresolved_scope");
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_incidents_resolution",
            "(status = 'Resolved') = (resolved_at IS NOT NULL)"));
    }
}

public sealed class IncidentTimelineEntryConfiguration : IEntityTypeConfiguration<IncidentTimelineEntry>
{
    public void Configure(EntityTypeBuilder<IncidentTimelineEntry> builder)
    {
        builder.ConfigureRoot("incident_timeline_entries");
        builder.Property<Guid>("IncidentId").IsRequired();
        builder.Property(entity => entity.Kind).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.ActorId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Message).HasMaxLength(1_000).IsRequired();
        builder.Property(entity => entity.OccurredAt).IsRequired();
        builder.HasIndex("IncidentId", nameof(IncidentTimelineEntry.OccurredAt));
    }
}

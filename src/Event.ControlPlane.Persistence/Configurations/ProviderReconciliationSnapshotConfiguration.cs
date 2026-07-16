// ABOUTME: Maps ProviderReconciliationSnapshot through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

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

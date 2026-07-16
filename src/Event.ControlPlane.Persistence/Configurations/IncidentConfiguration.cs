// ABOUTME: Maps Incident through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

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

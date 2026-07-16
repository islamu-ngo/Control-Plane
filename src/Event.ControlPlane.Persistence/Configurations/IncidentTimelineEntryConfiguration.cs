// ABOUTME: Maps IncidentTimelineEntry through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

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

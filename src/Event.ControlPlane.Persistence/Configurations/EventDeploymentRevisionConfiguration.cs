// ABOUTME: Maps EventDeploymentRevision through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class EventDeploymentRevisionConfiguration
    : IEntityTypeConfiguration<EventDeploymentRevision>
{
    public void Configure(EntityTypeBuilder<EventDeploymentRevision> builder)
    {
        builder.ConfigureRoot("event_deployment_revisions");
        builder.Property(entity => entity.Revision).IsRequired();
        builder.Property(entity => entity.SpecificationJson).HasColumnType("jsonb").IsRequired();
        builder.Property(entity => entity.SpecificationHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.PreviewJson).HasColumnType("jsonb").IsRequired();
        builder.Property(entity => entity.PreviewHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.HasBlockedSteps).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.HasOne<EventDeployment>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.DeploymentId, entity.Revision }).IsUnique();
        builder.HasIndex(entity => new { entity.DeploymentId, entity.Status });
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_event_deployment_revisions_revision",
            "revision > 0"));
    }
}

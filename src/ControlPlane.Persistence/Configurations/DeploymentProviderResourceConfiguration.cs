// ABOUTME: Maps DeploymentProviderResource through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Messaging;
using ControlPlane.Domain.Onboarding;
using ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ControlPlane.Persistence.Configurations;

public sealed class DeploymentProviderResourceConfiguration
    : IEntityTypeConfiguration<DeploymentProviderResource>
{
    public void Configure(EntityTypeBuilder<DeploymentProviderResource> builder)
    {
        builder.ConfigureRoot("deployment_provider_resources");
        builder.Property(entity => entity.Kind).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.LogicalKey).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.ExternalReference).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Ownership).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.FirstObservedAt).IsRequired();
        builder.Property(entity => entity.LastObservedAt).IsRequired();
        builder.Ignore(entity => entity.CanMutate);
        builder.HasOne<EventDeployment>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Infrastructure.InfrastructureConnection>()
            .WithMany()
            .HasForeignKey(entity => entity.InfrastructureConnectionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProvisioningOperation>()
            .WithMany()
            .HasForeignKey(entity => entity.CreatedByOperationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.DeploymentId, entity.Kind, entity.LogicalKey }).IsUnique();
        builder.HasIndex(entity => new
        {
            entity.InfrastructureConnectionId,
            entity.Kind,
            entity.ExternalReference
        });
    }
}

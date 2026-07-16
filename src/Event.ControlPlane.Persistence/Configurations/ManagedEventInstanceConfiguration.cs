// ABOUTME: Maps ManagedEventInstance through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class ManagedEventInstanceConfiguration : IEntityTypeConfiguration<ManagedEventInstance>
{
    public void Configure(EntityTypeBuilder<ManagedEventInstance> builder)
    {
        builder.ConfigureRoot("managed_event_instances");
        builder.Property(entity => entity.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.EventDeploymentMode)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(entity => entity.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.Origin).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.PublicEndpoint)
            .HasConversion(ConfigurationConventions.UriConverter)
            .HasMaxLength(2_048)
            .IsRequired();
        builder.Property(entity => entity.ManagementEndpoint)
            .HasConversion(ConfigurationConventions.NullableUriConverter)
            .HasMaxLength(2_048);
        builder.Property(entity => entity.EventVersion).HasMaxLength(100);
        builder.Property(entity => entity.ManagementApiVersion).HasMaxLength(50);
        builder.Property(entity => entity.RegistrationRequestHash).HasMaxLength(64);
        builder.Property(entity => entity.RegistrationState).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.TrustState).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.CompatibilityState).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.HasOne<EventDeployment>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => entity.DeploymentId).IsUnique();
        builder.HasIndex(entity => entity.PublicEndpoint).IsUnique();
        builder.HasIndex(entity => entity.RegistrationAttemptId)
            .IsUnique()
            .HasFilter("registration_attempt_id IS NOT NULL");
        builder.HasIndex(entity => new { entity.CustomerAccountId, entity.DisplayName }).IsUnique();
        builder.HasIndex(entity => new { entity.RegistrationState, entity.TrustState });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_managed_event_instances_origin",
                "(origin = 'Provisioned' AND deployment_id IS NOT NULL) "
                + "OR (origin = 'Adopted' AND deployment_id IS NULL)");
            table.HasCheckConstraint(
                "ck_managed_event_instances_registration_receipt",
                "(registration_state IN ('Registered', 'Revoked')) = "
                + "(management_endpoint IS NOT NULL AND event_instance_id IS NOT NULL "
                + "AND event_version IS NOT NULL "
                + "AND management_api_version IS NOT NULL AND registration_attempt_id IS NOT NULL "
                + "AND registration_request_hash IS NOT NULL AND registered_at IS NOT NULL)");
        });
    }
}

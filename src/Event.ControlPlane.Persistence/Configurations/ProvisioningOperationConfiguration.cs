// ABOUTME: Maps ProvisioningOperation through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class ProvisioningOperationConfiguration : IEntityTypeConfiguration<ProvisioningOperation>
{
    public void Configure(EntityTypeBuilder<ProvisioningOperation> builder)
    {
        builder.ConfigureRoot("provisioning_operations");
        builder.Property(entity => entity.Kind).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.OperationSchemaVersion).HasDefaultValue(1).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.ReconciliationStatus)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(OperationReconciliationStatus.NotStarted)
            .IsRequired();
        builder.Property(entity => entity.LeaseOwner).HasMaxLength(200);
        builder.Property(entity => entity.TerminalErrorCode).HasMaxLength(100);
        builder.Property(entity => entity.SpecificationHash).HasMaxLength(64);
        builder.Property(entity => entity.DesiredStateHash).HasMaxLength(64);
        builder.Property(entity => entity.ObservedStateHash).HasMaxLength(64);
        builder.Property(entity => entity.CorrelationId).HasMaxLength(200);
        builder.Property(entity => entity.CurrentStep)
            .HasMaxLength(100)
            .HasDefaultValue(ProvisioningOperationSteps.Initialize)
            .IsRequired();
        builder.Property(entity => entity.DesiredStateVersion).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.HasOne<EventDeployment>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ManagedEventInstanceId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientOnboardingOrder>()
            .WithMany()
            .HasForeignKey(entity => entity.ClientOnboardingOrderId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<IdempotencyRecord>()
            .WithMany()
            .HasForeignKey(entity => entity.IdempotencyRecordId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(entity => entity.Attempts)
            .WithOne()
            .HasForeignKey("ProvisioningOperationId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(entity => entity.Attempts)
            .HasField("_attempts")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(entity => new { entity.Status, entity.LeaseExpiresAt, entity.CreatedAt });
        builder.HasIndex(entity => new { entity.Status, entity.NextAttemptAt, entity.LeaseExpiresAt });
        builder.HasIndex(entity => new { entity.DeploymentId, entity.Kind, entity.DesiredStateVersion });
        builder.HasIndex(entity => entity.ManagedEventInstanceId)
            .IsUnique()
            .HasFilter("managed_event_instance_id IS NOT NULL AND status IN ('Pending', 'Running')");
        builder.HasIndex(entity => entity.ClientOnboardingOrderId)
            .IsUnique()
            .HasFilter("client_onboarding_order_id IS NOT NULL AND status IN ('Pending', 'Running')");
        builder.HasIndex(entity => entity.IdempotencyRecordId).IsUnique();
        builder.HasIndex(entity => new
        {
            entity.DeploymentId,
            entity.Kind,
            entity.ApprovedRevision,
            entity.DesiredStateHash
        }).IsUnique();
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_provisioning_operations_desired_state_version",
            "desired_state_version > 0"));
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_provisioning_operations_schema_version",
            "operation_schema_version > 0"));
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_provisioning_operations_target",
            "num_nonnulls(deployment_id, managed_event_instance_id, client_onboarding_order_id) = 1"));
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_provisioning_operations_onboarding_kind",
            "(kind = 'ClientOnboarding') = (client_onboarding_order_id IS NOT NULL)"));
    }
}

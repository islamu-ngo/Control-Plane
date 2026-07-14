// ABOUTME: Maps restart-safe provisioning operations and their ordered execution attempts.
// ABOUTME: Keeps attempts aggregate-owned while constraining versions, lease evidence, and retry order.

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

public sealed class OperationAttemptConfiguration : IEntityTypeConfiguration<OperationAttempt>
{
    public void Configure(EntityTypeBuilder<OperationAttempt> builder)
    {
        builder.ConfigureRoot("operation_attempts");
        builder.Property<Guid>("ProvisioningOperationId").IsRequired();
        builder.Property(entity => entity.Number).IsRequired();
        builder.Property(entity => entity.Step).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.LeaseOwner).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.ErrorCode).HasMaxLength(100);
        builder.Property(entity => entity.RedactedError).HasMaxLength(500);
        builder.Property(entity => entity.ExternalCorrelationReference).HasMaxLength(200);
        builder.Property(entity => entity.StartedAt).IsRequired();
        builder.HasIndex("ProvisioningOperationId", nameof(OperationAttempt.Number)).IsUnique();
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_operation_attempts_number",
            $"number > 0 AND number <= {ProvisioningOperation.MaximumAttempts}"));
    }
}

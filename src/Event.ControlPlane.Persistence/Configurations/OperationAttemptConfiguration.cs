// ABOUTME: Maps OperationAttempt through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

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

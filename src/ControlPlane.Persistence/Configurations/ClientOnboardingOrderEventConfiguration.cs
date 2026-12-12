// ABOUTME: Maps ClientOnboardingOrderEvent through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using ControlPlane.Domain.Accounts;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Onboarding;
using ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ControlPlane.Persistence.Configurations;

public sealed class ClientOnboardingOrderEventConfiguration
    : IEntityTypeConfiguration<ClientOnboardingOrderEvent>
{
    public void Configure(EntityTypeBuilder<ClientOnboardingOrderEvent> builder)
    {
        builder.ConfigureRoot("client_onboarding_order_events");
        builder.Property<Guid>("ClientOnboardingOrderId").IsRequired();
        builder.Property(entity => entity.Kind).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(entity => entity.State).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(entity => entity.ActorId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.CorrelationId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.OperationId);
        builder.Property(entity => entity.Code).HasMaxLength(100);
        builder.Property(entity => entity.OccurredAt).IsRequired();
        builder.HasIndex("ClientOnboardingOrderId", nameof(ClientOnboardingOrderEvent.OccurredAt));
    }
}

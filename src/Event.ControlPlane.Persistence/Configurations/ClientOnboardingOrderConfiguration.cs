// ABOUTME: Maps ClientOnboardingOrder through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class ClientOnboardingOrderConfiguration
    : IEntityTypeConfiguration<ClientOnboardingOrder>
{
    public void Configure(EntityTypeBuilder<ClientOnboardingOrder> builder)
    {
        builder.ConfigureRoot("client_onboarding_orders");
        builder.Property(entity => entity.ExternalSource).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.ExternalReference).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.FulfillmentMode).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(entity => entity.RequestedProfileRevisionId).IsRequired();
        builder.Property(entity => entity.ClientOnboardingPreviewId);
        builder.Property(entity => entity.DedicatedOnboardingPreviewId);
        builder.Property(entity => entity.ProfileHash).HasMaxLength(64);
        builder.Property(entity => entity.PreflightHash).HasMaxLength(64);
        builder.Property(entity => entity.PreviewHash).HasMaxLength(64);
        builder.Property(entity => entity.DedicatedDeploymentRevision);
        builder.Property(entity => entity.DeploymentSpecificationHash).HasMaxLength(64);
        builder.Property(entity => entity.DeploymentPreviewHash).HasMaxLength(64);
        builder.Property(entity => entity.ExecutionPreflightHash).HasMaxLength(64);
        builder.Property(entity => entity.State).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(entity => entity.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.CreatedByActorId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.UpdatedAt).IsRequired();
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerProvisioningProfileRevision>()
            .WithMany()
            .HasForeignKey(entity => entity.RequestedProfileRevisionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientOnboardingTenantPreview>()
            .WithMany()
            .HasForeignKey(entity => entity.ClientOnboardingPreviewId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientOnboardingDedicatedPreview>()
            .WithMany()
            .HasForeignKey(entity => entity.DedicatedOnboardingPreviewId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EventDeployment>()
            .WithMany()
            .HasForeignKey(entity => entity.DedicatedDeploymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EventDeploymentRevision>()
            .WithMany()
            .HasForeignKey(entity => entity.DedicatedDeploymentRevisionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.TargetManagedInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.PreparedManagedInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProvisioningOperation>()
            .WithMany()
            .HasForeignKey(entity => entity.EventDeploymentProvisioningOperationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProvisioningOperation>()
            .WithMany()
            .HasForeignKey(entity => entity.CurrentOperationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ResultManagedInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedTenantBinding>()
            .WithMany()
            .HasForeignKey(entity => entity.ResultManagedTenantBindingId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(entity => entity.Events)
            .WithOne()
            .HasForeignKey("ClientOnboardingOrderId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(entity => entity.Events)
            .HasField("_events")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(entity => new
        {
            entity.PartnerAccountId,
            entity.ExternalSource,
            entity.ExternalReference
        }).IsUnique();
        builder.HasIndex(entity => new { entity.CustomerAccountId, entity.State });
        builder.HasIndex(entity => entity.DedicatedDeploymentId)
            .IsUnique()
            .HasFilter("dedicated_deployment_id IS NOT NULL");
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_client_onboarding_orders_request_hash",
                "request_hash ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint(
                "ck_client_onboarding_orders_execution_binding",
                "(fulfillment_mode = 'TenantInExistingInstance' "
                + "AND client_onboarding_preview_id IS NOT NULL "
                + "AND dedicated_onboarding_preview_id IS NULL "
                + "AND profile_hash ~ '^[0-9a-f]{64}$' "
                + "AND preflight_hash ~ '^[0-9a-f]{64}$' "
                + "AND preview_hash ~ '^[0-9a-f]{64}$') "
                + "OR (fulfillment_mode = 'DedicatedInstance' "
                + "AND client_onboarding_preview_id IS NULL "
                + "AND dedicated_onboarding_preview_id IS NOT NULL "
                + "AND dedicated_deployment_id IS NOT NULL "
                + "AND dedicated_deployment_revision_id IS NOT NULL "
                + "AND dedicated_deployment_revision > 0 "
                + "AND profile_hash ~ '^[0-9a-f]{64}$' "
                + "AND preflight_hash ~ '^[0-9a-f]{64}$' "
                + "AND preview_hash ~ '^[0-9a-f]{64}$' "
                + "AND deployment_specification_hash ~ '^[0-9a-f]{64}$' "
                + "AND deployment_preview_hash ~ '^[0-9a-f]{64}$')");
            table.HasCheckConstraint(
                "ck_client_onboarding_orders_execution_preflight",
                "(execution_preflight_hash IS NULL) = (execution_preflight_assessed_at IS NULL) "
                + "AND (execution_preflight_hash IS NULL "
                + "OR execution_preflight_hash ~ '^[0-9a-f]{64}$')");
            table.HasCheckConstraint(
                "ck_client_onboarding_orders_target",
                "(fulfillment_mode = 'DedicatedInstance' AND target_managed_instance_id IS NULL) "
                + "OR (fulfillment_mode = 'TenantInExistingInstance' AND target_managed_instance_id IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_client_onboarding_orders_dedicated_preparation",
                "(prepared_managed_instance_id IS NULL) = (registration_challenge_id IS NULL) "
                + "AND (event_deployment_provisioning_operation_id IS NULL "
                + "OR prepared_managed_instance_id IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_client_onboarding_orders_terminal_timestamp",
                "(state = 'Completed') = (completed_at IS NOT NULL) "
                + "AND (state = 'Failed') = (failed_at IS NOT NULL) "
                + "AND (state = 'Cancelled') = (cancelled_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_client_onboarding_orders_completed_result",
                "state <> 'Completed' OR "
                + "(fulfillment_mode = 'DedicatedInstance' "
                + "AND result_managed_instance_id IS NOT NULL "
                + "AND result_managed_tenant_binding_id IS NULL) OR "
                + "(fulfillment_mode = 'TenantInExistingInstance' "
                + "AND result_managed_instance_id IS NULL "
                + "AND result_managed_tenant_binding_id IS NOT NULL)");
        });
    }
}

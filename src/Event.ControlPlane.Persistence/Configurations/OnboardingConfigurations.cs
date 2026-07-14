// ABOUTME: Maps durable client onboarding orders and references to Event-owned managed tenants.
// ABOUTME: Enforces external idempotency, restrictive ownership, and reference-only tenant storage.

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
        builder.Property(entity => entity.CallbackSubscriptionId);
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
        builder.HasOne<CallbackSubscription>()
            .WithMany()
            .HasForeignKey(entity => entity.CallbackSubscriptionId)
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

public sealed class ClientOnboardingTenantPreviewConfiguration
    : IEntityTypeConfiguration<ClientOnboardingTenantPreview>
{
    public void Configure(EntityTypeBuilder<ClientOnboardingTenantPreview> builder)
    {
        builder.ConfigureRoot("client_onboarding_tenant_previews");
        builder.Property(entity => entity.ProfileHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.DeploymentMode).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.TenantIntentJson)
            .HasColumnType("jsonb")
            .HasMaxLength(ClientOnboardingTenantPreview.MaximumTenantIntentLength)
            .IsRequired();
        builder.Property(entity => entity.EventNormalizedRequestHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.PreflightEvidenceJson)
            .HasColumnType("jsonb")
            .HasMaxLength(ClientOnboardingTenantPreview.MaximumPreflightEvidenceLength)
            .IsRequired();
        builder.Property(entity => entity.PreflightHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.PolicyEvidenceHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.PreviewHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.EventVersion).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.ManagementApiVersion).HasMaxLength(50).IsRequired();
        builder.Property(entity => entity.RegistrationState).HasMaxLength(40).IsRequired();
        builder.Property(entity => entity.EventCorrelationId).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.Ready).IsRequired();
        builder.Property(entity => entity.RequiresSchedulingRevalidation).IsRequired();
        builder.Property(entity => entity.AssessedAt).IsRequired();
        builder.Property(entity => entity.ExpiresAt).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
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
            .HasForeignKey(entity => entity.ProfileRevisionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.TargetManagedInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.PartnerAccountId, entity.RequestHash, entity.CreatedAt });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_client_onboarding_tenant_previews_hashes",
                "profile_hash ~ '^[0-9a-f]{64}$' "
                + "AND request_hash ~ '^[0-9a-f]{64}$' "
                + "AND event_normalized_request_hash ~ '^[0-9a-f]{64}$' "
                + "AND preflight_hash ~ '^[0-9a-f]{64}$' "
                + "AND policy_evidence_hash ~ '^[0-9a-f]{64}$' "
                + "AND preview_hash ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint(
                "ck_client_onboarding_tenant_previews_contract",
                "deployment_mode = 'MultiTenant' AND ready "
                + "AND requires_scheduling_revalidation "
                + "AND expires_at >= assessed_at AND created_at >= assessed_at");
        });
    }
}

public sealed class ClientOnboardingDedicatedPreviewConfiguration
    : IEntityTypeConfiguration<ClientOnboardingDedicatedPreview>
{
    public void Configure(EntityTypeBuilder<ClientOnboardingDedicatedPreview> builder)
    {
        builder.ConfigureRoot("client_onboarding_dedicated_previews");
        builder.Property(entity => entity.ProfileHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.SpecificationHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.DeploymentPreviewHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.CapabilityEvidenceHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.TargetServerUuid).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.PreviewHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.AssessedAt).IsRequired();
        builder.Property(entity => entity.ExpiresAt).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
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
            .HasForeignKey(entity => entity.ProfileRevisionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EventDeployment>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EventDeploymentRevision>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentRevisionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Infrastructure.InfrastructureConnection>()
            .WithMany()
            .HasForeignKey(entity => entity.InfrastructureConnectionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.PartnerAccountId, entity.RequestHash, entity.CreatedAt });
        builder.HasIndex(entity => new
        {
            entity.PartnerAccountId,
            entity.CustomerAccountId,
            entity.ProfileRevisionId,
            entity.DeploymentRevisionId,
            entity.RequestHash,
            entity.AssessedAt
        }).IsUnique();
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_client_onboarding_dedicated_previews_hashes",
                "profile_hash ~ '^[0-9a-f]{64}$' "
                + "AND request_hash ~ '^[0-9a-f]{64}$' "
                + "AND specification_hash ~ '^[0-9a-f]{64}$' "
                + "AND deployment_preview_hash ~ '^[0-9a-f]{64}$' "
                + "AND capability_evidence_hash ~ '^[0-9a-f]{64}$' "
                + "AND preview_hash ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint(
                "ck_client_onboarding_dedicated_previews_contract",
                "deployment_revision > 0 AND expires_at > assessed_at AND created_at >= assessed_at");
        });
    }
}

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

public sealed class CallbackSubscriptionConfiguration
    : IEntityTypeConfiguration<CallbackSubscription>
{
    public void Configure(EntityTypeBuilder<CallbackSubscription> builder)
    {
        builder.ConfigureRoot("callback_subscriptions");
        builder.Property(entity => entity.Endpoint)
            .HasConversion(ConfigurationConventions.UriConverter)
            .HasMaxLength(CallbackSubscription.MaximumEndpointLength)
            .IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.SigningKeyId).IsRequired();
        builder.Property(entity => entity.SigningKeyVersion).IsRequired();
        builder.Property(entity => entity.SigningSecretReference).HasMaxLength(500).IsRequired();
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
        builder.HasIndex(entity => new
        {
            entity.PartnerAccountId,
            entity.CustomerAccountId,
            entity.Status
        });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_callback_subscriptions_signing_key_version",
                "signing_key_version > 0");
            table.HasCheckConstraint(
                "ck_callback_subscriptions_secret_reference",
                "signing_secret_reference ~ '^callback:[0-9a-f]{32}$'");
            table.HasCheckConstraint(
                "ck_callback_subscriptions_revoked",
                "(status = 'Revoked') = (revoked_at IS NOT NULL)");
        });
    }
}

public sealed class ClientOnboardingCallbackDeliveryConfiguration
    : IEntityTypeConfiguration<ClientOnboardingCallbackDelivery>
{
    public void Configure(EntityTypeBuilder<ClientOnboardingCallbackDelivery> builder)
    {
        builder.ConfigureRoot("client_onboarding_callback_deliveries");
        builder.Property(entity => entity.EventType).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.State).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Ignore(entity => entity.SchemaVersion);
        builder.Property(entity => entity.Payload)
            .HasColumnType("jsonb")
            .HasMaxLength(ClientOnboardingCallbackDelivery.MaximumPayloadLength)
            .IsRequired();
        builder.Property(entity => entity.PayloadHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.CorrelationId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.MaxAttempts).IsRequired();
        builder.Property(entity => entity.FailureCode)
            .HasMaxLength(ClientOnboardingCallbackDelivery.MaximumFailureCodeLength);
        builder.Property(entity => entity.ClaimOwner).HasMaxLength(200);
        builder.Property(entity => entity.OccurredAt).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CallbackSubscription>()
            .WithMany()
            .HasForeignKey(entity => entity.SubscriptionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientOnboardingOrder>()
            .WithMany()
            .HasForeignKey(entity => entity.OnboardingOrderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => entity.EventId).IsUnique();
        builder.HasIndex(entity => new
        {
            entity.PartnerAccountId,
            entity.OnboardingOrderId,
            entity.Status,
            entity.CreatedAt
        });
        builder.HasIndex(entity => new
        {
            entity.Status,
            entity.NextAttemptAt,
            entity.ClaimExpiresAt,
            entity.CreatedAt
        });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_client_onboarding_callback_deliveries_payload_hash",
                "payload_hash ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint(
                "ck_client_onboarding_callback_deliveries_attempts",
                $"attempt_count >= 0 AND max_attempts > 0 AND max_attempts <= {ClientOnboardingCallbackDelivery.MaximumAttempts} AND attempt_count <= max_attempts");
            table.HasCheckConstraint(
                "ck_client_onboarding_callback_deliveries_claim",
                "(status = 'Processing') = (claim_owner IS NOT NULL AND claim_expires_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_client_onboarding_callback_deliveries_terminal",
                "(status = 'Delivered') = (delivered_at IS NOT NULL) "
                + "AND (status = 'DeadLettered') = (dead_lettered_at IS NOT NULL)");
        });
    }
}

public sealed class CustomerProvisioningProfileRevisionConfiguration
    : IEntityTypeConfiguration<CustomerProvisioningProfileRevision>
{
    public void Configure(EntityTypeBuilder<CustomerProvisioningProfileRevision> builder)
    {
        builder.ConfigureRoot("customer_provisioning_profile_revisions");
        builder.Property(entity => entity.Revision).IsRequired();
        builder.Property(entity => entity.ProfileHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.CreatedByActorId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.ApprovedByActorId).HasMaxLength(200);
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.OwnsOne<CustomerProvisioningProfile>(
            entity => entity.Profile,
            profile =>
            {
                profile.Property(value => value.SchemaVersion)
                    .HasColumnName("profile_schema_version")
                    .HasDefaultValue(1)
                    .IsRequired();
                profile.Property(value => value.FulfillmentMode)
                    .HasColumnName("profile_fulfillment_mode")
                    .HasConversion<string>()
                    .HasMaxLength(40)
                    .IsRequired();
                profile.Property(value => value.EventDeploymentMode)
                    .HasColumnName("profile_event_deployment_mode")
                    .HasConversion<string>()
                    .HasMaxLength(20)
                    .IsRequired();
                profile.Property(value => value.InfrastructurePlacement)
                    .HasColumnName("profile_infrastructure_placement")
                    .HasConversion<string>()
                    .HasMaxLength(40);
                profile.Property(value => value.ReleaseChannel)
                    .HasColumnName("profile_release_channel")
                    .HasConversion<string>()
                    .HasMaxLength(20);
                profile.Property(value => value.EventVersion)
                    .HasColumnName("profile_event_version")
                    .HasMaxLength(100);
                profile.Property(value => value.ResourceProfile)
                    .HasColumnName("profile_resource_profile")
                    .HasConversion<string>()
                    .HasMaxLength(20);
                profile.Property(value => value.KeycloakMode)
                    .HasColumnName("profile_keycloak_mode")
                    .HasConversion<string>()
                    .HasMaxLength(20);
                profile.Property(value => value.AuthorizationMode)
                    .HasColumnName("profile_authorization_mode")
                    .HasConversion<string>()
                    .HasMaxLength(30);
                profile.Property(value => value.StorageMode)
                    .HasColumnName("profile_storage_mode")
                    .HasConversion<string>()
                    .HasMaxLength(30);
                profile.Property(value => value.EmailMode)
                    .HasColumnName("profile_email_mode")
                    .HasConversion<string>()
                    .HasMaxLength(20);
                profile.Property(value => value.BackupProfile)
                    .HasColumnName("profile_backup_profile")
                    .HasConversion<string>()
                    .HasMaxLength(30);
                profile.Property(value => value.ProviderTenantCountCeiling)
                    .HasColumnName("profile_provider_tenant_count_ceiling");
                profile.OwnsOne<EventDomainSettings>(
                    value => value.Domains,
                    domains =>
                    {
                        domains.Property(value => value.PublicBaseUri)
                            .HasColumnName("profile_public_base_uri")
                            .HasConversion(ConfigurationConventions.UriConverter)
                            .HasMaxLength(2_048);
                        domains.Property(value => value.TenantHostname)
                            .HasColumnName("profile_tenant_hostname")
                            .HasMaxLength(253);
                        domains.Property(value => value.AdminHostname)
                            .HasColumnName("profile_admin_hostname")
                            .HasMaxLength(253);
                    });
                profile.Navigation(value => value.Domains).IsRequired(false);
                profile.Ignore(value => value.AllowedModules);
                profile.OwnsMany<EventModulePolicy>(
                    "_allowedModules",
                    modules =>
                    {
                        modules.ToTable("customer_provisioning_profile_modules");
                        modules.WithOwner().HasForeignKey("ProfileRevisionId");
                        modules.Property<Guid>("ProfileRevisionId")
                            .HasColumnName("profile_revision_id");
                        modules.Property(value => value.Key)
                            .HasColumnName("module_key")
                            .HasMaxLength(100)
                            .IsRequired();
                        modules.HasKey("ProfileRevisionId", nameof(EventModulePolicy.Key));
                    });
                profile.Navigation("_allowedModules")
                    .UsePropertyAccessMode(PropertyAccessMode.Field);
                profile.OwnsOne<EventTenantProvisioningDefaults>(
                    value => value.TenantDefaults,
                    defaults =>
                    {
                        defaults.Property(value => value.PlanKey)
                            .HasColumnName("profile_tenant_plan_key")
                            .HasMaxLength(100);
                        defaults.Property(value => value.PlanVersionId)
                            .HasColumnName("profile_tenant_plan_version_id");
                        defaults.Property(value => value.Subdomain)
                            .HasColumnName("profile_tenant_subdomain")
                            .HasMaxLength(100);
                        defaults.Property(value => value.CustomDomain)
                            .HasColumnName("profile_tenant_custom_domain")
                            .HasMaxLength(253);
                        defaults.Property(value => value.BrandingDisplayName)
                            .HasColumnName("profile_tenant_branding_display_name")
                            .HasMaxLength(200);
                        defaults.Property(value => value.BrandingLogoUrl)
                            .HasColumnName("profile_tenant_branding_logo_url")
                            .HasConversion(ConfigurationConventions.NullableUriConverter)
                            .HasMaxLength(2_048);
                        defaults.Property(value => value.BrandingFaviconUrl)
                            .HasColumnName("profile_tenant_branding_favicon_url")
                            .HasConversion(ConfigurationConventions.NullableUriConverter)
                            .HasMaxLength(2_048);
                        defaults.Property(value => value.BrandingCustomCssUrl)
                            .HasColumnName("profile_tenant_branding_custom_css_url")
                            .HasConversion(ConfigurationConventions.NullableUriConverter)
                            .HasMaxLength(2_048);
                        defaults.Ignore(value => value.QuotaPolicies);
                        defaults.OwnsMany<EventTenantQuotaPolicy>(
                            "_quotaPolicies",
                            quotas =>
                            {
                                quotas.ToTable("customer_provisioning_profile_quota_policies");
                                quotas.WithOwner().HasForeignKey("ProfileRevisionId");
                                quotas.Property<Guid>("ProfileRevisionId")
                                    .HasColumnName("profile_revision_id");
                                quotas.Property(value => value.Key)
                                    .HasColumnName("quota_key")
                                    .HasMaxLength(100)
                                    .IsRequired();
                                quotas.Property(value => value.DefaultLimit)
                                    .HasColumnName("default_limit")
                                    .IsRequired();
                                quotas.Property(value => value.MaximumLimit)
                                    .HasColumnName("maximum_limit")
                                    .IsRequired();
                                quotas.HasKey("ProfileRevisionId", nameof(EventTenantQuotaPolicy.Key));
                                quotas.ToTable(table => table.HasCheckConstraint(
                                    "ck_customer_profile_quota_policy_limits",
                                    "default_limit >= 0 AND maximum_limit >= default_limit"));
                            });
                        defaults.Navigation("_quotaPolicies")
                            .UsePropertyAccessMode(PropertyAccessMode.Field);
                        defaults.Ignore(value => value.InitialSettings);
                        defaults.OwnsMany<EventTenantInitialSetting>(
                            "_initialSettings",
                            settings =>
                            {
                                settings.ToTable("customer_provisioning_profile_initial_settings");
                                settings.WithOwner().HasForeignKey("ProfileRevisionId");
                                settings.Property<Guid>("ProfileRevisionId")
                                    .HasColumnName("profile_revision_id");
                                settings.Property(value => value.Key)
                                    .HasColumnName("setting_key")
                                    .HasMaxLength(100)
                                    .IsRequired();
                                settings.Property(value => value.ValueKind)
                                    .HasColumnName("value_kind")
                                    .HasConversion<string>()
                                    .HasMaxLength(20)
                                    .IsRequired();
                                settings.Property(value => value.Value)
                                    .HasColumnName("value")
                                    .HasMaxLength(500)
                                    .IsRequired();
                                settings.HasKey("ProfileRevisionId", nameof(EventTenantInitialSetting.Key));
                            });
                        defaults.Navigation("_initialSettings")
                            .UsePropertyAccessMode(PropertyAccessMode.Field);
                    });
                profile.Navigation(value => value.TenantDefaults).IsRequired(false);
                profile.OwnsOne<CustomerProvisioningSecretReferences>(
                    value => value.Secrets,
                    secrets =>
                    {
                        secrets.Property(value => value.DatabaseCredentials)
                            .HasColumnName("profile_database_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.SetupToken)
                            .HasColumnName("profile_setup_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.KeycloakClientSecret)
                            .HasColumnName("profile_keycloak_client_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.KeycloakAdmin)
                            .HasColumnName("profile_keycloak_admin_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.KeycloakDatabase)
                            .HasColumnName("profile_keycloak_database_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.ObjectStorage)
                            .HasColumnName("profile_object_storage_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.Smtp)
                            .HasColumnName("profile_smtp_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.Redis)
                            .HasColumnName("profile_redis_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.Authorization)
                            .HasColumnName("profile_authorization_secret_ref")
                            .HasMaxLength(500);
                    });
                profile.Navigation(value => value.Secrets).IsRequired(false);
            });
        builder.Navigation(entity => entity.Profile).IsRequired();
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
            .HasForeignKey(entity => entity.BasedOnRevisionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new
        {
            entity.PartnerAccountId,
            entity.CustomerAccountId,
            entity.Revision
        }).IsUnique();
        builder.HasIndex(entity => new { entity.CustomerAccountId, entity.Status });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_customer_provisioning_profile_revisions_revision",
                "revision > 0");
            table.HasCheckConstraint(
                "ck_customer_provisioning_profile_revisions_hash",
                "profile_hash ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint(
                "ck_customer_provisioning_profile_revisions_approval",
                "(status = 'Approved') = (approved_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_customer_provisioning_profile_revisions_approval_actor",
                "profile_schema_version = 1 OR "
                + "((status = 'Approved') = (approved_by_actor_id IS NOT NULL))");
            table.HasCheckConstraint(
                "ck_customer_provisioning_profile_revisions_schema",
                "profile_schema_version IN (1, 2)");
            table.HasCheckConstraint(
                "ck_customer_provisioning_profile_revisions_axes",
                "(profile_schema_version = 1) OR "
                + "(profile_fulfillment_mode = 'DedicatedInstance' "
                + "AND profile_infrastructure_placement IS NOT NULL "
                + "AND profile_release_channel IS NOT NULL "
                + "AND profile_event_version IS NOT NULL "
                + "AND profile_resource_profile IS NOT NULL "
                + "AND profile_keycloak_mode IS NOT NULL "
                + "AND profile_authorization_mode IS NOT NULL "
                + "AND profile_storage_mode IS NOT NULL "
                + "AND profile_email_mode IS NOT NULL "
                + "AND profile_backup_profile IS NOT NULL "
                + "AND profile_database_secret_ref IS NOT NULL "
                + "AND profile_setup_secret_ref IS NOT NULL "
                + "AND profile_keycloak_client_secret_ref IS NOT NULL "
                + "AND profile_public_base_uri IS NOT NULL "
                + "AND profile_tenant_hostname IS NOT NULL "
                + "AND profile_provider_tenant_count_ceiling IS NULL "
                + "AND profile_tenant_plan_key IS NULL) OR "
                + "(profile_fulfillment_mode = 'TenantInExistingInstance' "
                + "AND profile_event_deployment_mode = 'MultiTenant' "
                + "AND profile_infrastructure_placement IS NULL "
                + "AND profile_release_channel IS NULL "
                + "AND profile_event_version IS NULL "
                + "AND profile_resource_profile IS NULL "
                + "AND profile_keycloak_mode IS NULL "
                + "AND profile_authorization_mode IS NULL "
                + "AND profile_storage_mode IS NULL "
                + "AND profile_email_mode IS NULL "
                + "AND profile_backup_profile IS NULL "
                + "AND profile_database_secret_ref IS NULL "
                + "AND profile_setup_secret_ref IS NULL "
                + "AND profile_keycloak_client_secret_ref IS NULL "
                + "AND profile_public_base_uri IS NULL "
                + "AND profile_tenant_hostname IS NULL "
                + "AND profile_provider_tenant_count_ceiling BETWEEN 1 AND 100000 "
                + "AND profile_tenant_plan_key IS NOT NULL "
                + "AND profile_tenant_plan_version_id IS NOT NULL)");
        });
    }
}

public sealed class ManagedTenantBindingConfiguration
    : IEntityTypeConfiguration<ManagedTenantBinding>
{
    public void Configure(EntityTypeBuilder<ManagedTenantBinding> builder)
    {
        builder.ConfigureRoot("managed_tenant_bindings");
        builder.Property(entity => entity.TenantSlug).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.LastObservedAt).IsRequired();
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ManagedEventInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProvisioningOperation>()
            .WithMany()
            .HasForeignKey(entity => entity.ProvisioningOperationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.ManagedEventInstanceId, entity.EventTenantId }).IsUnique();
        builder.HasIndex(entity => entity.ProvisioningOperationId).IsUnique();
        builder.HasIndex(entity => new { entity.CustomerAccountId, entity.Status });
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_managed_tenant_bindings_freshness",
            "last_observed_at >= created_at"));
    }
}

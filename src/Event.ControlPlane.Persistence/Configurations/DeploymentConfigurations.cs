// ABOUTME: Maps deployment desired state and managed-instance trust state explicitly.
// ABOUTME: Keeps cross-aggregate deletion restrictive and one instance bound to one deployment.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class EventDeploymentConfiguration : IEntityTypeConfiguration<EventDeployment>
{
    public void Configure(EntityTypeBuilder<EventDeployment> builder)
    {
        builder.ConfigureRoot("event_deployments");
        builder.Property(entity => entity.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.DesiredStateVersion).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.OwnsOne<EventDeploymentSpecification>(
            entity => entity.DesiredState,
            specification =>
            {
                specification.Property(value => value.SchemaVersion)
                    .HasColumnName("desired_schema_version")
                    .IsRequired();
                specification.Property(value => value.EventDeploymentMode)
                    .HasColumnName("desired_event_deployment_mode")
                    .HasConversion<string>()
                    .HasMaxLength(20)
                    .IsRequired();
                specification.Property(value => value.InfrastructurePlacement)
                    .HasColumnName("desired_infrastructure_placement")
                    .HasConversion<string>()
                    .HasMaxLength(40)
                    .IsRequired();
                specification.Property(value => value.ReleaseChannel)
                    .HasColumnName("desired_release_channel")
                    .HasConversion<string>()
                    .HasMaxLength(20)
                    .IsRequired();
                specification.Property(value => value.EventVersion)
                    .HasColumnName("desired_event_version")
                    .HasMaxLength(100)
                    .IsRequired();
                specification.Property(value => value.TargetServerUuid)
                    .HasColumnName("desired_target_server_uuid")
                    .HasMaxLength(200)
                    .IsRequired();
                specification.Property(value => value.ExistingProjectUuid)
                    .HasColumnName("desired_existing_project_uuid")
                    .HasMaxLength(200);
                specification.Property(value => value.ResourceProfile)
                    .HasColumnName("desired_resource_profile")
                    .HasConversion<string>()
                    .HasMaxLength(20)
                    .IsRequired();
                specification.Property(value => value.BackupProfile)
                    .HasColumnName("desired_backup_profile")
                    .HasConversion<string>()
                    .HasMaxLength(30)
                    .IsRequired();
                specification.OwnsOne<EventDomainSettings>(
                    value => value.Domains,
                    domains =>
                    {
                        domains.Property(value => value.PublicBaseUri)
                            .HasColumnName("desired_public_base_uri")
                            .HasConversion(ConfigurationConventions.UriConverter)
                            .HasMaxLength(2_048)
                            .IsRequired();
                        domains.Property(value => value.TenantHostname)
                            .HasColumnName("desired_tenant_hostname")
                            .HasMaxLength(253)
                            .IsRequired();
                        domains.Property(value => value.AdminHostname)
                            .HasColumnName("desired_admin_hostname")
                            .HasMaxLength(253);
                    });
                specification.OwnsOne<EventIdentitySettings>(
                    value => value.Identity,
                    identity =>
                    {
                        identity.Property(value => value.Mode)
                            .HasColumnName("desired_keycloak_mode")
                            .HasConversion<string>()
                            .HasMaxLength(20)
                            .IsRequired();
                        identity.Property(value => value.ExternalEndpoint)
                            .HasColumnName("desired_keycloak_endpoint")
                            .HasConversion(ConfigurationConventions.NullableUriConverter)
                            .HasMaxLength(2_048);
                        identity.Property(value => value.ExternalRealm)
                            .HasColumnName("desired_keycloak_realm")
                            .HasMaxLength(100);
                    });
                specification.OwnsOne<EventStorageSettings>(
                    value => value.Storage,
                    storage =>
                    {
                        storage.Property(value => value.Mode)
                            .HasColumnName("desired_storage_mode")
                            .HasConversion<string>()
                            .HasMaxLength(30)
                            .IsRequired();
                        storage.Property(value => value.ExternalEndpoint)
                            .HasColumnName("desired_storage_endpoint")
                            .HasConversion(ConfigurationConventions.NullableUriConverter)
                            .HasMaxLength(2_048);
                    });
                specification.OwnsOne<EventEmailSettings>(
                    value => value.Email,
                    email =>
                    {
                        email.Property(value => value.Mode)
                            .HasColumnName("desired_email_mode")
                            .HasConversion<string>()
                            .HasMaxLength(20)
                            .IsRequired();
                        email.Property(value => value.Host)
                            .HasColumnName("desired_smtp_host")
                            .HasMaxLength(253);
                        email.Property(value => value.Port)
                            .HasColumnName("desired_smtp_port");
                    });
                specification.OwnsOne<EventSecretReferences>(
                    value => value.Secrets,
                    secrets =>
                    {
                        secrets.Property(value => value.DatabaseCredentials)
                            .HasColumnName("desired_database_secret_ref")
                            .HasMaxLength(500)
                            .IsRequired();
                        secrets.Property(value => value.SetupToken)
                            .HasColumnName("desired_setup_secret_ref")
                            .HasMaxLength(500)
                            .IsRequired();
                        secrets.Property(value => value.KeycloakClientSecret)
                            .HasColumnName("desired_keycloak_client_secret_ref")
                            .HasMaxLength(500)
                            .IsRequired();
                        secrets.Property(value => value.KeycloakAdmin)
                            .HasColumnName("desired_keycloak_admin_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.KeycloakDatabase)
                            .HasColumnName("desired_keycloak_database_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.ObjectStorage)
                            .HasColumnName("desired_object_storage_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.Smtp)
                            .HasColumnName("desired_smtp_secret_ref")
                            .HasMaxLength(500);
                        secrets.Property(value => value.Redis)
                            .HasColumnName("desired_redis_secret_ref")
                            .HasMaxLength(500);
                    });
            });
        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InfrastructureConnection>()
            .WithMany()
            .HasForeignKey(entity => entity.InfrastructureConnectionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.CustomerAccountId, entity.DisplayName }).IsUnique();
        builder.HasIndex(entity => new { entity.InfrastructureConnectionId, entity.Status });
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_event_deployments_desired_state_version",
            "desired_state_version > 0"));
    }
}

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

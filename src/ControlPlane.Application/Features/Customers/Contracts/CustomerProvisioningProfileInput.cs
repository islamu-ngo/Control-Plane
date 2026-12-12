// ABOUTME: Defines the complete closed input contract for a customer provisioning profile.
// ABOUTME: Preserves dedicated-instance and tenant-in-instance policy fields unchanged.

using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Onboarding;

namespace ControlPlane.Application.Features.Customers;

public sealed record CustomerProvisioningProfileInput(
    int SchemaVersion,
    ClientFulfillmentMode FulfillmentMode,
    EventDeploymentMode EventDeploymentMode,
    InfrastructurePlacement? InfrastructurePlacement,
    EventReleaseChannel? ReleaseChannel,
    string? EventVersion,
    EventResourceProfile? ResourceProfile,
    EventKeycloakMode? KeycloakMode,
    EventAuthorizationMode? AuthorizationMode,
    CustomerProvisioningStorageMode? StorageMode,
    EventEmailMode? EmailMode,
    EventBackupProfile? BackupProfile,
    CustomerProvisioningDomainsInput? Domains,
    IReadOnlyList<string?>? AllowedModuleKeys,
    int? ProviderTenantCountCeiling,
    CustomerTenantProvisioningDefaultsInput? TenantDefaults,
    CustomerProvisioningSecretReferencesInput? Secrets);

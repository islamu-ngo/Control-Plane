// ABOUTME: Defines immutable per-customer provisioning choices as a closed typed revision.
// ABOUTME: Keeps tenant fulfillment free of dedicated infrastructure settings and stores only secret references.

using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

public sealed record CustomerProvisioningProfile
{
    public const int CurrentSchemaVersion = 2;

    private readonly List<EventModulePolicy> _allowedModules = [];

    private CustomerProvisioningProfile()
    {
        SchemaVersion = 1;
    }

    private CustomerProvisioningProfile(
        ClientFulfillmentMode fulfillmentMode,
        EventDeploymentMode eventDeploymentMode,
        InfrastructurePlacement? infrastructurePlacement,
        EventReleaseChannel? releaseChannel,
        string? eventVersion,
        EventResourceProfile? resourceProfile,
        EventKeycloakMode? keycloakMode,
        EventAuthorizationMode? authorizationMode,
        CustomerProvisioningStorageMode? storageMode,
        EventEmailMode? emailMode,
        EventBackupProfile? backupProfile,
        CustomerProvisioningSecretReferences? secrets,
        EventDomainSettings? domains,
        IEnumerable<EventModulePolicy> allowedModules,
        int? providerTenantCountCeiling,
        EventTenantProvisioningDefaults? tenantDefaults)
    {
        ClientFulfillmentCompatibility.Validate(
            fulfillmentMode,
            eventDeploymentMode,
            infrastructurePlacement);

        if (fulfillmentMode == ClientFulfillmentMode.DedicatedInstance)
        {
            if (releaseChannel is null
                || resourceProfile is null
                || keycloakMode is null
                || authorizationMode is null
                || storageMode is null
                || emailMode is null
                || backupProfile is null
                || secrets is null
                || domains is null
                || !Enum.IsDefined(releaseChannel.Value)
                || !Enum.IsDefined(resourceProfile.Value)
                || !Enum.IsDefined(keycloakMode.Value)
                || !Enum.IsDefined(authorizationMode.Value)
                || !Enum.IsDefined(storageMode.Value)
                || !Enum.IsDefined(emailMode.Value)
                || !Enum.IsDefined(backupProfile.Value)
                || storageMode == CustomerProvisioningStorageMode.S3Compatible)
            {
                throw new ArgumentException("A dedicated profile requires every closed deployment choice.");
            }

            if (providerTenantCountCeiling is not null || tenantDefaults is not null)
            {
                throw new ArgumentException("Dedicated profiles cannot include tenant-in-existing defaults.");
            }

            EventVersion = SpecificationGuard.EventVersion(eventVersion!);
            ValidateDedicatedDomains(eventDeploymentMode, domains);
            ValidateDeploymentSecrets(
                keycloakMode.Value,
                storageMode.Value,
                emailMode.Value,
                secrets);
            ValidateAuthorizationSecrets(authorizationMode.Value, secrets);
        }
        else if (releaseChannel is not null
            || eventVersion is not null
            || resourceProfile is not null
            || keycloakMode is not null
            || authorizationMode is not null
            || storageMode is not null
            || emailMode is not null
            || backupProfile is not null
            || secrets is not null
            || domains is not null)
        {
            throw new ArgumentException("Tenant fulfillment inherits the target instance deployment profile.");
        }
        else if (providerTenantCountCeiling is < 1 or > 100_000 || tenantDefaults is null)
        {
            throw new ArgumentException(
                "Tenant fulfillment requires bounded provider capacity and exact Event tenant defaults.");
        }

        SchemaVersion = CurrentSchemaVersion;
        FulfillmentMode = fulfillmentMode;
        EventDeploymentMode = eventDeploymentMode;
        InfrastructurePlacement = infrastructurePlacement;
        ReleaseChannel = releaseChannel;
        ResourceProfile = resourceProfile;
        KeycloakMode = keycloakMode;
        AuthorizationMode = authorizationMode;
        StorageMode = storageMode;
        EmailMode = emailMode;
        BackupProfile = backupProfile;
        Secrets = secrets;
        Domains = domains;
        ProviderTenantCountCeiling = providerTenantCountCeiling;
        TenantDefaults = tenantDefaults;
        _allowedModules.AddRange(NormalizeModules(allowedModules));
    }

    public int SchemaVersion { get; }
    public ClientFulfillmentMode FulfillmentMode { get; }
    public EventDeploymentMode EventDeploymentMode { get; }
    public InfrastructurePlacement? InfrastructurePlacement { get; }
    public EventReleaseChannel? ReleaseChannel { get; }
    public string? EventVersion { get; }
    public EventResourceProfile? ResourceProfile { get; }
    public EventKeycloakMode? KeycloakMode { get; }
    public EventAuthorizationMode? AuthorizationMode { get; }
    public CustomerProvisioningStorageMode? StorageMode { get; }
    public EventEmailMode? EmailMode { get; }
    public EventBackupProfile? BackupProfile { get; }
    public CustomerProvisioningSecretReferences? Secrets { get; }
    public EventDomainSettings? Domains { get; }
    public IReadOnlyList<EventModulePolicy> AllowedModules => _allowedModules.AsReadOnly();
    public int? ProviderTenantCountCeiling { get; }
    public EventTenantProvisioningDefaults? TenantDefaults { get; }

    public static CustomerProvisioningProfile ForDedicatedInstance(
        InfrastructurePlacement infrastructurePlacement,
        EventReleaseChannel releaseChannel,
        string eventVersion,
        EventResourceProfile resourceProfile,
        EventKeycloakMode keycloakMode,
        EventAuthorizationMode authorizationMode,
        CustomerProvisioningStorageMode storageMode,
        EventEmailMode emailMode,
        EventBackupProfile backupProfile,
        CustomerProvisioningSecretReferences secrets,
        EventDomainSettings domains,
        IEnumerable<EventModulePolicy> allowedModules,
        EventDeploymentMode eventDeploymentMode = EventDeploymentMode.SingleTenant) =>
        new(
            ClientFulfillmentMode.DedicatedInstance,
            eventDeploymentMode,
            infrastructurePlacement,
            releaseChannel,
            eventVersion,
            resourceProfile,
            keycloakMode,
            authorizationMode,
            storageMode,
            emailMode,
            backupProfile,
            secrets,
            domains,
            allowedModules,
            null,
            null);

    public static CustomerProvisioningProfile ForTenantInExistingInstance(
        int providerTenantCountCeiling,
        EventTenantProvisioningDefaults tenantDefaults,
        IEnumerable<EventModulePolicy> allowedModules) =>
        new(
            ClientFulfillmentMode.TenantInExistingInstance,
            EventDeploymentMode.MultiTenant,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            allowedModules,
            providerTenantCountCeiling,
            tenantDefaults);

    internal CustomerProvisioningProfile DeepCopy()
    {
        var modules = AllowedModules.Select(module => EventModulePolicy.Create(module.Key));
        if (FulfillmentMode == ClientFulfillmentMode.TenantInExistingInstance)
        {
            var defaults = TenantDefaults!;
            return ForTenantInExistingInstance(
                ProviderTenantCountCeiling!.Value,
                EventTenantProvisioningDefaults.Create(
                    defaults.PlanKey,
                    defaults.PlanVersionId,
                    defaults.QuotaPolicies.Select(quota => EventTenantQuotaPolicy.Create(
                        quota.Key,
                        quota.DefaultLimit,
                        quota.MaximumLimit)),
                    defaults.Subdomain,
                    defaults.CustomDomain,
                    defaults.BrandingDisplayName,
                    CopyUri(defaults.BrandingLogoUrl),
                    CopyUri(defaults.BrandingFaviconUrl),
                    CopyUri(defaults.BrandingCustomCssUrl),
                    defaults.InitialSettings.Select(setting => EventTenantInitialSetting.Create(
                        setting.Key,
                        setting.ValueKind,
                        setting.Value))),
                modules);
        }

        var secrets = Secrets!;
        var domains = Domains!;
        return ForDedicatedInstance(
            InfrastructurePlacement!.Value,
            ReleaseChannel!.Value,
            EventVersion!,
            ResourceProfile!.Value,
            KeycloakMode!.Value,
            AuthorizationMode!.Value,
            StorageMode!.Value,
            EmailMode!.Value,
            BackupProfile!.Value,
            CustomerProvisioningSecretReferences.Create(
                secrets.DatabaseCredentials,
                secrets.SetupToken,
                secrets.KeycloakClientSecret,
                secrets.KeycloakAdmin,
                secrets.KeycloakDatabase,
                secrets.ObjectStorage,
                secrets.Smtp,
                secrets.Redis,
                secrets.Authorization),
            EventDomainSettings.Create(
                CopyUri(domains.PublicBaseUri)!,
                domains.TenantHostname,
                domains.AdminHostname),
            modules,
            EventDeploymentMode);
    }

    private static IReadOnlyList<EventModulePolicy> NormalizeModules(
        IEnumerable<EventModulePolicy> allowedModules)
    {
        ArgumentNullException.ThrowIfNull(allowedModules);
        var modules = allowedModules.ToArray();
        if (modules.Length > 64
            || modules.Any(module => module is null)
            || modules.Select(module => module.Key).Distinct(StringComparer.Ordinal).Count() != modules.Length)
        {
            throw new ArgumentException(
                "A profile can contain no more than 64 unique module references.",
                nameof(allowedModules));
        }

        return modules.OrderBy(module => module.Key, StringComparer.Ordinal).ToArray();
    }

    private static Uri? CopyUri(Uri? value) =>
        value is null ? null : new Uri(value.AbsoluteUri, UriKind.Absolute);

    private static void ValidateDedicatedDomains(
        EventDeploymentMode eventDeploymentMode,
        EventDomainSettings domains)
    {
        if (domains.PublicBaseUri.AbsoluteUri.Length > 2_048)
        {
            throw new ArgumentException("Public base URLs cannot exceed 2048 characters.", nameof(domains));
        }

        var wildcard = domains.TenantHostname.StartsWith("*.", StringComparison.Ordinal);
        if (eventDeploymentMode == EventDeploymentMode.MultiTenant != wildcard)
        {
            throw new ArgumentException(
                "MultiTenant dedicated profiles require a wildcard tenant hostname; SingleTenant profiles forbid it.",
                nameof(domains));
        }
    }

    private static void ValidateAuthorizationSecrets(
        EventAuthorizationMode authorizationMode,
        CustomerProvisioningSecretReferences secrets)
    {
        if ((authorizationMode == EventAuthorizationMode.ExternalCerbos)
            != (secrets.Authorization is not null))
        {
            throw new ArgumentException(
                "External Cerbos authorization requires exactly one opaque authorization secret reference.",
                nameof(secrets));
        }
    }

    private static void ValidateDeploymentSecrets(
        EventKeycloakMode keycloakMode,
        CustomerProvisioningStorageMode storageMode,
        EventEmailMode emailMode,
        CustomerProvisioningSecretReferences secrets)
    {
        var managedKeycloak = keycloakMode == EventKeycloakMode.Managed;
        if (managedKeycloak != (secrets.KeycloakAdmin is not null)
            || managedKeycloak != (secrets.KeycloakDatabase is not null)
            || (storageMode != CustomerProvisioningStorageMode.LocalPersistent)
                != (secrets.ObjectStorage is not null)
            || (emailMode == EventEmailMode.ExternalSmtp) != (secrets.Smtp is not null))
        {
            throw new ArgumentException(
                "Secret references do not match the selected deployment modes.",
                nameof(secrets));
        }
    }
}

public enum CustomerProvisioningProfileRevisionStatus
{
    Draft,
    Approved
}

public sealed class CustomerProvisioningProfileRevision
{
    private CustomerProvisioningProfileRevision()
    {
        Profile = null!;
        ProfileHash = null!;
        CreatedByActorId = null!;
    }

    private CustomerProvisioningProfileRevision(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        long revision,
        Guid? basedOnRevisionId,
        CustomerProvisioningProfile profile,
        string createdByActorId,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        if (revision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(revision));
        }

        Revision = revision;
        BasedOnRevisionId = basedOnRevisionId is null
            ? null
            : DomainIdentity.RequireVersion7(basedOnRevisionId.Value, nameof(basedOnRevisionId));
        Profile = (profile ?? throw new ArgumentNullException(nameof(profile))).DeepCopy();
        if (Profile.SchemaVersion != CustomerProvisioningProfile.CurrentSchemaVersion)
        {
            throw new ArgumentException("New revisions require the current profile schema.", nameof(profile));
        }

        ProfileHash = CustomerProvisioningProfileCanonicalizer.Canonicalize(Profile).Hash;
        CreatedByActorId = DomainGuard.Required(createdByActorId, 200, nameof(createdByActorId));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        Status = CustomerProvisioningProfileRevisionStatus.Draft;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public long Revision { get; }
    public Guid? BasedOnRevisionId { get; }
    public CustomerProvisioningProfile Profile { get; }
    public string ProfileHash { get; }
    public string CreatedByActorId { get; }
    public CustomerProvisioningProfileRevisionStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? ApprovedByActorId { get; private set; }

    public static CustomerProvisioningProfileRevision CreateDraft(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        long revision,
        CustomerProvisioningProfile profile,
        string createdByActorId,
        DateTimeOffset createdAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            revision,
            null,
            profile,
            createdByActorId,
            createdAt);

    public CustomerProvisioningProfileRevision CloneDraft(
        Guid id,
        long revision,
        CustomerProvisioningProfile? replacementProfile,
        string createdByActorId,
        DateTimeOffset createdAt)
    {
        if (revision <= Revision)
        {
            throw new ArgumentOutOfRangeException(nameof(revision));
        }

        UtcTime.RequireNotBefore(createdAt, CreatedAt, nameof(createdAt));
        return new(
            id,
            PartnerAccountId,
            CustomerAccountId,
            revision,
            Id,
            replacementProfile ?? Profile,
            createdByActorId,
            createdAt);
    }

    public void Approve(
        string expectedProfileHash,
        string approvedByActorId,
        DateTimeOffset approvedAt)
    {
        if (!string.Equals(ProfileHash, expectedProfileHash, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The approval hash does not match this profile revision.");
        }

        UtcTime.RequireNotBefore(approvedAt, CreatedAt, nameof(approvedAt));
        if (Status == CustomerProvisioningProfileRevisionStatus.Approved)
        {
            return;
        }

        Status = CustomerProvisioningProfileRevisionStatus.Approved;
        ApprovedByActorId = DomainGuard.Required(
            approvedByActorId,
            200,
            nameof(approvedByActorId));
        ApprovedAt = approvedAt;
    }
}

// ABOUTME: Governs immutable customer provisioning profile revisions within the active partner boundary.
// ABOUTME: Creates, clones, reads, and hash-approves only closed typed policy snapshots with atomic audit evidence.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Onboarding;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Customers;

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

public sealed record CustomerProvisioningDomainsInput(
    Uri PublicBaseUri,
    string TenantHostname,
    string? AdminHostname);

public sealed record CustomerProvisioningSecretReferencesInput(
    string DatabaseCredentials,
    string SetupToken,
    string KeycloakClientSecret,
    string? KeycloakAdmin,
    string? KeycloakDatabase,
    string? ObjectStorage,
    string? Smtp,
    string? Redis,
    string? Authorization);

public sealed record CustomerTenantProvisioningDefaultsInput(
    string PlanKey,
    Guid PlanVersionId,
    IReadOnlyList<CustomerTenantQuotaPolicyInput?>? QuotaPolicies,
    string? Subdomain,
    string? CustomDomain,
    string? BrandingDisplayName,
    Uri? BrandingLogoUrl,
    Uri? BrandingFaviconUrl,
    Uri? BrandingCustomCssUrl,
    IReadOnlyList<CustomerTenantInitialSettingInput?>? InitialSettings);

public sealed record CustomerTenantQuotaPolicyInput(
    string Key,
    long DefaultLimit,
    long MaximumLimit);

public sealed record CustomerTenantInitialSettingInput(
    string Key,
    EventTenantSettingValueKind ValueKind,
    string Value);

public sealed record CustomerProvisioningProfileRevisionView(
    Guid Id,
    Guid PartnerAccountId,
    Guid CustomerAccountId,
    long Revision,
    Guid? BasedOnRevisionId,
    CustomerProvisioningProfile Profile,
    string ProfileHash,
    CustomerProvisioningProfileRevisionStatus Status,
    string CreatedByActorId,
    DateTimeOffset CreatedAt,
    string? ApprovedByActorId,
    DateTimeOffset? ApprovedAt)
{
    internal static CustomerProvisioningProfileRevisionView From(
        CustomerProvisioningProfileRevision revision) =>
        new(
            revision.Id,
            revision.PartnerAccountId,
            revision.CustomerAccountId,
            revision.Revision,
            revision.BasedOnRevisionId,
            revision.Profile,
            revision.ProfileHash,
            revision.Status,
            revision.CreatedByActorId,
            revision.CreatedAt,
            revision.ApprovedByActorId,
            revision.ApprovedAt);
}

public sealed record CreateCustomerProvisioningProfileCommand(
    Guid CustomerAccountId,
    CustomerProvisioningProfileInput? Profile)
    : IRequest<CommandResult<CustomerProvisioningProfileRevisionView>>, IAuthorizedRequest;

public sealed record CloneCustomerProvisioningProfileCommand(
    Guid CustomerAccountId,
    long SourceRevision,
    string ExpectedSourceProfileHash,
    CustomerProvisioningProfileInput? ReplacementProfile)
    : IRequest<CommandResult<CustomerProvisioningProfileRevisionView>>, IAuthorizedRequest;

public sealed record ApproveCustomerProvisioningProfileCommand(
    Guid CustomerAccountId,
    long Revision,
    string ExpectedProfileHash)
    : IRequest<CommandResult<CustomerProvisioningProfileRevisionView>>, IAuthorizedRequest;

public sealed record GetCustomerProvisioningProfileQuery(
    Guid CustomerAccountId,
    long Revision)
    : IRequest<CommandResult<CustomerProvisioningProfileRevisionView>>, IAuthorizedRequest;

public sealed record ListCustomerProvisioningProfilesQuery(Guid CustomerAccountId)
    : IRequest<CommandResult<IReadOnlyList<CustomerProvisioningProfileRevisionView>>>, IAuthorizedRequest;

public sealed class CustomerProvisioningProfileCommandHandler(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    ICustomerProvisioningProfileRevisionRepository revisions,
    ControlPlaneCapacityPolicyService capacity,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IAuditWriter auditWriter)
    : IRequestHandler<CreateCustomerProvisioningProfileCommand, CommandResult<CustomerProvisioningProfileRevisionView>>,
      IRequestHandler<CloneCustomerProvisioningProfileCommand, CommandResult<CustomerProvisioningProfileRevisionView>>,
      IRequestHandler<ApproveCustomerProvisioningProfileCommand, CommandResult<CustomerProvisioningProfileRevisionView>>,
      IRequestHandler<GetCustomerProvisioningProfileQuery, CommandResult<CustomerProvisioningProfileRevisionView>>,
      IRequestHandler<ListCustomerProvisioningProfilesQuery, CommandResult<IReadOnlyList<CustomerProvisioningProfileRevisionView>>>
{
    public async Task<CommandResult<CustomerProvisioningProfileRevisionView>> Handle(
        CreateCustomerProvisioningProfileCommand request,
        CancellationToken cancellationToken)
    {
        await new CreateCustomerProvisioningProfileCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var profile = CreateProfile(request.Profile!);
        if (!profile.IsSuccess)
        {
            return Failed(profile.Error!);
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var owner = await GetOwnerAsync(request.CustomerAccountId, transactionCancellationToken);
                if (!owner.IsSuccess)
                {
                    return Failed(owner.Error!);
                }

                owner = await LockAndReloadOwnerAsync(owner.Value!, transactionCancellationToken);
                if (!owner.IsSuccess)
                {
                    return Failed(owner.Error!);
                }

                if (owner.Value!.Customer.Status != AccountStatus.Active)
                {
                    return CustomerArchived();
                }

                var capacityError = await capacity.CheckProviderProfileCapacityAsync(
                    owner.Value.Partner,
                    owner.Value.Customer.Id,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    return Failed(capacityError);
                }

                if (await revisions.GetLatestAsync(
                        owner.Value!.Partner.Id,
                        owner.Value.Customer.Id,
                        transactionCancellationToken) is not null)
                {
                    return Failed(new ApplicationError(
                        "customer_profile_already_exists",
                        ApplicationErrorCategory.Conflict,
                        "The customer already has a provisioning profile revision."));
                }

                var now = clock.UtcNow;
                var revision = CustomerProvisioningProfileRevision.CreateDraft(
                    uuidGenerator.New(),
                    owner.Value.Partner.Id,
                    owner.Value.Customer.Id,
                    1,
                    profile.Value!,
                    currentActor.Subject!,
                    now);
                if (!await revisions.TryAddAsync(revision, transactionCancellationToken))
                {
                    return RevisionConflict();
                }

                await AppendAuditAsync("customer-profile.created", revision, now, transactionCancellationToken);
                return Succeeded(revision);
            },
            cancellationToken);
    }

    public async Task<CommandResult<CustomerProvisioningProfileRevisionView>> Handle(
        CloneCustomerProvisioningProfileCommand request,
        CancellationToken cancellationToken)
    {
        await new CloneCustomerProvisioningProfileCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        CommandResult<CustomerProvisioningProfile>? replacement = request.ReplacementProfile is null
            ? null
            : CreateProfile(request.ReplacementProfile);
        if (replacement is { IsSuccess: false })
        {
            return Failed(replacement.Error!);
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var owner = await GetOwnerAsync(request.CustomerAccountId, transactionCancellationToken);
                if (!owner.IsSuccess)
                {
                    return Failed(owner.Error!);
                }

                owner = await LockAndReloadOwnerAsync(owner.Value!, transactionCancellationToken);
                if (!owner.IsSuccess)
                {
                    return Failed(owner.Error!);
                }

                if (owner.Value!.Customer.Status != AccountStatus.Active)
                {
                    return CustomerArchived();
                }

                var capacityError = await capacity.CheckProviderProfileCapacityAsync(
                    owner.Value.Partner,
                    owner.Value.Customer.Id,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    return Failed(capacityError);
                }

                var source = await revisions.GetAsync(
                    owner.Value!.Partner.Id,
                    owner.Value.Customer.Id,
                    request.SourceRevision,
                    transactionCancellationToken);
                if (source is null)
                {
                    return ProfileNotFound();
                }

                if (!string.Equals(
                        source.ProfileHash,
                        request.ExpectedSourceProfileHash,
                        StringComparison.Ordinal))
                {
                    return Failed(new ApplicationError(
                        "customer_profile_hash_mismatch",
                        ApplicationErrorCategory.Conflict,
                        "The source profile hash does not match the requested revision."));
                }

                if (source.Profile.SchemaVersion != CustomerProvisioningProfile.CurrentSchemaVersion
                    && replacement is null)
                {
                    return Failed(new ApplicationError(
                        "customer_profile_legacy_revision",
                        ApplicationErrorCategory.Conflict,
                        "A legacy profile requires a complete current replacement when creating a revision."));
                }

                var latest = await revisions.GetLatestAsync(
                    owner.Value.Partner.Id,
                    owner.Value.Customer.Id,
                    transactionCancellationToken);
                var now = clock.UtcNow;
                var clone = source.CloneDraft(
                    uuidGenerator.New(),
                    checked((latest?.Revision ?? 0) + 1),
                    replacement?.Value,
                    currentActor.Subject!,
                    now);
                if (!await revisions.TryAddAsync(clone, transactionCancellationToken))
                {
                    return RevisionConflict();
                }

                await AppendAuditAsync("customer-profile.revision-created", clone, now, transactionCancellationToken);
                return Succeeded(clone);
            },
            cancellationToken);
    }

    public async Task<CommandResult<CustomerProvisioningProfileRevisionView>> Handle(
        ApproveCustomerProvisioningProfileCommand request,
        CancellationToken cancellationToken)
    {
        await new ApproveCustomerProvisioningProfileCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var owner = await GetOwnerAsync(request.CustomerAccountId, transactionCancellationToken);
                if (!owner.IsSuccess)
                {
                    return Failed(owner.Error!);
                }

                owner = await LockAndReloadOwnerAsync(owner.Value!, transactionCancellationToken);
                if (!owner.IsSuccess)
                {
                    return Failed(owner.Error!);
                }

                if (owner.Value!.Customer.Status != AccountStatus.Active)
                {
                    return CustomerArchived();
                }

                var revision = await revisions.ReloadAsync(
                    owner.Value!.Partner.Id,
                    owner.Value.Customer.Id,
                    request.Revision,
                    transactionCancellationToken);
                if (revision is null)
                {
                    return ProfileNotFound();
                }

                if (revision.Profile.SchemaVersion != CustomerProvisioningProfile.CurrentSchemaVersion)
                {
                    return Failed(new ApplicationError(
                        "customer_profile_legacy_revision",
                        ApplicationErrorCategory.Conflict,
                        "Legacy profile revisions cannot be approved by the current policy workflow."));
                }

                if (!string.Equals(revision.ProfileHash, request.ExpectedProfileHash, StringComparison.Ordinal))
                {
                    return Failed(new ApplicationError(
                        "customer_profile_hash_mismatch",
                        ApplicationErrorCategory.Conflict,
                        "The approval hash does not match the profile revision."));
                }

                if (revision.Status == CustomerProvisioningProfileRevisionStatus.Approved)
                {
                    return Succeeded(revision);
                }

                var now = clock.UtcNow;
                revision.Approve(request.ExpectedProfileHash, currentActor.Subject!, now);
                await AppendAuditAsync("customer-profile.approved", revision, now, transactionCancellationToken);
                return Succeeded(revision);
            },
            cancellationToken);
    }

    public async Task<CommandResult<CustomerProvisioningProfileRevisionView>> Handle(
        GetCustomerProvisioningProfileQuery request,
        CancellationToken cancellationToken)
    {
        await new GetCustomerProvisioningProfileQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var owner = await GetOwnerAsync(request.CustomerAccountId, cancellationToken);
        if (!owner.IsSuccess)
        {
            return Failed(owner.Error!);
        }

        var revision = await revisions.GetAsync(
            owner.Value!.Partner.Id,
            owner.Value.Customer.Id,
            request.Revision,
            cancellationToken);
        return revision is null ? ProfileNotFound() : Succeeded(revision);
    }

    public async Task<CommandResult<IReadOnlyList<CustomerProvisioningProfileRevisionView>>> Handle(
        ListCustomerProvisioningProfilesQuery request,
        CancellationToken cancellationToken)
    {
        await new ListCustomerProvisioningProfilesQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var owner = await GetOwnerAsync(request.CustomerAccountId, cancellationToken);
        if (!owner.IsSuccess)
        {
            return CommandResult<IReadOnlyList<CustomerProvisioningProfileRevisionView>>.Failed(owner.Error!);
        }

        var values = await revisions.ListAsync(
            owner.Value!.Partner.Id,
            owner.Value.Customer.Id,
            cancellationToken);
        return CommandResult<IReadOnlyList<CustomerProvisioningProfileRevisionView>>.Succeeded(
            values.Select(CustomerProvisioningProfileRevisionView.From).ToArray());
    }

    private async Task<CommandResult<CustomerProfileOwner>> GetOwnerAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return CommandResult<CustomerProfileOwner>.Failed(new ApplicationError(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account."));
        }

        var customer = await customerAccounts.GetByIdAsync(customerAccountId, cancellationToken);
        return customer is null || customer.PartnerAccountId != partner.Id
            ? CommandResult<CustomerProfileOwner>.Failed(new ApplicationError(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found."))
            : CommandResult<CustomerProfileOwner>.Succeeded(new(partner, customer));
    }

    private async Task<CommandResult<CustomerProfileOwner>> LockAndReloadOwnerAsync(
        CustomerProfileOwner owner,
        CancellationToken cancellationToken)
    {
        await capacity.AcquireLockAsync(owner.Partner, cancellationToken);
        var partner = await partnerAccounts.ReloadAsync(owner.Partner.Id, cancellationToken);
        var customer = await customerAccounts.ReloadAsync(owner.Customer.Id, cancellationToken);
        return partner is null
            || partner.Status != AccountStatus.Active
            || customer is null
            || customer.PartnerAccountId != partner.Id
            ? CommandResult<CustomerProfileOwner>.Failed(new ApplicationError(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found."))
            : CommandResult<CustomerProfileOwner>.Succeeded(new(partner, customer));
    }

    private static CommandResult<CustomerProvisioningProfile> CreateProfile(
        CustomerProvisioningProfileInput input)
    {
        try
        {
            if (input.SchemaVersion != CustomerProvisioningProfile.CurrentSchemaVersion
                || input.AllowedModuleKeys is null
                || input.AllowedModuleKeys.Any(key => key is null))
            {
                return InvalidProfile();
            }

            var modules = input.AllowedModuleKeys.Select(key => EventModulePolicy.Create(key!)).ToArray();
            if (input.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance)
            {
                if (input.InfrastructurePlacement is null
                    || input.ReleaseChannel is null
                    || input.EventVersion is null
                    || input.ResourceProfile is null
                    || input.KeycloakMode is null
                    || input.AuthorizationMode is null
                    || input.StorageMode is null
                    || input.EmailMode is null
                    || input.BackupProfile is null
                    || input.Domains is null
                    || input.Secrets is null
                    || input.ProviderTenantCountCeiling is not null
                    || input.TenantDefaults is not null)
                {
                    return InvalidProfile();
                }

                return CommandResult<CustomerProvisioningProfile>.Succeeded(
                    CustomerProvisioningProfile.ForDedicatedInstance(
                        input.InfrastructurePlacement.Value,
                        input.ReleaseChannel.Value,
                        input.EventVersion,
                        input.ResourceProfile.Value,
                        input.KeycloakMode.Value,
                        input.AuthorizationMode.Value,
                        input.StorageMode.Value,
                        input.EmailMode.Value,
                        input.BackupProfile.Value,
                        CreateSecrets(input.Secrets),
                        EventDomainSettings.Create(
                            input.Domains.PublicBaseUri,
                            input.Domains.TenantHostname,
                            input.Domains.AdminHostname),
                        modules,
                        input.EventDeploymentMode));
            }

            if (input.FulfillmentMode != ClientFulfillmentMode.TenantInExistingInstance
                || input.EventDeploymentMode != EventDeploymentMode.MultiTenant
                || input.InfrastructurePlacement is not null
                || input.ReleaseChannel is not null
                || input.EventVersion is not null
                || input.ResourceProfile is not null
                || input.KeycloakMode is not null
                || input.AuthorizationMode is not null
                || input.StorageMode is not null
                || input.EmailMode is not null
                || input.BackupProfile is not null
                || input.Domains is not null
                || input.Secrets is not null
                || input.TenantDefaults?.QuotaPolicies is null
                || input.TenantDefaults.QuotaPolicies.Any(quota => quota is null)
                || input.TenantDefaults.InitialSettings is null
                || input.TenantDefaults.InitialSettings.Any(setting => setting is null)
                || input.ProviderTenantCountCeiling is null)
            {
                return InvalidProfile();
            }

            var defaults = EventTenantProvisioningDefaults.Create(
                input.TenantDefaults.PlanKey,
                input.TenantDefaults.PlanVersionId,
                input.TenantDefaults.QuotaPolicies.Select(quota =>
                    EventTenantQuotaPolicy.Create(
                        quota!.Key,
                        quota.DefaultLimit,
                        quota.MaximumLimit)),
                input.TenantDefaults.Subdomain,
                input.TenantDefaults.CustomDomain,
                input.TenantDefaults.BrandingDisplayName,
                input.TenantDefaults.BrandingLogoUrl,
                input.TenantDefaults.BrandingFaviconUrl,
                input.TenantDefaults.BrandingCustomCssUrl,
                input.TenantDefaults.InitialSettings.Select(setting =>
                    EventTenantInitialSetting.Create(
                        setting!.Key,
                        setting.ValueKind,
                        setting.Value)));
            return CommandResult<CustomerProvisioningProfile>.Succeeded(
                CustomerProvisioningProfile.ForTenantInExistingInstance(
                    input.ProviderTenantCountCeiling.Value,
                    defaults,
                    modules));
        }
        catch (ArgumentException)
        {
            return InvalidProfile();
        }
    }

    private static CustomerProvisioningSecretReferences CreateSecrets(
        CustomerProvisioningSecretReferencesInput input) =>
        CustomerProvisioningSecretReferences.Create(
            input.DatabaseCredentials,
            input.SetupToken,
            input.KeycloakClientSecret,
            input.KeycloakAdmin,
            input.KeycloakDatabase,
            input.ObjectStorage,
            input.Smtp,
            input.Redis,
            input.Authorization);

    private Task AppendAuditAsync(
        string action,
        CustomerProvisioningProfileRevision revision,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.HumanOperator,
                currentActor.Subject!,
                action,
                "customer-provisioning-profile",
                revision.Id.ToString("D"),
                AuditOutcome.Succeeded,
                requestContext.CorrelationId,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["customerAccountId"] = revision.CustomerAccountId.ToString("D"),
                    ["revision"] = revision.Revision.ToString(
                        System.Globalization.CultureInfo.InvariantCulture),
                    ["profileHash"] = revision.ProfileHash
                },
                occurredAt),
            cancellationToken);

    private static CommandResult<CustomerProvisioningProfileRevisionView> ProfileNotFound() =>
        Failed(new ApplicationError(
            "customer_profile_not_found",
            ApplicationErrorCategory.NotFound,
            "The customer provisioning profile revision was not found."));

    private static CommandResult<CustomerProvisioningProfileRevisionView> RevisionConflict() =>
        Failed(new ApplicationError(
            "customer_profile_revision_conflict",
            ApplicationErrorCategory.Conflict,
            "Another profile revision was created concurrently. Reload the collection and retry."));

    private static CommandResult<CustomerProvisioningProfileRevisionView> CustomerArchived() =>
        Failed(new ApplicationError(
            "customer_archived",
            ApplicationErrorCategory.Conflict,
            "An archived customer cannot change provisioning profiles."));

    private static CommandResult<CustomerProvisioningProfile> InvalidProfile() =>
        CommandResult<CustomerProvisioningProfile>.Failed(new ApplicationError(
            "customer_profile_invalid",
            ApplicationErrorCategory.Validation,
            "The customer provisioning profile contains an invalid or unsupported value."));

    private static CommandResult<CustomerProvisioningProfileRevisionView> Succeeded(
        CustomerProvisioningProfileRevision revision) =>
        CommandResult<CustomerProvisioningProfileRevisionView>.Succeeded(
            CustomerProvisioningProfileRevisionView.From(revision));

    private static CommandResult<CustomerProvisioningProfileRevisionView> Failed(ApplicationError error) =>
        CommandResult<CustomerProvisioningProfileRevisionView>.Failed(error);

    private sealed record CustomerProfileOwner(PartnerAccount Partner, CustomerAccount Customer);
}

internal sealed class CreateCustomerProvisioningProfileCommandValidator
    : AbstractValidator<CreateCustomerProvisioningProfileCommand>
{
    public CreateCustomerProvisioningProfileCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.Profile).NotNull();
    }
}

internal sealed class CloneCustomerProvisioningProfileCommandValidator
    : AbstractValidator<CloneCustomerProvisioningProfileCommand>
{
    public CloneCustomerProvisioningProfileCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.SourceRevision).GreaterThan(0);
        RuleFor(request => request.ExpectedSourceProfileHash).Must(IsSha256);
    }

    private static bool IsSha256(string value) =>
        value is { Length: 64 }
        && value.All(character => char.IsAsciiDigit(character) || character is >= 'a' and <= 'f');
}

internal sealed class ApproveCustomerProvisioningProfileCommandValidator
    : AbstractValidator<ApproveCustomerProvisioningProfileCommand>
{
    public ApproveCustomerProvisioningProfileCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.Revision).GreaterThan(0);
        RuleFor(request => request.ExpectedProfileHash).Must(value =>
            value is { Length: 64 }
            && value.All(character => char.IsAsciiDigit(character) || character is >= 'a' and <= 'f'));
    }
}

internal sealed class GetCustomerProvisioningProfileQueryValidator
    : AbstractValidator<GetCustomerProvisioningProfileQuery>
{
    public GetCustomerProvisioningProfileQueryValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.Revision).GreaterThan(0);
    }
}

internal sealed class ListCustomerProvisioningProfilesQueryValidator
    : AbstractValidator<ListCustomerProvisioningProfilesQuery>
{
    public ListCustomerProvisioningProfilesQueryValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
    }
}

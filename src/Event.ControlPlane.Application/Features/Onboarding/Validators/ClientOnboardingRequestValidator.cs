// ABOUTME: Validates client onboarding request shape, fulfillment constraints, and tenant bootstrap data.
// ABOUTME: Preserves the existing closed-contract checks used by preview and order creation flows.

using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using FluentValidation;

namespace Event.ControlPlane.Application.Features.Onboarding;

internal sealed class ClientOnboardingRequestValidator
    : AbstractValidator<ClientOnboardingRequestInput>
{
    public ClientOnboardingRequestValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.ExternalSource)
            .NotEmpty()
            .MaximumLength(100)
            .Must(IsBoundedIdentity);
        RuleFor(request => request.ExternalReference)
            .NotEmpty()
            .MaximumLength(200)
            .Must(IsBoundedIdentity);
        RuleFor(request => request.ProfileRevision).GreaterThan(0);
        RuleFor(request => request.ExpectedProfileHash).Must(IsSha256);
        RuleFor(request => request.FulfillmentMode).IsInEnum();
        RuleFor(request => request.EventDeploymentMode).IsInEnum();
        RuleFor(request => request.InfrastructurePlacement)
            .Must(value => value is null || Enum.IsDefined(value.Value));
        RuleFor(request => request.TargetManagedInstanceId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.PreviewId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.ExpectedPreviewHash)
            .Must(value => value is null || IsSha256(value));
        RuleFor(request => request.DedicatedDeploymentId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request).Custom((request, context) =>
        {
            if (request.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance
                && (request.EventDeploymentMode != EventDeploymentMode.SingleTenant
                    || request.InfrastructurePlacement is null
                    || request.TargetManagedInstanceId is not null
                    || request.Tenant is not null
                    || request.DedicatedDeploymentId is null))
            {
                context.AddFailure(
                    nameof(request.FulfillmentMode),
                    "Dedicated fulfillment requires an approved deployment, SingleTenant mode, infrastructure placement, and no existing target.");
            }

            if (request.FulfillmentMode == ClientFulfillmentMode.TenantInExistingInstance
                && (request.EventDeploymentMode != EventDeploymentMode.MultiTenant
                    || request.InfrastructurePlacement is not null
                    || request.TargetManagedInstanceId is null
                    || request.Tenant is null
                    || request.DedicatedDeploymentId is not null))
            {
                context.AddFailure(
                    nameof(request.FulfillmentMode),
                    "Tenant fulfillment requires a MultiTenant target and no infrastructure placement.");
            }

            if (request.Tenant is { } tenant)
            {
                ValidateTenant(tenant, context);
            }
        });
    }

    private static bool IsBoundedIdentity(string? value) =>
        value is not null
        && value.Trim().Length > 0
        && value.All(character => character is >= ' ' and <= '~');

    private static bool IsSha256(string value) =>
        value is { Length: 64 }
        && value.All(character =>
            char.IsAsciiDigit(character) || character is >= 'a' and <= 'f');

    private static void ValidateTenant(
        ClientTenantProvisioningInput tenant,
        ValidationContext<ClientOnboardingRequestInput> context)
    {
        if (string.IsNullOrWhiteSpace(tenant.TenantName) || tenant.TenantName.Trim().Length > 200
            || !IsSlug(tenant.TenantSlug))
        {
            context.AddFailure(nameof(tenant), "A bounded tenant name and lowercase slug are required.");
        }

        var administrator = tenant.Administrator;
        if (administrator is null
            || (administrator.ExternalIdentity is null) == (administrator.Invitation is null))
        {
            context.AddFailure(nameof(tenant.Administrator), "Exactly one tenant administrator bootstrap is required.");
            return;
        }

        var email = administrator.ExternalIdentity?.Email ?? administrator.Invitation!.Email;
        if (!System.Net.Mail.MailAddress.TryCreate(email?.Trim(), out var address)
            || !string.Equals(address.Address, email?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            context.AddFailure(nameof(tenant.Administrator), "A valid administrator email is required.");
        }

        var firstName = administrator.ExternalIdentity?.FirstName ?? administrator.Invitation!.FirstName;
        var lastName = administrator.ExternalIdentity?.LastName ?? administrator.Invitation!.LastName;
        var displayName = administrator.ExternalIdentity?.DisplayName ?? administrator.Invitation!.DisplayName;
        if (string.IsNullOrWhiteSpace(firstName) || firstName.Trim().Length > 100
            || string.IsNullOrWhiteSpace(lastName) || lastName.Trim().Length > 100
            || displayName?.Trim().Length > 200)
        {
            context.AddFailure(nameof(tenant.Administrator), "Administrator names exceed the closed contract.");
        }

        if (administrator.ExternalIdentity is { } identity
            && (string.IsNullOrWhiteSpace(identity.IdentityProvider)
                || identity.IdentityProvider.Trim().Length > 100
                || string.IsNullOrWhiteSpace(identity.Subject)
                || identity.Subject.Trim().Length > 200))
        {
            context.AddFailure(nameof(tenant.Administrator), "External administrator identity is invalid.");
        }
    }

    private static bool IsSlug(string? value) =>
        value is { Length: > 0 and <= 100 }
        && value[0] != '-'
        && value[^1] != '-'
        && value.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-')
        && !value.Contains("--", StringComparison.Ordinal);
}

// ABOUTME: Validates customer identity, revision, and expected profile hash for approval.
// ABOUTME: Retains manual construction by the profile handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Customers;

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

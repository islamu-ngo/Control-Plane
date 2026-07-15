// ABOUTME: Validates customer identity, source revision, and source profile hash for cloning.
// ABOUTME: Retains manual construction by the profile handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Customers;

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

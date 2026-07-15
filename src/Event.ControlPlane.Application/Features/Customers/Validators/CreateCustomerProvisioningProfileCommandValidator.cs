// ABOUTME: Validates customer identity and required profile input for first revision creation.
// ABOUTME: Retains manual construction by the profile handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Customers;

internal sealed class CreateCustomerProvisioningProfileCommandValidator
    : AbstractValidator<CreateCustomerProvisioningProfileCommand>
{
    public CreateCustomerProvisioningProfileCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.Profile).NotNull();
    }
}

// ABOUTME: Validates customer identity and revision for one profile query.
// ABOUTME: Retains manual construction by the profile handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Customers;

internal sealed class GetCustomerProvisioningProfileQueryValidator
    : AbstractValidator<GetCustomerProvisioningProfileQuery>
{
    public GetCustomerProvisioningProfileQueryValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.Revision).GreaterThan(0);
    }
}

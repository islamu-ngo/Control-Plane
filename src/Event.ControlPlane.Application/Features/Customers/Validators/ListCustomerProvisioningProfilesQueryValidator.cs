// ABOUTME: Validates the customer identity used to list profile revisions.
// ABOUTME: Retains manual construction by the profile handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Customers;

internal sealed class ListCustomerProvisioningProfilesQueryValidator
    : AbstractValidator<ListCustomerProvisioningProfilesQuery>
{
    public ListCustomerProvisioningProfilesQueryValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
    }
}

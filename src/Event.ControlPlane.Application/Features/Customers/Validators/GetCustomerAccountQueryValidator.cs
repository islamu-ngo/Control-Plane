// ABOUTME: Validates the customer identifier used by the customer account query.
// ABOUTME: Retains the UUIDv7 requirement and manual handler construction.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Customers;

internal sealed class GetCustomerAccountQueryValidator
    : AbstractValidator<GetCustomerAccountQuery>
{
    public GetCustomerAccountQueryValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
    }
}

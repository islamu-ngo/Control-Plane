// ABOUTME: Validates customer restore identity, concurrency, and idempotency input.
// ABOUTME: Retains manual construction by the customer command handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Customers;

internal sealed class RestoreCustomerAccountCommandValidator
    : AbstractValidator<RestoreCustomerAccountCommand>
{
    public RestoreCustomerAccountCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.ExpectedRevision).GreaterThan(0);
        RuleFor(request => request.IdempotencyKey).NotEmpty().MaximumLength(200);
    }
}

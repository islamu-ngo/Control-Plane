// ABOUTME: Validates customer creation metadata and its idempotency key.
// ABOUTME: Retains manual construction by the customer command handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Customers;

internal sealed class CreateCustomerAccountCommandValidator
    : AbstractValidator<CreateCustomerAccountCommand>
{
    public CreateCustomerAccountCommandValidator()
    {
        RuleFor(request => request.DisplayName)
            .NotEmpty()
            .MaximumLength(200);
        RuleFor(request => request.ExternalReference)
            .MaximumLength(100);
        RuleFor(request => request.CommercialAttributionReference)
            .MaximumLength(100);
        RuleFor(request => request.IdempotencyKey)
            .NotEmpty()
            .MaximumLength(200);
    }
}

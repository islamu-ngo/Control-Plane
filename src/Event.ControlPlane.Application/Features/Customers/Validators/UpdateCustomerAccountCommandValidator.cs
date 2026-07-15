// ABOUTME: Validates customer update identity, concurrency, metadata, and idempotency input.
// ABOUTME: Retains manual construction by the customer command handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Customers;

internal sealed class UpdateCustomerAccountCommandValidator
    : AbstractValidator<UpdateCustomerAccountCommand>
{
    public UpdateCustomerAccountCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.ExpectedRevision).GreaterThan(0);
        RuleFor(request => request.DisplayName).NotEmpty().MaximumLength(200);
        RuleFor(request => request.ExternalReference).MaximumLength(100);
        RuleFor(request => request.CommercialAttributionReference).MaximumLength(100);
        RuleFor(request => request.IdempotencyKey).NotEmpty().MaximumLength(200);
    }
}

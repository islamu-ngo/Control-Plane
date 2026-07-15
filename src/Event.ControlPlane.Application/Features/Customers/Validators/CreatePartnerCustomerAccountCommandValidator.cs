// ABOUTME: Validates partner-machine customer metadata and printable idempotency input.
// ABOUTME: Retains manual construction by the machine customer handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Customers;

internal sealed class CreatePartnerCustomerAccountCommandValidator
    : AbstractValidator<CreatePartnerCustomerAccountCommand>
{
    public CreatePartnerCustomerAccountCommandValidator()
    {
        RuleFor(request => request.DisplayName).NotEmpty().MaximumLength(200);
        RuleFor(request => request.ExternalReference).MaximumLength(100);
        RuleFor(request => request.CommercialAttributionReference).MaximumLength(100);
        RuleFor(request => request.IdempotencyKey)
            .NotEmpty()
            .MaximumLength(200)
            .Must(value => value.All(character => character is >= '!' and <= '~'));
    }
}

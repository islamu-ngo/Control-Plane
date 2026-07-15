// ABOUTME: Validates the display name used to bootstrap a partner account.
// ABOUTME: Retains manual construction by the bootstrap handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Partners;

internal sealed class BootstrapPartnerAccountCommandValidator
    : AbstractValidator<BootstrapPartnerAccountCommand>
{
    public BootstrapPartnerAccountCommandValidator() =>
        RuleFor(request => request.DisplayName)
            .NotEmpty()
            .MaximumLength(200);
}

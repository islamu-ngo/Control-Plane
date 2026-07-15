// ABOUTME: Validates support-grant identity and revocation reason.
// ABOUTME: Retains manual construction by the support grant handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Support;

internal sealed class RevokeSupportGrantCommandValidator : AbstractValidator<RevokeSupportGrantCommand>
{
    public RevokeSupportGrantCommandValidator()
    {
        RuleFor(request => request.SupportGrantId).Must(value => value.Version == 7);
        RuleFor(request => request.Reason).NotEmpty().MinimumLength(10).MaximumLength(1_000);
    }
}

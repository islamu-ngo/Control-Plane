// ABOUTME: Validates operator activation identity, revision, and distinct defined roles.
// ABOUTME: Retains manual construction by the operator administration handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Operators;

internal sealed class ActivateOperatorCommandValidator : AbstractValidator<ActivateOperatorCommand>
{
    public ActivateOperatorCommandValidator()
    {
        RuleFor(request => request.OperatorAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.ExpectedRevision).GreaterThan(0);
        RuleFor(request => request.Roles)
            .NotEmpty()
            .Must(roles => roles.All(Enum.IsDefined) && roles.Distinct().Count() == roles.Count);
    }
}

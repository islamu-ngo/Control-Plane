// ABOUTME: Provides shared identity and revision rules for operator status mutations.
// ABOUTME: Retains manual construction with request-specific selector expressions.

using FluentValidation;
using System.Linq.Expressions;

namespace Event.ControlPlane.Application.Features.Operators;

internal sealed class OperatorMutationValidator<T> : AbstractValidator<T>
{
    public OperatorMutationValidator(
        Expression<Func<T, Guid>> id,
        Expression<Func<T, long>> revision)
    {
        RuleFor(id).Must(value => value.Version == 7);
        RuleFor(revision).GreaterThan(0);
    }
}

// ABOUTME: Provides shared identity, revision, and role rules for operator role mutations.
// ABOUTME: Retains manual construction with request-specific selector expressions.

using ControlPlane.Domain.Accounts;
using FluentValidation;
using System.Linq.Expressions;

namespace ControlPlane.Application.Features.Operators;

internal sealed class OperatorRoleMutationValidator<T> : AbstractValidator<T>
{
    public OperatorRoleMutationValidator(
        Expression<Func<T, Guid>> id,
        Expression<Func<T, long>> revision,
        Expression<Func<T, OperatorRole>> role)
    {
        RuleFor(id).Must(value => value.Version == 7);
        RuleFor(revision).GreaterThan(0);
        RuleFor(role).Must(Enum.IsDefined);
    }
}

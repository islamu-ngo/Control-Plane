// ABOUTME: Provides the shared UUIDv7 selector rule for operator queries.
// ABOUTME: Retains manual construction with the request-specific identifier expression.

using FluentValidation;
using System.Linq.Expressions;

namespace Event.ControlPlane.Application.Features.Operators;

internal sealed class OperatorIdValidator<T> : AbstractValidator<T>
{
    public OperatorIdValidator(Expression<Func<T, Guid>> id) =>
        RuleFor(id).Must(value => value.Version == 7);
}

// ABOUTME: Provides the shared UUIDv7 selector rule for support grant queries.
// ABOUTME: Retains manual construction with the request-specific identifier expression.

using FluentValidation;
using System.Linq.Expressions;

namespace Event.ControlPlane.Application.Features.Support;

internal sealed class SupportGrantIdValidator<T> : AbstractValidator<T>
{
    public SupportGrantIdValidator(Expression<Func<T, Guid>> selector) =>
        RuleFor(selector).Must(value => value.Version == 7);
}

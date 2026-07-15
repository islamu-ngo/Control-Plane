// ABOUTME: Validates operator list pagination within the shared page-size ceiling.
// ABOUTME: Retains manual construction by the operator administration handler.

using Event.ControlPlane.Application.Common;
using FluentValidation;

namespace Event.ControlPlane.Application.Features.Operators;

internal sealed class ListOperatorAccountsQueryValidator : AbstractValidator<ListOperatorAccountsQuery>
{
    public ListOperatorAccountsQueryValidator()
    {
        RuleFor(request => request.PageNumber).GreaterThan(0);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PageRequest.MaximumPageSize);
    }
}

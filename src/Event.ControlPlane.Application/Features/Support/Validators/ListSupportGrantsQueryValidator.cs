// ABOUTME: Validates optional instance scope and pagination for support grant listing.
// ABOUTME: Retains manual construction by the support grant handler.

using Event.ControlPlane.Application.Common;
using FluentValidation;

namespace Event.ControlPlane.Application.Features.Support;

internal sealed class ListSupportGrantsQueryValidator : AbstractValidator<ListSupportGrantsQuery>
{
    public ListSupportGrantsQueryValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PageRequest.MaximumPageSize);
    }
}

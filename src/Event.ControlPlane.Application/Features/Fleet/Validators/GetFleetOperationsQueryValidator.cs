// ABOUTME: Validates fleet identifiers, filters, sorting, and pagination limits.
// ABOUTME: Retains manual construction by the fleet query handler.

using Event.ControlPlane.Application.Common;
using FluentValidation;

namespace Event.ControlPlane.Application.Features.Fleet;

internal sealed class GetFleetOperationsQueryValidator : AbstractValidator<GetFleetOperationsQuery>
{
    public GetFleetOperationsQueryValidator()
    {
        RuleFor(request => request.CustomerAccountId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PageRequest.MaximumPageSize);
        RuleFor(request => request.Sort).IsInEnum();
        RuleFor(request => request.RegistrationState).IsInEnum().When(request => request.RegistrationState.HasValue);
        RuleFor(request => request.EventDeploymentMode).IsInEnum().When(request => request.EventDeploymentMode.HasValue);
        RuleFor(request => request.HealthState).IsInEnum().When(request => request.HealthState.HasValue);
        RuleFor(request => request.ProviderState).IsInEnum().When(request => request.ProviderState.HasValue);
        RuleFor(request => request.FreshnessState).IsInEnum().When(request => request.FreshnessState.HasValue);
    }
}

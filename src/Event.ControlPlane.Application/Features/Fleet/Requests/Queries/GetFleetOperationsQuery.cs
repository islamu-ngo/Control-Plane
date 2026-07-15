// ABOUTME: Defines the authorized request for the bounded fleet operations projection.
// ABOUTME: Preserves all filters, sort, and pagination inputs.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Observability;
using MediatR;

namespace Event.ControlPlane.Application.Features.Fleet;

public sealed record GetFleetOperationsQuery(
    Guid? CustomerAccountId,
    InstanceRegistrationState? RegistrationState,
    EventDeploymentMode? EventDeploymentMode,
    InstanceHealthState? HealthState,
    FleetProviderState? ProviderState,
    bool? HasOpenIncident,
    FleetFreshnessState? FreshnessState,
    FleetSort Sort,
    int PageNumber,
    int PageSize)
    : IRequest<CommandResult<FleetOperationsView>>, IAuthorizedRequest;

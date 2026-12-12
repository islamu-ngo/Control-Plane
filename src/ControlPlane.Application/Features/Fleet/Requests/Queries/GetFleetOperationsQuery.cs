// ABOUTME: Defines the authorized request for the bounded fleet operations projection.
// ABOUTME: Preserves all filters, sort, and pagination inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Observability;
using MediatR;

namespace ControlPlane.Application.Features.Fleet;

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

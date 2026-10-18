// ABOUTME: Defines the owner-scoped query for the latest direct deployment provisioning operation.
// ABOUTME: Keeps reconnect discovery distinct from operation replay or managed-instance child work.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Operations;

public sealed record GetLatestDeploymentProvisioningOperationQuery(Guid DeploymentId)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;

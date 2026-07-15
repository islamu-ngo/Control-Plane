// ABOUTME: Defines the authorized request to consume a support grant for one instance action.
// ABOUTME: Preserves grant, managed-instance, and closed action inputs.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Domain.Support;
using MediatR;

namespace Event.ControlPlane.Application.Features.Support;

public sealed record AuthorizeSupportGrantInstanceActionCommand(
    Guid SupportGrantId,
    Guid ManagedEventInstanceId,
    SupportGrantAction Action)
    : IRequest<CommandResult<bool>>, IAuthorizedRequest;

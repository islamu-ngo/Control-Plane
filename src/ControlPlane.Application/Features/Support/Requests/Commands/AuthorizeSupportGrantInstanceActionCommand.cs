// ABOUTME: Defines the authorized request to consume a support grant for one instance action.
// ABOUTME: Preserves grant, managed-instance, and closed action inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Domain.Support;
using MediatR;

namespace ControlPlane.Application.Features.Support;

public sealed record AuthorizeSupportGrantInstanceActionCommand(
    Guid SupportGrantId,
    Guid ManagedEventInstanceId,
    SupportGrantAction Action)
    : IRequest<CommandResult<bool>>, IAuthorizedRequest;

// ABOUTME: Defines the authorized request to consume a grant for provisioning-operation read.
// ABOUTME: Preserves support grant and operation identifiers.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Support;

public sealed record AuthorizeSupportGrantOperationReadCommand(
    Guid SupportGrantId,
    Guid ProvisioningOperationId)
    : IRequest<CommandResult<bool>>, IAuthorizedRequest;

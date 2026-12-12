// ABOUTME: Defines the authorized request to consume a grant for provisioning-operation read.
// ABOUTME: Preserves support grant and operation identifiers.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Support;

public sealed record AuthorizeSupportGrantOperationReadCommand(
    Guid SupportGrantId,
    Guid ProvisioningOperationId)
    : IRequest<CommandResult<bool>>, IAuthorizedRequest;

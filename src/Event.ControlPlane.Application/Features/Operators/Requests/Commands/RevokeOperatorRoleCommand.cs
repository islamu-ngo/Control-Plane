// ABOUTME: Defines the authorized request to revoke one role from an active operator.
// ABOUTME: Preserves target identity, expected revision, and role inputs.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Domain.Accounts;
using MediatR;

namespace Event.ControlPlane.Application.Features.Operators;

public sealed record RevokeOperatorRoleCommand(
    Guid OperatorAccountId,
    long ExpectedRevision,
    OperatorRole Role)
    : IRequest<CommandResult<OperatorAccountView>>, IAuthorizedRequest;

// ABOUTME: Defines the authorized request to activate a pending operator with roles.
// ABOUTME: Preserves target identity, revision, and complete role-list inputs.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Domain.Accounts;
using MediatR;

namespace Event.ControlPlane.Application.Features.Operators;

public sealed record ActivateOperatorCommand(
    Guid OperatorAccountId,
    long ExpectedRevision,
    IReadOnlyList<OperatorRole> Roles)
    : IRequest<CommandResult<OperatorAccountView>>, IAuthorizedRequest;

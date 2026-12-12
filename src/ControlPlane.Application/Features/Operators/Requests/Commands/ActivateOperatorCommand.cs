// ABOUTME: Defines the authorized request to activate a pending operator with roles.
// ABOUTME: Preserves target identity, revision, and complete role-list inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Domain.Accounts;
using MediatR;

namespace ControlPlane.Application.Features.Operators;

public sealed record ActivateOperatorCommand(
    Guid OperatorAccountId,
    long ExpectedRevision,
    IReadOnlyList<OperatorRole> Roles)
    : IRequest<CommandResult<OperatorAccountView>>, IAuthorizedRequest;

// ABOUTME: Defines the authorized request to grant one role to an active operator.
// ABOUTME: Preserves target identity, expected revision, and role inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Domain.Accounts;
using MediatR;

namespace ControlPlane.Application.Features.Operators;

public sealed record GrantOperatorRoleCommand(
    Guid OperatorAccountId,
    long ExpectedRevision,
    OperatorRole Role)
    : IRequest<CommandResult<OperatorAccountView>>, IAuthorizedRequest;

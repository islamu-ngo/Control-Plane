// ABOUTME: Defines the authorized request to disable an active operator.
// ABOUTME: Preserves target identity and expected revision inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Operators;

public sealed record DisableOperatorCommand(Guid OperatorAccountId, long ExpectedRevision)
    : IRequest<CommandResult<OperatorAccountView>>, IAuthorizedRequest;

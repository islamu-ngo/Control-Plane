// ABOUTME: Defines the authorized request to disable an active operator.
// ABOUTME: Preserves target identity and expected revision inputs.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Operators;

public sealed record DisableOperatorCommand(Guid OperatorAccountId, long ExpectedRevision)
    : IRequest<CommandResult<OperatorAccountView>>, IAuthorizedRequest;

// ABOUTME: Defines the authorized request to enable a disabled operator.
// ABOUTME: Preserves target identity and expected revision inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Operators;

public sealed record EnableOperatorCommand(Guid OperatorAccountId, long ExpectedRevision)
    : IRequest<CommandResult<OperatorAccountView>>, IAuthorizedRequest;

// ABOUTME: Defines the authorized request for the current human operator account.
// ABOUTME: Preserves the existing operator projection response contract.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Operators;

public sealed record GetCurrentOperatorQuery
    : IRequest<CommandResult<OperatorAccountView>>, IAuthorizedRequest;

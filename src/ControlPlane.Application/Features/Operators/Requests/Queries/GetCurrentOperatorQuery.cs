// ABOUTME: Defines the authorized request for the current human operator account.
// ABOUTME: Preserves the existing operator projection response contract.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Operators;

public sealed record GetCurrentOperatorQuery
    : IRequest<CommandResult<OperatorAccountView>>, IAuthorizedRequest;

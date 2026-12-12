// ABOUTME: Defines the authorized request for one operator account by identifier.
// ABOUTME: Preserves the UUIDv7 lookup and response contract.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Operators;

public sealed record GetOperatorAccountQuery(Guid OperatorAccountId)
    : IRequest<CommandResult<OperatorAccountView>>, IAuthorizedRequest;

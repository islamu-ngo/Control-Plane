// ABOUTME: Defines the authorized paginated operator account list request.
// ABOUTME: Preserves page number, size, and result contracts.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Operators;

public sealed record ListOperatorAccountsQuery(int PageNumber, int PageSize)
    : IRequest<CommandResult<PaginatedResult<OperatorAccountView>>>, IAuthorizedRequest;

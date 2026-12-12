// ABOUTME: Defines the authorized filtered and paginated support grant list request.
// ABOUTME: Preserves optional instance scope and pagination inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Support;

public sealed record ListSupportGrantsQuery(
    Guid? ManagedEventInstanceId,
    int PageNumber,
    int PageSize)
    : IRequest<CommandResult<PaginatedResult<SupportGrantView>>>, IAuthorizedRequest;

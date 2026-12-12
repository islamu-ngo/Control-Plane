// ABOUTME: Defines the authorized request for a time-bounded support grant.
// ABOUTME: Preserves exact customer, instance, ticket, mode, action, and expiry inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Domain.Support;
using MediatR;

namespace ControlPlane.Application.Features.Support;

public sealed record CreateSupportGrantCommand(
    Guid CustomerAccountId,
    Guid ManagedEventInstanceId,
    string TicketReference,
    string Reason,
    SupportAccessMode AccessMode,
    IReadOnlyList<SupportGrantAction> Actions,
    DateTimeOffset ExpiresAt)
    : IRequest<CommandResult<SupportGrantView>>, IAuthorizedRequest;

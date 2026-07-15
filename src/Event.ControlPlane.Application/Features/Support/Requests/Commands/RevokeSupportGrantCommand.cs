// ABOUTME: Defines the authorized request to revoke one support grant with a reason.
// ABOUTME: Preserves the existing grant identifier and reason inputs.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Support;

public sealed record RevokeSupportGrantCommand(Guid SupportGrantId, string Reason)
    : IRequest<CommandResult<SupportGrantView>>, IAuthorizedRequest;

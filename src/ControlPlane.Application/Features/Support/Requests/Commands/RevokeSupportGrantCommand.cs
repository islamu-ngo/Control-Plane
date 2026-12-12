// ABOUTME: Defines the authorized request to revoke one support grant with a reason.
// ABOUTME: Preserves the existing grant identifier and reason inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Support;

public sealed record RevokeSupportGrantCommand(Guid SupportGrantId, string Reason)
    : IRequest<CommandResult<SupportGrantView>>, IAuthorizedRequest;

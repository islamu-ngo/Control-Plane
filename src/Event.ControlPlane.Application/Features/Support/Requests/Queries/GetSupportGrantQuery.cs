// ABOUTME: Defines the authorized request for one support grant by identifier.
// ABOUTME: Preserves the existing support grant response contract.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Support;

public sealed record GetSupportGrantQuery(Guid SupportGrantId)
    : IRequest<CommandResult<SupportGrantView>>, IAuthorizedRequest;

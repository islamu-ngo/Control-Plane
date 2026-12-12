// ABOUTME: Defines the authorized request for one support grant by identifier.
// ABOUTME: Preserves the existing support grant response contract.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Support;

public sealed record GetSupportGrantQuery(Guid SupportGrantId)
    : IRequest<CommandResult<SupportGrantView>>, IAuthorizedRequest;

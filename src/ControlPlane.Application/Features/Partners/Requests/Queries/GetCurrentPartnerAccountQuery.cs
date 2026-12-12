// ABOUTME: Defines the authorized request for the installation's active partner account.
// ABOUTME: Preserves its existing MediatR response contract.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Partners;

public sealed record GetCurrentPartnerAccountQuery
    : IRequest<CommandResult<PartnerAccountView>>, IAuthorizedRequest;

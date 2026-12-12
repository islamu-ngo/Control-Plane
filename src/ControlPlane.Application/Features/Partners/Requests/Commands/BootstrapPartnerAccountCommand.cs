// ABOUTME: Defines the authorized request that bootstraps the installation partner account.
// ABOUTME: Keeps partner ownership server-generated and accepts only its display name.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Partners;

public sealed record BootstrapPartnerAccountCommand(string DisplayName)
    : IRequest<CommandResult<PartnerAccountView>>, IAuthorizedRequest;

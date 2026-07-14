// ABOUTME: Resolves the installation's single active partner and its owned infrastructure connections.
// ABOUTME: Returns not-found for cross-partner identifiers so handlers never disclose another boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.Features.InfrastructureConnections;

public sealed class ActivePartnerConnectionAccess(
    IPartnerAccountRepository partnerAccounts,
    IInfrastructureConnectionRepository connections)
{
    public async Task<CommandResult<PartnerAccount>> GetPartnerAsync(
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        return partner is null
            ? CommandResult<PartnerAccount>.Failed(new ApplicationError(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.Conflict,
                "Bootstrap the partner account before configuring infrastructure."))
            : CommandResult<PartnerAccount>.Succeeded(partner);
    }

    public async Task<CommandResult<InfrastructureConnection>> GetConnectionAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var partnerResult = await GetPartnerAsync(cancellationToken);
        if (!partnerResult.IsSuccess)
        {
            return CommandResult<InfrastructureConnection>.Failed(partnerResult.Error!);
        }

        var connection = await connections.GetByIdAsync(id, cancellationToken);
        return connection is null || connection.PartnerAccountId != partnerResult.Value!.Id
            ? CommandResult<InfrastructureConnection>.Failed(new ApplicationError(
                "coolify_connection_not_found",
                ApplicationErrorCategory.NotFound,
                "The Coolify connection was not found."))
            : CommandResult<InfrastructureConnection>.Succeeded(connection);
    }

    public async Task<CommandResult<InfrastructureConnection>> GetConnectionWithCapabilitiesAsync(
        Guid id,
        CancellationToken cancellationToken,
        params string[] requiredCapabilities)
    {
        var connection = await GetConnectionAsync(id, cancellationToken);
        if (!connection.IsSuccess)
        {
            return connection;
        }

        return CoolifyConnectionCapabilityPolicy.Supports(
            connection.Value!,
            requiredCapabilities)
            ? connection
            : CommandResult<InfrastructureConnection>.Failed(new ApplicationError(
                "coolify_capability_unavailable",
                ApplicationErrorCategory.Conflict,
                "The validated Coolify capability snapshot does not permit this operation."));
    }
}

// ABOUTME: Revokes a partner-owned Coolify connection and then removes its protected credential.
// ABOUTME: Preserves the commit-before-secret-deletion ordering and manual request validation.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Infrastructure;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.InfrastructureConnections;

public sealed class RevokeCoolifyConnectionCommandHandler(
    ActivePartnerConnectionAccess access,
    IConnectorCredentialStore credentialStore,
    IUnitOfWork unitOfWork,
    IClock clock)
    : IRequestHandler<RevokeCoolifyConnectionCommand, CommandResult<InfrastructureConnectionView>>
{
    public async Task<CommandResult<InfrastructureConnectionView>> Handle(
        RevokeCoolifyConnectionCommand request,
        CancellationToken cancellationToken)
    {
        await new ConnectionIdCommandValidator<RevokeCoolifyConnectionCommand>(
                command => command.ConnectionId)
            .ValidateAndThrowAsync(request, cancellationToken);
        var connectionResult = await access.GetConnectionAsync(request.ConnectionId, cancellationToken);
        if (!connectionResult.IsSuccess)
        {
            return CommandResult<InfrastructureConnectionView>.Failed(connectionResult.Error!);
        }

        var connection = connectionResult.Value!;
        if (connection.Status != InfrastructureConnectionStatus.Revoked)
        {
            await unitOfWork.ExecuteInTransactionAsync(
                transactionCancellationToken =>
                {
                    connection.Revoke(clock.UtcNow);
                    return Task.CompletedTask;
                },
                cancellationToken);
        }

        await credentialStore.RevokeAsync(
            new ConnectorCredentialReference(connection.CredentialReference),
            CancellationToken.None);
        return CommandResult<InfrastructureConnectionView>.Succeeded(
            InfrastructureConnectionView.From(connection));
    }
}

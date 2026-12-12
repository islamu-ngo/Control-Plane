// ABOUTME: Revokes a partner-owned Coolify connection and durably schedules credential deletion.
// ABOUTME: Clears the live reference atomically and keeps replay safe after cleanup is queued.

using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Common;
using ControlPlane.Application.Persistence;
using ControlPlane.Application.Security;
using ControlPlane.Domain.Infrastructure;
using ControlPlane.Domain.Security;
using FluentValidation;
using MediatR;

namespace ControlPlane.Application.Features.InfrastructureConnections;

public sealed class RevokeCoolifyConnectionCommandHandler(
    ActivePartnerConnectionAccess access,
    IInfrastructureConnectionRepository connections,
    CredentialFileIntentCoordinator credentialIntents,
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
                async transactionCancellationToken =>
                {
                    connection = await connections.ReloadAsync(connection.Id, transactionCancellationToken)
                        ?? throw new InvalidOperationException("The Coolify connection could not be reloaded.");
                    if (connection.Status != InfrastructureConnectionStatus.Revoked)
                    {
                        var credentialReference = connection.RequireCredentialReference();
                        connection.Revoke(clock.UtcNow);
                        await credentialIntents.QueueDeleteInCurrentTransactionAsync(
                            CredentialFileKind.Connector,
                            credentialReference,
                            transactionCancellationToken);
                    }
                },
                cancellationToken);
        }

        return CommandResult<InfrastructureConnectionView>.Succeeded(
            InfrastructureConnectionView.From(connection));
    }
}

// ABOUTME: Disables an enabled partner-owned Coolify connection without deleting its evidence.
// ABOUTME: Preserves manual validation and the existing transactional state transition.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Infrastructure;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.InfrastructureConnections;

public sealed class DisableCoolifyConnectionCommandHandler(
    ActivePartnerConnectionAccess access,
    IInfrastructureConnectionRepository connections,
    IUnitOfWork unitOfWork,
    IClock clock)
    : IRequestHandler<DisableCoolifyConnectionCommand, CommandResult<InfrastructureConnectionView>>
{
    public async Task<CommandResult<InfrastructureConnectionView>> Handle(
        DisableCoolifyConnectionCommand request,
        CancellationToken cancellationToken)
    {
        await new ConnectionIdCommandValidator<DisableCoolifyConnectionCommand>(
                command => command.ConnectionId)
            .ValidateAndThrowAsync(request, cancellationToken);
        var connectionResult = await access.GetConnectionAsync(request.ConnectionId, cancellationToken);
        if (!connectionResult.IsSuccess)
        {
            return CommandResult<InfrastructureConnectionView>.Failed(connectionResult.Error!);
        }

        var connection = connectionResult.Value!;
        if (connection.Status == InfrastructureConnectionStatus.Revoked)
        {
            return CommandResult<InfrastructureConnectionView>.Failed(new ApplicationError(
                "coolify_connection_revoked",
                ApplicationErrorCategory.Conflict,
                "A revoked Coolify connection cannot be changed."));
        }

        if (connection.Status == InfrastructureConnectionStatus.Enabled)
        {
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    connection = await connections.ReloadAsync(connection.Id, transactionCancellationToken)
                        ?? throw new InvalidOperationException("The Coolify connection could not be reloaded.");
                    connection.SetEnabled(false, clock.UtcNow);
                },
                cancellationToken);
        }

        return CommandResult<InfrastructureConnectionView>.Succeeded(
            InfrastructureConnectionView.From(connection));
    }
}

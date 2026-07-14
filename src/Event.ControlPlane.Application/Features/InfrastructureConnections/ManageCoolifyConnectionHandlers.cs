// ABOUTME: Validates, disables, and revokes partner-owned Coolify connections through explicit state changes.
// ABOUTME: Persists provider observations after external calls and performs credential deletion only after commit.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Infrastructure;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.InfrastructureConnections;

public sealed class ValidateCoolifyConnectionCommandHandler(
    ActivePartnerConnectionAccess access,
    ICoolifyClient coolifyClient,
    IUnitOfWork unitOfWork,
    IClock clock)
    : IRequestHandler<ValidateCoolifyConnectionCommand, CommandResult<InfrastructureConnectionView>>
{
    public async Task<CommandResult<InfrastructureConnectionView>> Handle(
        ValidateCoolifyConnectionCommand request,
        CancellationToken cancellationToken)
    {
        await new ConnectionIdCommandValidator<ValidateCoolifyConnectionCommand>(
                command => command.ConnectionId)
            .ValidateAndThrowAsync(request, cancellationToken);
        var connectionResult = await access.GetConnectionAsync(request.ConnectionId, cancellationToken);
        if (!connectionResult.IsSuccess)
        {
            return CommandResult<InfrastructureConnectionView>.Failed(connectionResult.Error!);
        }

        var connection = connectionResult.Value!;
        if (connection.Status != InfrastructureConnectionStatus.Enabled)
        {
            return ConnectionMustBeEnabled();
        }

        if (!connection.DeclaredTokenPermissions.Contains(CoolifyTokenPermission.Read))
        {
            return CommandResult<InfrastructureConnectionView>.Failed(new ApplicationError(
                "coolify_token_permissions_not_configured",
                ApplicationErrorCategory.Conflict,
                "Rotate the Coolify credential and declare its non-root token permissions before validation."));
        }

        var validation = await coolifyClient.ValidateConnectionAsync(
            connection.Endpoint,
            connection.TeamReference,
            new ConnectorCredentialReference(connection.CredentialReference),
            cancellationToken);
        var now = clock.UtcNow;
        await unitOfWork.ExecuteInTransactionAsync(
            transactionCancellationToken =>
            {
                if (validation.IsSuccess)
                {
                    connection.RecordSuccessfulValidation(
                        validation.Value!.ProviderVersion,
                        validation.Value.SnapshotVersion,
                        validation.Value.EffectiveFor(connection.DeclaredTokenPermissions),
                        now);
                }
                else
                {
                    connection.RecordFailedValidation(validation.Error!.Code, now);
                }

                return Task.CompletedTask;
            },
            cancellationToken);
        return validation.IsSuccess
            ? CommandResult<InfrastructureConnectionView>.Succeeded(
                InfrastructureConnectionView.From(connection))
            : CommandResult<InfrastructureConnectionView>.Failed(validation.Error!);
    }

    private static CommandResult<InfrastructureConnectionView> ConnectionMustBeEnabled() =>
        CommandResult<InfrastructureConnectionView>.Failed(new ApplicationError(
            "coolify_connection_not_enabled",
            ApplicationErrorCategory.Conflict,
            "The Coolify connection must be enabled."));
}

public sealed class DisableCoolifyConnectionCommandHandler(
    ActivePartnerConnectionAccess access,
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
                transactionCancellationToken =>
                {
                    connection.SetEnabled(false, clock.UtcNow);
                    return Task.CompletedTask;
                },
                cancellationToken);
        }

        return CommandResult<InfrastructureConnectionView>.Succeeded(
            InfrastructureConnectionView.From(connection));
    }
}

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

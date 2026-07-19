// ABOUTME: Validates partner-owned Coolify connections and records provider observations.
// ABOUTME: Preserves manual validation and persists observations only after the external call.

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
    IInfrastructureConnectionRepository connections,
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

        var validatedCredentialReference = connection.RequireCredentialReference();
        var validation = await coolifyClient.ValidateConnectionAsync(
            connection.Endpoint,
            connection.TeamReference,
            new ConnectorCredentialReference(validatedCredentialReference),
            cancellationToken);
        var now = clock.UtcNow;
        var credentialChanged = false;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                connection = await connections.ReloadAsync(connection.Id, transactionCancellationToken)
                    ?? throw new InvalidOperationException("The Coolify connection could not be reloaded.");
                if (connection.Status != InfrastructureConnectionStatus.Enabled
                    || !string.Equals(
                        connection.CredentialReference,
                        validatedCredentialReference,
                        StringComparison.Ordinal))
                {
                    credentialChanged = true;
                    return;
                }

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
            },
            cancellationToken);
        if (credentialChanged)
        {
            return CommandResult<InfrastructureConnectionView>.Failed(new ApplicationError(
                "coolify_credential_changed",
                ApplicationErrorCategory.Conflict,
                "The Coolify credential changed during validation. Retry the validation."));
        }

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

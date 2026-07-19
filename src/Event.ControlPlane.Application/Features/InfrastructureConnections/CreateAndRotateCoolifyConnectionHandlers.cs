// ABOUTME: Creates and rotates Coolify connections with staged, pre-commit credential validation.
// ABOUTME: Preserves candidate credentials after ambiguous commits and never replaces known-good data early.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Security;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.InfrastructureConnections;

public sealed class RotateCoolifyCredentialCommandHandler(
    ActivePartnerConnectionAccess access,
    IInfrastructureConnectionRepository connections,
    IConnectorCredentialStore credentialStore,
    ICoolifyClient coolifyClient,
    IUnitOfWork unitOfWork,
    IClock clock,
    CredentialFileIntentCoordinator credentialIntents)
    : IRequestHandler<RotateCoolifyCredentialCommand, CommandResult<InfrastructureConnectionView>>
{
    public async Task<CommandResult<InfrastructureConnectionView>> Handle(
        RotateCoolifyCredentialCommand request,
        CancellationToken cancellationToken)
    {
        await new RotateCoolifyCredentialCommandValidator()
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

        var candidateReference = credentialStore.ReserveReference();
        var stagedIntent = (await credentialIntents.StageAsync(
            [(CredentialFileKind.Connector, candidateReference.Value)],
            cancellationToken))[0];
        try
        {
            await credentialStore.StoreAsync(
                candidateReference,
                request.Credential,
                cancellationToken);
        }
        catch
        {
            await credentialIntents.AbandonBestEffortAsync([stagedIntent.Id]);
            throw;
        }
        CommandResult<CoolifyConnectionCapabilities> validation;
        try
        {
            validation = await coolifyClient.ValidateConnectionAsync(
                connection.Endpoint,
                connection.TeamReference,
                candidateReference,
                cancellationToken);
        }
        catch
        {
            await credentialIntents.AbandonBestEffortAsync([stagedIntent.Id]);
            throw;
        }

        if (!validation.IsSuccess)
        {
            await credentialIntents.AbandonBestEffortAsync([stagedIntent.Id]);
            return CommandResult<InfrastructureConnectionView>.Failed(validation.Error!);
        }

        var now = clock.UtcNow;
        try
        {
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    connection = await connections.ReloadAsync(connection.Id, transactionCancellationToken)
                        ?? throw new InvalidOperationException("The Coolify connection could not be reloaded.");
                    var previousReference = new ConnectorCredentialReference(
                        connection.RequireCredentialReference());
                    connection.ReplaceCredentialReference(candidateReference.Value, now);
                    connection.ReplaceDeclaredTokenPermissions(request.TokenPermissions, now);
                    connection.RecordSuccessfulValidation(
                        validation.Value!.ProviderVersion,
                        validation.Value.SnapshotVersion,
                        validation.Value.EffectiveFor(request.TokenPermissions),
                        now);
                    await credentialIntents.BindInCurrentTransactionAsync(
                        stagedIntent.Id,
                        transactionCancellationToken);
                    await credentialIntents.QueueDeleteInCurrentTransactionAsync(
                        CredentialFileKind.Connector,
                        previousReference.Value,
                        transactionCancellationToken);
                },
                cancellationToken);
        }
        catch (Exception exception) when (exception is not TransactionCommitUnknownException)
        {
            await credentialIntents.AbandonBestEffortAsync([stagedIntent.Id]);
            throw;
        }

        return CommandResult<InfrastructureConnectionView>.Succeeded(
            InfrastructureConnectionView.From(connection));
    }

    private static CommandResult<InfrastructureConnectionView> ConnectionMustBeEnabled() =>
        CommandResult<InfrastructureConnectionView>.Failed(new ApplicationError(
            "coolify_connection_not_enabled",
            ApplicationErrorCategory.Conflict,
            "The Coolify connection must be enabled."));
}

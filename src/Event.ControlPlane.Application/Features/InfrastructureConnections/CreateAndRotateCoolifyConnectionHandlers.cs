// ABOUTME: Creates and rotates Coolify connections with staged, pre-commit credential validation.
// ABOUTME: Preserves candidate credentials after ambiguous commits and never replaces known-good data early.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Infrastructure;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Event.ControlPlane.Application.Features.InfrastructureConnections;

public sealed class CreateCoolifyConnectionCommandHandler(
    ActivePartnerConnectionAccess access,
    IInfrastructureConnectionRepository connections,
    IConnectorCredentialStore credentialStore,
    ICoolifyClient coolifyClient,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<CreateCoolifyConnectionCommand, CommandResult<InfrastructureConnectionView>>
{
    public async Task<CommandResult<InfrastructureConnectionView>> Handle(
        CreateCoolifyConnectionCommand request,
        CancellationToken cancellationToken)
    {
        await new CreateCoolifyConnectionCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var partnerResult = await access.GetPartnerAsync(cancellationToken);
        if (!partnerResult.IsSuccess)
        {
            return CommandResult<InfrastructureConnectionView>.Failed(partnerResult.Error!);
        }

        var credentialReference = await credentialStore.StoreAsync(
            request.Credential,
            cancellationToken);
        CommandResult<CoolifyConnectionCapabilities> validation;
        try
        {
            validation = await coolifyClient.ValidateConnectionAsync(
                request.Endpoint,
                request.TeamReference,
                credentialReference,
                cancellationToken);
        }
        catch
        {
            await credentialStore.RevokeAsync(credentialReference, CancellationToken.None);
            throw;
        }

        if (!validation.IsSuccess)
        {
            await credentialStore.RevokeAsync(credentialReference, CancellationToken.None);
            return CommandResult<InfrastructureConnectionView>.Failed(validation.Error!);
        }

        var now = clock.UtcNow;
        InfrastructureConnection connection;
        try
        {
            connection = InfrastructureConnection.CreateCoolify(
                uuidGenerator.New(),
                partnerResult.Value!.Id,
                request.Endpoint,
                request.TeamReference,
                credentialReference.Value,
                request.TokenPermissions,
                now);
            connection.RecordSuccessfulValidation(
                validation.Value!.ProviderVersion,
                validation.Value.SnapshotVersion,
                validation.Value.EffectiveFor(request.TokenPermissions),
                now);
        }
        catch
        {
            await credentialStore.RevokeAsync(credentialReference, CancellationToken.None);
            throw;
        }

        await unitOfWork.ExecuteInTransactionAsync(
            transactionCancellationToken =>
                connections.AddAsync(connection, transactionCancellationToken),
            cancellationToken);
        return CommandResult<InfrastructureConnectionView>.Succeeded(
            InfrastructureConnectionView.From(connection));
    }
}

public sealed class RotateCoolifyCredentialCommandHandler(
    ActivePartnerConnectionAccess access,
    IConnectorCredentialStore credentialStore,
    ICoolifyClient coolifyClient,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<RotateCoolifyCredentialCommandHandler> logger)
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

        var candidateReference = await credentialStore.StoreAsync(
            request.Credential,
            cancellationToken);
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
            await credentialStore.RevokeAsync(candidateReference, CancellationToken.None);
            throw;
        }

        if (!validation.IsSuccess)
        {
            await credentialStore.RevokeAsync(candidateReference, CancellationToken.None);
            return CommandResult<InfrastructureConnectionView>.Failed(validation.Error!);
        }

        var previousReference = new ConnectorCredentialReference(connection.CredentialReference);
        var now = clock.UtcNow;
        await unitOfWork.ExecuteInTransactionAsync(
            transactionCancellationToken =>
            {
                connection.ReplaceCredentialReference(candidateReference.Value, now);
                connection.ReplaceDeclaredTokenPermissions(request.TokenPermissions, now);
                connection.RecordSuccessfulValidation(
                    validation.Value!.ProviderVersion,
                    validation.Value.SnapshotVersion,
                    validation.Value.EffectiveFor(request.TokenPermissions),
                    now);
                return Task.CompletedTask;
            },
            cancellationToken);
        try
        {
            await credentialStore.RevokeAsync(previousReference, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Previous Coolify credential cleanup remains pending after rotation: {FailureType}",
                exception.GetType().Name);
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

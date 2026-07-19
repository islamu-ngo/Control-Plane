// ABOUTME: Creates Coolify connections after staged credential and provider validation.
// ABOUTME: Revokes failed candidate credentials and persists only validated connection state.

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

public sealed class CreateCoolifyConnectionCommandHandler(
    ActivePartnerConnectionAccess access,
    IInfrastructureConnectionRepository connections,
    IConnectorCredentialStore credentialStore,
    CredentialFileIntentCoordinator credentialIntents,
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

        var partnerAccountId = partnerResult.Value!.Id;
        var credentialReference = credentialStore.ReserveReference();
        var stagedIntent = (await credentialIntents.StageAsync(
            [(CredentialFileKind.Connector, credentialReference.Value)],
            cancellationToken))[0];
        try
        {
            await credentialStore.StoreAsync(
                credentialReference,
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
                request.Endpoint,
                request.TeamReference,
                credentialReference,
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
        var connectionId = uuidGenerator.New();
        CommandResult<InfrastructureConnection> persisted;
        try
        {
            persisted = await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    var currentPartner = await access.GetPartnerAsync(transactionCancellationToken);
                    if (!currentPartner.IsSuccess || currentPartner.Value!.Id != partnerAccountId)
                    {
                        return CommandResult<InfrastructureConnection>.Failed(
                            currentPartner.IsSuccess
                                ? new ApplicationError(
                                    "partner_not_bootstrapped",
                                    ApplicationErrorCategory.Conflict,
                                    "Bootstrap the partner account before configuring infrastructure.")
                                : currentPartner.Error!);
                    }

                    var created = InfrastructureConnection.CreateCoolify(
                        connectionId,
                        partnerAccountId,
                        request.Endpoint,
                        request.TeamReference,
                        credentialReference.Value,
                        request.TokenPermissions,
                        now);
                    created.RecordSuccessfulValidation(
                        validation.Value!.ProviderVersion,
                        validation.Value.SnapshotVersion,
                        validation.Value.EffectiveFor(request.TokenPermissions),
                        now);
                    await connections.AddAsync(created, transactionCancellationToken);
                    await credentialIntents.BindInCurrentTransactionAsync(
                        stagedIntent.Id,
                        transactionCancellationToken);
                    return CommandResult<InfrastructureConnection>.Succeeded(created);
                },
                cancellationToken);
        }
        catch (Exception exception) when (exception is not TransactionCommitUnknownException)
        {
            await credentialIntents.AbandonBestEffortAsync([stagedIntent.Id]);
            throw;
        }

        if (!persisted.IsSuccess)
        {
            await credentialIntents.AbandonBestEffortAsync([stagedIntent.Id]);
            return CommandResult<InfrastructureConnectionView>.Failed(persisted.Error!);
        }

        return CommandResult<InfrastructureConnectionView>.Succeeded(
            InfrastructureConnectionView.From(persisted.Value!));
    }
}

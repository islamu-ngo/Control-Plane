// ABOUTME: Creates Coolify connections after staged credential and provider validation.
// ABOUTME: Revokes failed candidate credentials and persists only validated connection state.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Infrastructure;
using FluentValidation;
using MediatR;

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

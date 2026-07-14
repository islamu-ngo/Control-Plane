// ABOUTME: Creates customer accounts for a bound partner-machine identity through the existing aggregate.
// ABOUTME: Records idempotency and machine audit evidence atomically without weakening human customer access.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record CreatePartnerCustomerAccountCommand(
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    string IdempotencyKey)
    : IRequest<CommandResult<CustomerAccountView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.CustomersCreate;
}

public sealed class CreatePartnerCustomerAccountCommandHandler(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    ControlPlaneCapacityPolicyService capacity,
    IdempotencyService idempotency,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<CreatePartnerCustomerAccountCommand, CommandResult<CustomerAccountView>>
{
    private static readonly TimeSpan IdempotencyRetention = TimeSpan.FromHours(24);

    public async Task<CommandResult<CustomerAccountView>> Handle(
        CreatePartnerCustomerAccountCommand request,
        CancellationToken cancellationToken)
    {
        await new CreatePartnerCustomerAccountCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var partner = currentActor.PartnerAccountId is { Version: 7 } partnerAccountId
            ? await partnerAccounts.GetByIdAsync(partnerAccountId, cancellationToken)
            : null;
        if (partner is null || partner.Status != AccountStatus.Active)
        {
            return Failed(
                "partner_account_not_found",
                "The partner account was not found.",
                ApplicationErrorCategory.NotFound);
        }

        var displayName = request.DisplayName.Trim();
        var externalReference = request.ExternalReference?.Trim();
        var attributionReference = request.CommercialAttributionReference?.Trim();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(
            '\n',
            displayName,
            externalReference ?? string.Empty,
            attributionReference ?? string.Empty)));
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var decision = await idempotency.BeginAsync(
                    "partner-customers.create",
                    partner.Id.ToString("D"),
                    request.IdempotencyKey,
                    hash,
                    IdempotencyRetention,
                    transactionCancellationToken);
                if (decision.Decision != IdempotencyDecision.Acquired)
                {
                    return await ResolveExistingAsync(
                        decision,
                        partner.Id,
                        transactionCancellationToken);
                }

                await capacity.AcquireLockAsync(partner, transactionCancellationToken);
                var lockedPartner = await partnerAccounts.ReloadAsync(
                    partner.Id,
                    transactionCancellationToken);
                if (lockedPartner is null || lockedPartner.Status != AccountStatus.Active)
                {
                    const string code = "partner_account_not_found";
                    if (!await idempotency.FailAsync(
                            decision.RecordId,
                            404,
                            JsonSerializer.Serialize(new StoredCustomerWrite(Guid.Empty, code)),
                            transactionCancellationToken))
                    {
                        throw new InvalidOperationException(
                            "The partner status rejection could not be recorded.");
                    }

                    return Failed(
                        code,
                        "The partner account was not found.",
                        ApplicationErrorCategory.NotFound);
                }

                var existing = externalReference is null
                    ? null
                    : await customerAccounts.GetByExternalReferenceAsync(
                        lockedPartner.Id,
                        externalReference,
                        transactionCancellationToken);
                if (existing is not null)
                {
                    return await ResolveExternalReferenceAsync(
                        decision.RecordId,
                        existing,
                        displayName,
                        attributionReference,
                        transactionCancellationToken);
                }

                var capacityError = await capacity.CheckActiveCustomerCapacityAsync(
                    lockedPartner,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    if (!await idempotency.FailAsync(
                            decision.RecordId,
                            409,
                            JsonSerializer.Serialize(new StoredCustomerWrite(
                                Guid.Empty,
                                capacityError.Code)),
                            transactionCancellationToken))
                    {
                        throw new InvalidOperationException(
                            "The customer capacity rejection could not be recorded.");
                    }
                    return CommandResult<CustomerAccountView>.Failed(capacityError);
                }

                var now = clock.UtcNow;
                var customer = CustomerAccount.Create(
                    uuidGenerator.New(),
                    lockedPartner.Id,
                    displayName,
                    externalReference,
                    attributionReference,
                    now);
                if (!await customerAccounts.TryAddAsync(customer, transactionCancellationToken))
                {
                    existing = await customerAccounts.GetByExternalReferenceAsync(
                        lockedPartner.Id,
                        externalReference!,
                        transactionCancellationToken);
                    if (existing is null)
                    {
                        throw new InvalidOperationException(
                            "The competing customer account could not be loaded.");
                    }

                    return await ResolveExternalReferenceAsync(
                        decision.RecordId,
                        existing,
                        displayName,
                        attributionReference,
                        transactionCancellationToken);
                }

                await auditWriter.AppendAsync(
                    AuditEntry.Create(
                        uuidGenerator.New(),
                        AuditActorKind.Machine,
                        currentActor.Subject!,
                        "customer.created",
                        "customer-account",
                        customer.Id.ToString("D"),
                        AuditOutcome.Succeeded,
                        requestContext.CorrelationId,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["partnerAccountId"] = lockedPartner.Id.ToString("D")
                        },
                        now),
                    transactionCancellationToken);
                await CompleteAsync(decision.RecordId, customer.Id, transactionCancellationToken);

                return CommandResult<CustomerAccountView>.Succeeded(CustomerAccountView.From(customer));
            },
            cancellationToken);
    }

    private async Task<CommandResult<CustomerAccountView>> ResolveExternalReferenceAsync(
        Guid idempotencyRecordId,
        CustomerAccount existing,
        string displayName,
        string? attributionReference,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(existing.DisplayName, displayName, StringComparison.Ordinal)
            || !string.Equals(
                existing.CommercialAttributionReference,
                attributionReference,
                StringComparison.Ordinal))
        {
            var stored = JsonSerializer.Serialize(new StoredCustomerWrite(
                existing.Id,
                "customer_external_reference_conflict"));
            if (!await idempotency.FailAsync(
                    idempotencyRecordId,
                    409,
                    stored,
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    "The customer idempotency conflict could not be recorded.");
            }

            return Failed(
                "customer_external_reference_conflict",
                "The customer external reference already identifies a different request.");
        }

        await CompleteAsync(idempotencyRecordId, existing.Id, cancellationToken);
        return CommandResult<CustomerAccountView>.Succeeded(CustomerAccountView.From(existing));
    }

    private async Task CompleteAsync(
        Guid idempotencyRecordId,
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        var stored = JsonSerializer.Serialize(new StoredCustomerWrite(customerAccountId, null));
        if (!await idempotency.CompleteAsync(
                idempotencyRecordId,
                201,
                stored,
                cancellationToken))
        {
            throw new InvalidOperationException("The customer idempotency result could not be recorded.");
        }
    }

    private async Task<CommandResult<CustomerAccountView>> ResolveExistingAsync(
        IdempotencyDecisionResult decision,
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        if (decision.Decision == IdempotencyDecision.Replay)
        {
            var stored = ReadStored(decision.Result);
            if (stored?.ErrorCode is { } errorCode)
            {
                return Failed(errorCode, "The idempotent customer write was rejected.");
            }

            var customer = stored is null
                ? null
                : await customerAccounts.GetByIdAsync(stored.CustomerAccountId, cancellationToken);
            if (customer is not null && customer.PartnerAccountId == partnerAccountId)
            {
                return CommandResult<CustomerAccountView>.Succeeded(CustomerAccountView.From(customer));
            }
        }

        return decision.Decision switch
        {
            IdempotencyDecision.Conflict => Failed(
                "idempotency_key_conflict",
                "The Idempotency-Key was already used for a different request."),
            IdempotencyDecision.Expired => Failed(
                "idempotency_key_expired",
                "The Idempotency-Key reservation has expired and cannot be reused."),
            _ => Failed(
                "idempotency_request_in_progress",
                "An identical customer request is still being committed.")
        };
    }

    private static StoredCustomerWrite? ReadStored(string? value)
    {
        try
        {
            return JsonSerializer.Deserialize<StoredCustomerWrite>(value ?? string.Empty);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static CommandResult<CustomerAccountView> Failed(
        string code,
        string message,
        ApplicationErrorCategory category = ApplicationErrorCategory.Conflict) =>
        CommandResult<CustomerAccountView>.Failed(new ApplicationError(
            code,
            category,
            message));

    private sealed record StoredCustomerWrite(Guid CustomerAccountId, string? ErrorCode);
}

internal sealed class CreatePartnerCustomerAccountCommandValidator
    : AbstractValidator<CreatePartnerCustomerAccountCommand>
{
    public CreatePartnerCustomerAccountCommandValidator()
    {
        RuleFor(request => request.DisplayName).NotEmpty().MaximumLength(200);
        RuleFor(request => request.ExternalReference).MaximumLength(100);
        RuleFor(request => request.CommercialAttributionReference).MaximumLength(100);
        RuleFor(request => request.IdempotencyKey)
            .NotEmpty()
            .MaximumLength(200)
            .Must(value => value.All(character => character is >= '!' and <= '~'));
    }
}

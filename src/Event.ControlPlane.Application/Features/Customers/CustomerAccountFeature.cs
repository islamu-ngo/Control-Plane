// ABOUTME: Creates and reads customer accounts within the installation's active partner boundary.
// ABOUTME: Generates ownership identifiers server-side and returns only secret-free account metadata.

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

public sealed record CustomerAccountView(
    Guid Id,
    Guid PartnerAccountId,
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    AccountStatus Status,
    long Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    internal static CustomerAccountView From(CustomerAccount customer) =>
        new(
            customer.Id,
            customer.PartnerAccountId,
            customer.DisplayName,
            customer.ExternalReference,
            customer.CommercialAttributionReference,
            customer.Status,
            customer.Revision,
            customer.CreatedAt,
            customer.UpdatedAt);
}

public sealed record CreateCustomerAccountCommand(
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    string IdempotencyKey)
    : IRequest<CommandResult<CustomerAccountView>>, IAuthorizedRequest;

public sealed record UpdateCustomerAccountCommand(
    Guid CustomerAccountId,
    long ExpectedRevision,
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    string IdempotencyKey)
    : IRequest<CommandResult<CustomerAccountView>>, IAuthorizedRequest;

public sealed record ArchiveCustomerAccountCommand(
    Guid CustomerAccountId,
    long ExpectedRevision,
    string IdempotencyKey)
    : IRequest<CommandResult<CustomerAccountView>>, IAuthorizedRequest;

public sealed record RestoreCustomerAccountCommand(
    Guid CustomerAccountId,
    long ExpectedRevision,
    string IdempotencyKey)
    : IRequest<CommandResult<CustomerAccountView>>, IAuthorizedRequest;

public sealed record GetCustomerAccountQuery(Guid CustomerAccountId)
    : IRequest<CommandResult<CustomerAccountView>>, IAuthorizedRequest;

public sealed class CreateCustomerAccountCommandHandler(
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
    : IRequestHandler<CreateCustomerAccountCommand, CommandResult<CustomerAccountView>>,
      IRequestHandler<UpdateCustomerAccountCommand, CommandResult<CustomerAccountView>>,
      IRequestHandler<ArchiveCustomerAccountCommand, CommandResult<CustomerAccountView>>,
      IRequestHandler<RestoreCustomerAccountCommand, CommandResult<CustomerAccountView>>
{
    private static readonly TimeSpan IdempotencyRetention = TimeSpan.FromHours(24);

    public async Task<CommandResult<CustomerAccountView>> Handle(
        CreateCustomerAccountCommand request,
        CancellationToken cancellationToken)
    {
        await new CreateCustomerAccountCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        return await MutateAsync(
            "customers.create",
            request.IdempotencyKey,
            Hash(
                request.DisplayName.Trim(),
                request.ExternalReference?.Trim() ?? string.Empty,
                request.CommercialAttributionReference?.Trim() ?? string.Empty),
            null,
            async transactionCancellationToken =>
            {
                var activePartner = await partnerAccounts.GetActiveAsync(transactionCancellationToken);
                if (activePartner is null)
                {
                    return CommandResult<CustomerAccountView>.Failed(new ApplicationError(
                        "partner_not_bootstrapped",
                        ApplicationErrorCategory.NotFound,
                        "This Control Plane does not have an active partner account."));
                }

                await capacity.AcquireLockAsync(activePartner, transactionCancellationToken);
                activePartner = await partnerAccounts.ReloadAsync(
                    activePartner.Id,
                    transactionCancellationToken);
                if (activePartner is null || activePartner.Status != AccountStatus.Active)
                {
                    return CommandResult<CustomerAccountView>.Failed(new ApplicationError(
                        "partner_not_bootstrapped",
                        ApplicationErrorCategory.NotFound,
                        "This Control Plane does not have an active partner account."));
                }

                var capacityError = await capacity.CheckActiveCustomerCapacityAsync(
                    activePartner,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    return CommandResult<CustomerAccountView>.Failed(capacityError);
                }

                var externalReference = Normalize(request.ExternalReference);
                if (externalReference is not null
                    && await customerAccounts.GetByExternalReferenceAsync(
                        activePartner.Id,
                        externalReference,
                        transactionCancellationToken) is not null)
                {
                    return Failed(
                        "customer_external_reference_conflict",
                        "The customer external reference is already in use.");
                }

                var customer = CustomerAccount.Create(
                    uuidGenerator.New(),
                    activePartner.Id,
                    request.DisplayName.Trim(),
                    externalReference,
                    Normalize(request.CommercialAttributionReference),
                    clock.UtcNow);
                if (!await customerAccounts.TryAddAsync(customer, transactionCancellationToken))
                {
                    return Failed(
                        "customer_external_reference_conflict",
                        "The customer external reference is already in use.");
                }

                await AppendAuditAsync("customer.created", customer, transactionCancellationToken);
                return CommandResult<CustomerAccountView>.Succeeded(CustomerAccountView.From(customer));
            },
            cancellationToken);
    }

    public async Task<CommandResult<CustomerAccountView>> Handle(
        UpdateCustomerAccountCommand request,
        CancellationToken cancellationToken)
    {
        await new UpdateCustomerAccountCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        return await MutateAsync(
            "customers.update",
            request.IdempotencyKey,
            Hash(
                request.CustomerAccountId.ToString("D"),
                request.ExpectedRevision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                request.DisplayName.Trim(),
                request.ExternalReference?.Trim() ?? string.Empty,
                request.CommercialAttributionReference?.Trim() ?? string.Empty),
            request.CustomerAccountId,
            async transactionCancellationToken =>
            {
                var context = await LoadAsync(request.CustomerAccountId, transactionCancellationToken);
                if (!context.IsSuccess)
                {
                    return CommandResult<CustomerAccountView>.Failed(context.Error!);
                }

                context = await LockAndReloadAsync(context.Value!, transactionCancellationToken);
                if (!context.IsSuccess)
                {
                    return CommandResult<CustomerAccountView>.Failed(context.Error!);
                }

                var (partner, customer) = context.Value!;
                var stateError = ValidateMutable(customer, request.ExpectedRevision);
                if (stateError is not null)
                {
                    return CommandResult<CustomerAccountView>.Failed(stateError);
                }

                var externalReference = Normalize(request.ExternalReference);
                var existing = externalReference is null
                    ? null
                    : await customerAccounts.GetByExternalReferenceAsync(
                        partner.Id,
                        externalReference,
                        transactionCancellationToken);
                if (existing is not null && existing.Id != customer.Id)
                {
                    return Failed(
                        "customer_external_reference_conflict",
                        "The customer external reference is already in use.");
                }

                customer.Update(
                    request.DisplayName.Trim(),
                    externalReference,
                    Normalize(request.CommercialAttributionReference),
                    clock.UtcNow);
                await AppendAuditAsync("customer.updated", customer, transactionCancellationToken);
                return CommandResult<CustomerAccountView>.Succeeded(CustomerAccountView.From(customer));
            },
            cancellationToken);
    }

    public async Task<CommandResult<CustomerAccountView>> Handle(
        ArchiveCustomerAccountCommand request,
        CancellationToken cancellationToken)
    {
        await new ArchiveCustomerAccountCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        return await ChangeStatusAsync(
            request.CustomerAccountId,
            request.ExpectedRevision,
            request.IdempotencyKey,
            AccountStatus.Inactive,
            "customers.archive",
            "customer.archived",
            cancellationToken);
    }

    public async Task<CommandResult<CustomerAccountView>> Handle(
        RestoreCustomerAccountCommand request,
        CancellationToken cancellationToken)
    {
        await new RestoreCustomerAccountCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        return await ChangeStatusAsync(
            request.CustomerAccountId,
            request.ExpectedRevision,
            request.IdempotencyKey,
            AccountStatus.Active,
            "customers.restore",
            "customer.restored",
            cancellationToken);
    }

    private async Task<CommandResult<CustomerAccountView>> ChangeStatusAsync(
        Guid customerAccountId,
        long expectedRevision,
        string idempotencyKey,
        AccountStatus targetStatus,
        string route,
        string action,
        CancellationToken cancellationToken) =>
        await MutateAsync(
            route,
            idempotencyKey,
            Hash(
                customerAccountId.ToString("D"),
                expectedRevision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                targetStatus.ToString()),
            customerAccountId,
            async transactionCancellationToken =>
            {
                var context = await LoadAsync(customerAccountId, transactionCancellationToken);
                if (!context.IsSuccess)
                {
                    return CommandResult<CustomerAccountView>.Failed(context.Error!);
                }

                context = await LockAndReloadAsync(context.Value!, transactionCancellationToken);
                if (!context.IsSuccess)
                {
                    return CommandResult<CustomerAccountView>.Failed(context.Error!);
                }

                var (partner, customer) = context.Value!;
                if (customer.Revision != expectedRevision)
                {
                    return Failed(
                        "customer_revision_mismatch",
                        "The customer changed; reload before retrying.");
                }

                if (customer.Status == targetStatus)
                {
                    return Failed(
                        targetStatus == AccountStatus.Active
                            ? "customer_already_active"
                            : "customer_already_archived",
                        "The customer is already in the requested lifecycle state.");
                }

                if (targetStatus == AccountStatus.Active)
                {
                    var capacityError = await capacity.CheckActiveCustomerCapacityAsync(
                        partner,
                        transactionCancellationToken);
                    if (capacityError is not null)
                    {
                        return CommandResult<CustomerAccountView>.Failed(capacityError);
                    }
                }

                customer.SetStatus(targetStatus, clock.UtcNow);
                await AppendAuditAsync(action, customer, transactionCancellationToken);
                return CommandResult<CustomerAccountView>.Succeeded(CustomerAccountView.From(customer));
            },
            cancellationToken);

    private async Task<CommandResult<CustomerAccountView>> MutateAsync(
        string route,
        string idempotencyKey,
        byte[] requestHash,
        Guid? customerAccountId,
        Func<CancellationToken, Task<CommandResult<CustomerAccountView>>> mutation,
        CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var decision = await idempotency.BeginAsync(
                    route,
                    currentActor.Subject!,
                    idempotencyKey,
                    requestHash,
                    IdempotencyRetention,
                    transactionCancellationToken);
                if (decision.Decision != IdempotencyDecision.Acquired)
                {
                    return ResolveExisting(decision);
                }

                var result = await mutation(transactionCancellationToken);
                var stored = JsonSerializer.Serialize(new StoredCustomerMutation(
                    result.Value,
                    result.Error?.Code,
                    result.Error?.RedactedMessage,
                    result.Error?.Category));
                var completed = result.IsSuccess
                    ? await idempotency.CompleteAsync(
                        decision.RecordId,
                        customerAccountId is null ? 201 : 200,
                        stored,
                        transactionCancellationToken)
                    : await idempotency.FailAsync(
                        decision.RecordId,
                        result.Error!.Category == ApplicationErrorCategory.NotFound ? 404 : 409,
                        stored,
                        transactionCancellationToken);
                if (!completed)
                {
                    throw new InvalidOperationException("The customer idempotency result could not be recorded.");
                }

                return result;
            },
            cancellationToken);

    private static CommandResult<CustomerAccountView> ResolveExisting(
        IdempotencyDecisionResult decision)
    {
        if (decision.Decision == IdempotencyDecision.Replay)
        {
            try
            {
                var stored = JsonSerializer.Deserialize<StoredCustomerMutation>(decision.Result ?? string.Empty);
                if (stored?.Customer is not null)
                {
                    return CommandResult<CustomerAccountView>.Succeeded(stored.Customer);
                }

                if (stored?.ErrorCode is not null)
                {
                    return CommandResult<CustomerAccountView>.Failed(new ApplicationError(
                        stored.ErrorCode,
                        stored.ErrorCategory ?? ApplicationErrorCategory.Conflict,
                        stored.ErrorMessage ?? "The customer write was rejected."));
                }
            }
            catch (JsonException)
            {
                return Failed("idempotency_result_invalid", "The stored customer result is invalid.");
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

    private async Task<CommandResult<CustomerOwner>> LoadAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        var customer = await customerAccounts.GetByIdAsync(customerAccountId, cancellationToken);
        return partner is null || customer is null || customer.PartnerAccountId != partner.Id
            ? CommandResult<CustomerOwner>.Failed(new ApplicationError(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found."))
            : CommandResult<CustomerOwner>.Succeeded(new(partner, customer));
    }

    private async Task<CommandResult<CustomerOwner>> LockAndReloadAsync(
        CustomerOwner owner,
        CancellationToken cancellationToken)
    {
        await capacity.AcquireLockAsync(owner.Partner, cancellationToken);
        var partner = await partnerAccounts.ReloadAsync(owner.Partner.Id, cancellationToken);
        var customer = await customerAccounts.ReloadAsync(owner.Customer.Id, cancellationToken);
        return partner is null
            || partner.Status != AccountStatus.Active
            || customer is null
            || customer.PartnerAccountId != partner.Id
            ? CommandResult<CustomerOwner>.Failed(new ApplicationError(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found."))
            : CommandResult<CustomerOwner>.Succeeded(new(partner, customer));
    }

    private async Task AppendAuditAsync(
        string action,
        CustomerAccount customer,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.HumanOperator,
                currentActor.Subject!,
                action,
                "customer-account",
                customer.Id.ToString("D"),
                AuditOutcome.Succeeded,
                requestContext.CorrelationId,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["partnerAccountId"] = customer.PartnerAccountId.ToString("D"),
                    ["customerAccountId"] = customer.Id.ToString("D"),
                    ["status"] = customer.Status.ToString(),
                    ["revision"] = customer.Revision.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                },
                now),
            cancellationToken);
    }

    private static ApplicationError? ValidateMutable(CustomerAccount customer, long expectedRevision) =>
        customer.Revision != expectedRevision
            ? new ApplicationError(
                "customer_revision_mismatch",
                ApplicationErrorCategory.Conflict,
                "The customer changed; reload before retrying.")
            : customer.Status != AccountStatus.Active
                ? new ApplicationError(
                    "customer_archived",
                    ApplicationErrorCategory.Conflict,
                    "An archived customer cannot be updated.")
                : null;

    private static CommandResult<CustomerAccountView> Failed(string code, string message) =>
        CommandResult<CustomerAccountView>.Failed(new ApplicationError(
            code,
            ApplicationErrorCategory.Conflict,
            message));

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static byte[] Hash(params string[] values) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values)));

    private sealed record StoredCustomerMutation(
        CustomerAccountView? Customer,
        string? ErrorCode,
        string? ErrorMessage,
        ApplicationErrorCategory? ErrorCategory);

    private sealed record CustomerOwner(PartnerAccount Partner, CustomerAccount Customer);
}

public sealed class GetCustomerAccountQueryHandler(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts)
    : IRequestHandler<GetCustomerAccountQuery, CommandResult<CustomerAccountView>>
{
    public async Task<CommandResult<CustomerAccountView>> Handle(
        GetCustomerAccountQuery request,
        CancellationToken cancellationToken)
    {
        await new GetCustomerAccountQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var activePartner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (activePartner is null)
        {
            return CommandResult<CustomerAccountView>.Failed(new ApplicationError(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account."));
        }

        var customer = await customerAccounts.GetByIdAsync(
            request.CustomerAccountId,
            cancellationToken);
        return customer is null || customer.PartnerAccountId != activePartner.Id
            ? CommandResult<CustomerAccountView>.Failed(new ApplicationError(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found."))
            : CommandResult<CustomerAccountView>.Succeeded(CustomerAccountView.From(customer));
    }
}

internal sealed class GetCustomerAccountQueryValidator
    : AbstractValidator<GetCustomerAccountQuery>
{
    public GetCustomerAccountQueryValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
    }
}

internal sealed class CreateCustomerAccountCommandValidator
    : AbstractValidator<CreateCustomerAccountCommand>
{
    public CreateCustomerAccountCommandValidator()
    {
        RuleFor(request => request.DisplayName)
            .NotEmpty()
            .MaximumLength(200);
        RuleFor(request => request.ExternalReference)
            .MaximumLength(100);
        RuleFor(request => request.CommercialAttributionReference)
            .MaximumLength(100);
        RuleFor(request => request.IdempotencyKey)
            .NotEmpty()
            .MaximumLength(200);
    }
}

internal sealed class UpdateCustomerAccountCommandValidator
    : AbstractValidator<UpdateCustomerAccountCommand>
{
    public UpdateCustomerAccountCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.ExpectedRevision).GreaterThan(0);
        RuleFor(request => request.DisplayName).NotEmpty().MaximumLength(200);
        RuleFor(request => request.ExternalReference).MaximumLength(100);
        RuleFor(request => request.CommercialAttributionReference).MaximumLength(100);
        RuleFor(request => request.IdempotencyKey).NotEmpty().MaximumLength(200);
    }
}

internal sealed class ArchiveCustomerAccountCommandValidator
    : AbstractValidator<ArchiveCustomerAccountCommand>
{
    public ArchiveCustomerAccountCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.ExpectedRevision).GreaterThan(0);
        RuleFor(request => request.IdempotencyKey).NotEmpty().MaximumLength(200);
    }
}

internal sealed class RestoreCustomerAccountCommandValidator
    : AbstractValidator<RestoreCustomerAccountCommand>
{
    public RestoreCustomerAccountCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.ExpectedRevision).GreaterThan(0);
        RuleFor(request => request.IdempotencyKey).NotEmpty().MaximumLength(200);
    }
}

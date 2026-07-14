// ABOUTME: Implements partner-scoped callback subscription lifecycle and delivery-status reads.
// ABOUTME: Returns generated signing secrets once while persisting only protected references, audit, and replay metadata.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Onboarding;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Event.ControlPlane.Application.Features.Onboarding;

public sealed class ClientOnboardingCallbackHandler(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    IClientOnboardingOrderRepository onboardingOrders,
    ICallbackSubscriptionRepository subscriptions,
    IClientOnboardingCallbackDeliveryRepository deliveries,
    ICallbackSigningSecretStore signingSecrets,
    ICallbackEndpointPolicy endpointPolicy,
    IdempotencyService idempotency,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ILogger<ClientOnboardingCallbackHandler> logger)
    : IRequestHandler<CreateCallbackSubscriptionCommand, CommandResult<CallbackSubscriptionWriteView>>,
      IRequestHandler<GetCallbackSubscriptionQuery, CommandResult<CallbackSubscriptionView>>,
      IRequestHandler<ListCallbackSubscriptionsQuery, CommandResult<CallbackSubscriptionCollectionView>>,
      IRequestHandler<RotateCallbackSubscriptionCommand, CommandResult<CallbackSubscriptionWriteView>>,
      IRequestHandler<RevokeCallbackSubscriptionCommand, CommandResult<CallbackSubscriptionView>>,
      IRequestHandler<GetClientOnboardingCallbackDeliveryQuery,
          CommandResult<ClientOnboardingCallbackDeliveryView>>,
      IRequestHandler<ListClientOnboardingCallbackDeliveriesQuery,
          CommandResult<ClientOnboardingCallbackDeliveryCollectionView>>
{
    private static readonly TimeSpan IdempotencyRetention = TimeSpan.FromHours(24);

    public async Task<CommandResult<CallbackSubscriptionWriteView>> Handle(
        CreateCallbackSubscriptionCommand request,
        CancellationToken cancellationToken)
    {
        ValidateId(request.CustomerAccountId, nameof(request.CustomerAccountId));
        ValidateIdempotencyKey(request.IdempotencyKey);
        var endpoint = RequireEndpoint(request.Endpoint);
        var partner = await LoadPartnerAsync(cancellationToken);
        if (!partner.IsSuccess)
        {
            return WriteFailed(partner.Error!);
        }

        var customer = await customerAccounts.GetByIdAsync(request.CustomerAccountId, cancellationToken);
        if (customer is null
            || customer.PartnerAccountId != partner.Value!.Id)
        {
            return WriteFailed("customer_not_found", ApplicationErrorCategory.NotFound,
                "The customer account was not found.");
        }

        var decision = await ReserveAsync(
            "callback-subscriptions.create",
            partner.Value.Id,
            request.IdempotencyKey,
            HashCreate(customer.Id, endpoint),
            cancellationToken);
        var replay = await ResolveWriteReplayAsync(decision, partner.Value.Id, cancellationToken);
        if (replay is not null)
        {
            return replay;
        }

        if (!await endpointPolicy.IsAllowedAsync(endpoint, cancellationToken))
        {
            var error = new ApplicationError(
                "callback_endpoint_not_allowed",
                ApplicationErrorCategory.Validation,
                "The callback endpoint is not an allowed public HTTPS endpoint.");
            await FailReservationAsync(
                decision.RecordId,
                error,
                400,
                cancellationToken);
            return WriteFailed(error);
        }

        if (customer.Status != AccountStatus.Active)
        {
            var error = NotFound(
                "customer_not_found",
                "The customer account was not found.");
            await FailReservationAsync(
                decision.RecordId,
                error,
                404,
                cancellationToken);
            return WriteFailed(error);
        }

        var plaintext = GenerateSigningSecret();
        var reference = await signingSecrets.StoreAsync(plaintext.AsMemory(), cancellationToken);
        var now = clock.UtcNow;
        var subscription = CallbackSubscription.Create(
            uuidGenerator.New(),
            partner.Value.Id,
            customer.Id,
            endpoint,
            uuidGenerator.New(),
            reference.Value,
            now);
        try
        {
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    await subscriptions.AddAsync(subscription, transactionCancellationToken);
                    await AppendAuditAsync(
                        subscription,
                        "callback-subscription.created",
                        now,
                        transactionCancellationToken);
                    await CompleteAsync(decision.RecordId, subscription.Id, transactionCancellationToken);
                },
                cancellationToken);
        }
        catch
        {
            await BestEffortRevokeAsync(reference);
            await BestEffortFailReservationAsync(
                decision.RecordId,
                new ApplicationError(
                    "callback_subscription_create_failed",
                    ApplicationErrorCategory.Unexpected,
                    "The callback subscription could not be created."),
                500);
            throw;
        }

        return CommandResult<CallbackSubscriptionWriteView>.Succeeded(new(
            CallbackSubscriptionView.From(subscription),
            plaintext,
            true));
    }

    public async Task<CommandResult<CallbackSubscriptionView>> Handle(
        GetCallbackSubscriptionQuery request,
        CancellationToken cancellationToken)
    {
        ValidateId(request.SubscriptionId, nameof(request.SubscriptionId));
        var owned = await LoadOwnedSubscriptionAsync(request.SubscriptionId, cancellationToken);
        return owned.IsSuccess
            ? CommandResult<CallbackSubscriptionView>.Succeeded(
                CallbackSubscriptionView.From(owned.Value!))
            : CommandResult<CallbackSubscriptionView>.Failed(owned.Error!);
    }

    public async Task<CommandResult<CallbackSubscriptionCollectionView>> Handle(
        ListCallbackSubscriptionsQuery request,
        CancellationToken cancellationToken)
    {
        ValidateId(request.CustomerAccountId, nameof(request.CustomerAccountId));
        var partner = await LoadPartnerAsync(cancellationToken);
        if (!partner.IsSuccess)
        {
            return CommandResult<CallbackSubscriptionCollectionView>.Failed(partner.Error!);
        }

        var customer = await customerAccounts.GetByIdAsync(request.CustomerAccountId, cancellationToken);
        if (customer is null || customer.PartnerAccountId != partner.Value!.Id)
        {
            return CommandResult<CallbackSubscriptionCollectionView>.Failed(NotFound(
                "customer_not_found",
                "The customer account was not found."));
        }

        var items = await subscriptions.ListAsync(
            partner.Value.Id,
            customer.Id,
            100,
            cancellationToken);
        return CommandResult<CallbackSubscriptionCollectionView>.Succeeded(new(
            customer.Id,
            items.Select(CallbackSubscriptionView.From).ToArray()));
    }

    public async Task<CommandResult<CallbackSubscriptionWriteView>> Handle(
        RotateCallbackSubscriptionCommand request,
        CancellationToken cancellationToken)
    {
        ValidateId(request.SubscriptionId, nameof(request.SubscriptionId));
        ValidateIdempotencyKey(request.IdempotencyKey);
        var owned = await LoadOwnedSubscriptionAsync(request.SubscriptionId, cancellationToken);
        if (!owned.IsSuccess)
        {
            return WriteFailed(owned.Error!);
        }

        var subscription = owned.Value!;
        var decision = await ReserveAsync(
            "callback-subscriptions.rotate",
            subscription.PartnerAccountId,
            request.IdempotencyKey,
            HashMutation("callback-subscriptions.rotate", subscription.Id),
            cancellationToken);
        var replay = await ResolveWriteReplayAsync(
            decision,
            subscription.PartnerAccountId,
            cancellationToken);
        if (replay is not null)
        {
            return replay;
        }

        if (subscription.Status != CallbackSubscriptionStatus.Active)
        {
            var error = Conflict(
                "callback_subscription_not_active",
                "The callback subscription is not active.");
            await FailReservationAsync(
                decision.RecordId,
                error,
                409,
                cancellationToken);
            return WriteFailed(error);
        }

        var plaintext = GenerateSigningSecret();
        var candidate = await signingSecrets.StoreAsync(plaintext.AsMemory(), cancellationToken);
        var now = clock.UtcNow;
        string previousReference;
        try
        {
            previousReference = await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    var previous = subscription.Rotate(
                        uuidGenerator.New(),
                        candidate.Value,
                        now);
                    await AppendAuditAsync(
                        subscription,
                        "callback-subscription.rotated",
                        now,
                        transactionCancellationToken);
                    await CompleteAsync(decision.RecordId, subscription.Id, transactionCancellationToken);
                    return previous;
                },
                cancellationToken);
        }
        catch
        {
            await BestEffortRevokeAsync(candidate);
            await BestEffortFailReservationAsync(
                decision.RecordId,
                new ApplicationError(
                    "callback_subscription_rotation_failed",
                    ApplicationErrorCategory.Unexpected,
                    "The callback subscription could not be rotated."),
                500);
            throw;
        }

        await BestEffortRevokeAsync(new CallbackSigningSecretReference(previousReference));
        return CommandResult<CallbackSubscriptionWriteView>.Succeeded(new(
            CallbackSubscriptionView.From(subscription),
            plaintext,
            true));
    }

    public async Task<CommandResult<CallbackSubscriptionView>> Handle(
        RevokeCallbackSubscriptionCommand request,
        CancellationToken cancellationToken)
    {
        ValidateId(request.SubscriptionId, nameof(request.SubscriptionId));
        ValidateIdempotencyKey(request.IdempotencyKey);
        var owned = await LoadOwnedSubscriptionAsync(request.SubscriptionId, cancellationToken);
        if (!owned.IsSuccess)
        {
            return CommandResult<CallbackSubscriptionView>.Failed(owned.Error!);
        }

        var subscription = owned.Value!;
        var decision = await ReserveAsync(
            "callback-subscriptions.revoke",
            subscription.PartnerAccountId,
            request.IdempotencyKey,
            HashMutation("callback-subscriptions.revoke", subscription.Id),
            cancellationToken);
        if (decision.Decision == IdempotencyDecision.Replay)
        {
            return CommandResult<CallbackSubscriptionView>.Succeeded(
                CallbackSubscriptionView.From(subscription));
        }

        var error = DecisionError(decision);
        if (error is not null)
        {
            return CommandResult<CallbackSubscriptionView>.Failed(error);
        }

        if (subscription.Status != CallbackSubscriptionStatus.Active)
        {
            var inactiveError = Conflict(
                "callback_subscription_not_active",
                "The callback subscription is not active.");
            await FailReservationAsync(
                decision.RecordId,
                inactiveError,
                409,
                cancellationToken);
            return CommandResult<CallbackSubscriptionView>.Failed(inactiveError);
        }

        var now = clock.UtcNow;
        var reference = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var currentReference = subscription.Revoke(now);
                await AppendAuditAsync(
                    subscription,
                    "callback-subscription.revoked",
                    now,
                    transactionCancellationToken);
                await CompleteAsync(decision.RecordId, subscription.Id, transactionCancellationToken);
                return currentReference;
            },
            cancellationToken);
        await BestEffortRevokeAsync(new CallbackSigningSecretReference(reference));
        return CommandResult<CallbackSubscriptionView>.Succeeded(
            CallbackSubscriptionView.From(subscription));
    }

    public async Task<CommandResult<ClientOnboardingCallbackDeliveryView>> Handle(
        GetClientOnboardingCallbackDeliveryQuery request,
        CancellationToken cancellationToken)
    {
        ValidateId(request.DeliveryId, nameof(request.DeliveryId));
        var partner = await LoadPartnerAsync(cancellationToken);
        var delivery = partner.IsSuccess
            ? await deliveries.GetAsync(partner.Value!.Id, request.DeliveryId, cancellationToken)
            : null;
        return delivery is null
            ? CommandResult<ClientOnboardingCallbackDeliveryView>.Failed(NotFound(
                "callback_delivery_not_found",
                "The callback delivery was not found."))
            : CommandResult<ClientOnboardingCallbackDeliveryView>.Succeeded(
                ClientOnboardingCallbackDeliveryView.From(delivery));
    }

    public async Task<CommandResult<ClientOnboardingCallbackDeliveryCollectionView>> Handle(
        ListClientOnboardingCallbackDeliveriesQuery request,
        CancellationToken cancellationToken)
    {
        ValidateId(request.OnboardingOrderId, nameof(request.OnboardingOrderId));
        if (request.Status is { } status && !Enum.IsDefined(status))
        {
            throw Validation(nameof(request.Status), "The callback delivery status is invalid.");
        }

        var partner = await LoadPartnerAsync(cancellationToken);
        var order = partner.IsSuccess
            ? await onboardingOrders.GetAsync(
                partner.Value!.Id,
                request.OnboardingOrderId,
                cancellationToken)
            : null;
        if (order is null)
        {
            return CommandResult<ClientOnboardingCallbackDeliveryCollectionView>.Failed(NotFound(
                "client_onboarding_order_not_found",
                "The client onboarding order was not found."));
        }

        var items = await deliveries.ListByOrderAsync(
            partner.Value!.Id,
            order.Id,
            request.Status,
            100,
            cancellationToken);
        return CommandResult<ClientOnboardingCallbackDeliveryCollectionView>.Succeeded(new(
            order.Id,
            items.Select(ClientOnboardingCallbackDeliveryView.From).ToArray()));
    }

    private async Task<IdempotencyDecisionResult> ReserveAsync(
        string route,
        Guid partnerAccountId,
        string key,
        byte[] hash,
        CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteInTransactionAsync(
            token => idempotency.BeginAsync(
                route,
                partnerAccountId.ToString("D"),
                key,
                hash,
                IdempotencyRetention,
                token),
            cancellationToken);

    private async Task<CommandResult<CallbackSubscriptionWriteView>?> ResolveWriteReplayAsync(
        IdempotencyDecisionResult decision,
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        if (decision.Decision == IdempotencyDecision.Acquired)
        {
            return null;
        }

        if (decision.Decision == IdempotencyDecision.Replay)
        {
            var stored = ReadStored(decision.Result);
            if (stored?.Error is { } error)
            {
                return WriteFailed(error);
            }

            var subscription = stored?.SubscriptionId is { } subscriptionId
                ? await subscriptions.GetAsync(partnerAccountId, subscriptionId, cancellationToken)
                : null;
            if (subscription is not null)
            {
                return CommandResult<CallbackSubscriptionWriteView>.Succeeded(new(
                    CallbackSubscriptionView.From(subscription),
                    null,
                    false));
            }
        }

        return WriteFailed(DecisionError(decision) ?? Conflict(
            "idempotency_replay_unavailable",
            "The callback subscription replay result is unavailable."));
    }

    private async Task<CommandResult<PartnerAccount>> LoadPartnerAsync(
        CancellationToken cancellationToken)
    {
        var partner = currentActor.PartnerAccountId is { Version: 7 } partnerId
            ? await partnerAccounts.GetByIdAsync(partnerId, cancellationToken)
            : null;
        return partner is null || partner.Status != AccountStatus.Active
            ? CommandResult<PartnerAccount>.Failed(NotFound(
                "partner_account_not_found",
                "The partner account was not found."))
            : CommandResult<PartnerAccount>.Succeeded(partner);
    }

    private async Task<CommandResult<CallbackSubscription>> LoadOwnedSubscriptionAsync(
        Guid subscriptionId,
        CancellationToken cancellationToken)
    {
        var partner = await LoadPartnerAsync(cancellationToken);
        var subscription = partner.IsSuccess
            ? await subscriptions.GetAsync(partner.Value!.Id, subscriptionId, cancellationToken)
            : null;
        return subscription is null
            ? CommandResult<CallbackSubscription>.Failed(NotFound(
                "callback_subscription_not_found",
                "The callback subscription was not found."))
            : CommandResult<CallbackSubscription>.Succeeded(subscription);
    }

    private Task AppendAuditAsync(
        CallbackSubscription subscription,
        string action,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Machine,
                currentActor.Subject!,
                action,
                "callback-subscription",
                subscription.Id.ToString("D"),
                AuditOutcome.Succeeded,
                requestContext.CorrelationId,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["customerAccountId"] = subscription.CustomerAccountId.ToString("D"),
                    ["signingKeyId"] = subscription.SigningKeyId.ToString("D"),
                    ["signingKeyVersion"] = subscription.SigningKeyVersion.ToString()
                },
                occurredAt),
            cancellationToken);

    private async Task CompleteAsync(
        Guid recordId,
        Guid subscriptionId,
        CancellationToken cancellationToken)
    {
        var stored = JsonSerializer.Serialize(new StoredCallbackWrite(subscriptionId, null));
        if (!await idempotency.CompleteAsync(recordId, 200, stored, cancellationToken))
        {
            throw new InvalidOperationException("The callback idempotency result could not be recorded.");
        }
    }

    private async Task FailReservationAsync(
        Guid recordId,
        ApplicationError error,
        int statusCode,
        CancellationToken cancellationToken)
    {
        var stored = JsonSerializer.Serialize(new StoredCallbackWrite(null, error));
        if (!await unitOfWork.ExecuteInTransactionAsync(
                token => idempotency.FailAsync(recordId, statusCode, stored, token),
                cancellationToken))
        {
            throw new InvalidOperationException("The callback idempotency failure could not be recorded.");
        }
    }

    private async Task BestEffortFailReservationAsync(
        Guid recordId,
        ApplicationError error,
        int statusCode)
    {
        try
        {
            await FailReservationAsync(recordId, error, statusCode, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Callback idempotency cleanup remains pending after lifecycle failure: {FailureType}",
                exception.GetType().Name);
        }
    }

    private async Task BestEffortRevokeAsync(CallbackSigningSecretReference reference)
    {
        try
        {
            await signingSecrets.RevokeAsync(reference, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Callback signing-secret cleanup remains pending after lifecycle change: {FailureType}",
                exception.GetType().Name);
        }
    }

    private static Uri RequireEndpoint(Uri? endpoint)
    {
        try
        {
            return CallbackEndpointGuard.RequireSafeShape(
                endpoint ?? throw new ArgumentNullException(nameof(endpoint)),
                nameof(endpoint));
        }
        catch (ArgumentException)
        {
            throw Validation(nameof(endpoint), "A bounded public HTTPS callback endpoint is required.");
        }
    }

    private static byte[] HashCreate(Guid customerAccountId, Uri endpoint) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(
            $"callback-subscriptions.create\n{customerAccountId:D}\n{endpoint.AbsoluteUri}"));

    private static byte[] HashMutation(string route, Guid subscriptionId) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{route}\n{subscriptionId:D}"));

    private static string GenerateSigningSecret()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        try
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static void ValidateId(Guid id, string name)
    {
        if (id.Version != 7)
        {
            throw Validation(name, "A UUIDv7 identifier is required.");
        }
    }

    private static void ValidateIdempotencyKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)
            || key.Length > 200
            || key.Any(character => character is < '!' or > '~'))
        {
            throw Validation(
                "Idempotency-Key",
                "A printable ASCII Idempotency-Key no longer than 200 characters is required.");
        }
    }

    private static ValidationException Validation(string property, string message) =>
        new([new ValidationFailure(property, message)]);

    private static ApplicationError? DecisionError(IdempotencyDecisionResult decision) =>
        decision.Decision switch
        {
            IdempotencyDecision.Acquired or IdempotencyDecision.Replay => null,
            IdempotencyDecision.Conflict => Conflict(
                "idempotency_key_conflict",
                "The Idempotency-Key was already used for a different request."),
            IdempotencyDecision.Expired => Conflict(
                "idempotency_key_expired",
                "The Idempotency-Key reservation has expired and cannot be reused."),
            _ => Conflict(
                "idempotency_request_in_progress",
                "An identical callback subscription request is still being committed.")
        };

    private static StoredCallbackWrite? ReadStored(string? value)
    {
        try
        {
            return JsonSerializer.Deserialize<StoredCallbackWrite>(value ?? string.Empty);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static CommandResult<CallbackSubscriptionWriteView> WriteFailed(ApplicationError error) =>
        CommandResult<CallbackSubscriptionWriteView>.Failed(error);

    private static CommandResult<CallbackSubscriptionWriteView> WriteFailed(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        WriteFailed(new ApplicationError(code, category, message));

    private static ApplicationError NotFound(string code, string message) =>
        new(code, ApplicationErrorCategory.NotFound, message);

    private static ApplicationError Conflict(string code, string message) =>
        new(code, ApplicationErrorCategory.Conflict, message);

    private sealed record StoredCallbackWrite(Guid? SubscriptionId, ApplicationError? Error);
}

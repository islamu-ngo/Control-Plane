// ABOUTME: Claims and finalizes durable onboarding callback deliveries with bounded retries.
// ABOUTME: Performs signed HTTP outside database transactions and preserves expired-lease crash recovery.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Features.Onboarding;

public sealed class ClientOnboardingCallbackDeliveryProcessor(
    IClientOnboardingCallbackDeliveryRepository deliveries,
    ICallbackSubscriptionRepository subscriptions,
    IOutboxRepository outbox,
    IClientOnboardingCallbackSender sender,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    IUuidGenerator uuidGenerator,
    IClock clock,
    IClientOnboardingOrderRepository? onboardingOrders = null,
    Features.ManagedInstances.OperationalIncidentReconciler? operationalIncidents = null)
{
    public static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(1);
    public const int InitialRetryDelaySeconds = 5;
    public const int MaximumRetryDelaySeconds = 300;

    public async Task<int> ProcessDueAsync(
        string claimOwner,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(claimOwner) || claimOwner.Length > 200)
        {
            throw new ArgumentException("A bounded callback worker identity is required.", nameof(claimOwner));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        var due = await deliveries.ListDueAsync(clock.UtcNow, maximumCount, cancellationToken);
        ControlPlaneTelemetry.RecordBacklog("callback-delivery", due.Count);
        var processed = 0;
        foreach (var candidate in due)
        {
            if (await ProcessOneAsync(candidate.Id, claimOwner, cancellationToken))
            {
                processed++;
            }
        }

        return processed;
    }

    private async Task<bool> ProcessOneAsync(
        Guid deliveryId,
        string claimOwner,
        CancellationToken cancellationToken)
    {
        var claimedAt = clock.UtcNow;
        var message = await outbox.TryMarkAsProcessingAsync(
            deliveryId,
            claimOwner,
            claimedAt,
            ClaimLease,
            cancellationToken);
        if (message is null
            || !string.Equals(
                message.EventType,
                ClientOnboardingCallbackEnqueuer.OutboxEventType,
                StringComparison.Ordinal))
        {
            return false;
        }

        var delivery = await deliveries.TryClaimAsync(
            deliveryId,
            claimOwner,
            claimedAt,
            ClaimLease,
            cancellationToken);
        if (delivery is null)
        {
            return false;
        }

        var subscription = await subscriptions.GetAsync(
            delivery.PartnerAccountId,
            delivery.SubscriptionId,
            cancellationToken);
        if (subscription is null
            || subscription.CustomerAccountId != delivery.CustomerAccountId
            || subscription.Status != CallbackSubscriptionStatus.Active)
        {
            await MarkPermanentFailureAsync(
                delivery,
                claimOwner,
                "callback_subscription_inactive",
                cancellationToken);
            return true;
        }

        var attemptStarted = await unitOfWork.ExecuteInTransactionAsync(
            _ => Task.FromResult(delivery.TryBeginAttempt(claimOwner, clock.UtcNow)),
            cancellationToken);
        if (!attemptStarted)
        {
            await MarkPermanentFailureAsync(
                delivery,
                claimOwner,
                "callback_attempts_exhausted",
                cancellationToken);
            return true;
        }

        CallbackSendResult result;
        try
        {
            result = await sender.SendAsync(subscription, delivery, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            using var recoveryTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await MarkInterruptedAsync(
                delivery,
                subscription,
                claimOwner,
                recoveryTimeout.Token);
            throw;
        }
        catch
        {
            result = new CallbackSendResult(
                false,
                false,
                "callback_transport_failure",
                subscription.SigningKeyId,
                subscription.SigningKeyVersion);
        }

        var completedAt = clock.UtcNow;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                if (result.Delivered)
                {
                    delivery.MarkDelivered(
                        claimOwner,
                        result.SigningKeyId,
                        result.SigningKeyVersion,
                        completedAt);
                    if (!await outbox.MarkCompletedAsync(
                            delivery.Id,
                            claimOwner,
                            completedAt,
                            transactionCancellationToken))
                    {
                        throw new InvalidOperationException("The callback outbox completion was not owned.");
                    }

                    await AppendAuditAsync(
                        delivery,
                        "client-onboarding.callback-delivered",
                        AuditOutcome.Succeeded,
                        completedAt,
                        transactionCancellationToken);
                    return;
                }

                if (result.PermanentFailure)
                {
                    delivery.MarkDeadLettered(
                        claimOwner,
                        result.FailureCode ?? "callback_permanent_failure",
                        completedAt);
                    if (!await outbox.MarkDeadLetteredAsync(
                            delivery.Id,
                            claimOwner,
                            result.FailureCode ?? "callback_permanent_failure",
                            completedAt,
                            transactionCancellationToken))
                    {
                        throw new InvalidOperationException("The callback outbox dead letter was not owned.");
                    }
                }
                else
                {
                    delivery.MarkFailed(
                        claimOwner,
                        result.SigningKeyId,
                        result.SigningKeyVersion,
                        result.FailureCode ?? "callback_delivery_failed",
                        completedAt,
                        InitialRetryDelaySeconds,
                        MaximumRetryDelaySeconds);
                    if (!await outbox.MarkFailedAsync(
                            delivery.Id,
                            claimOwner,
                            result.FailureCode ?? "callback_delivery_failed",
                            completedAt,
                            InitialRetryDelaySeconds,
                            MaximumRetryDelaySeconds,
                            transactionCancellationToken))
                    {
                        throw new InvalidOperationException("The callback outbox failure was not owned.");
                    }
                }

                if (delivery.Status == ClientOnboardingCallbackDeliveryStatus.DeadLettered)
                {
                    await RecordDeadLetterIncidentAsync(delivery, completedAt, transactionCancellationToken);
                    await AppendAuditAsync(
                        delivery,
                        "client-onboarding.callback-dead-lettered",
                        AuditOutcome.Failed,
                        completedAt,
                        transactionCancellationToken);
                }
            },
            cancellationToken);
        return true;
    }

    private Task MarkInterruptedAsync(
        ClientOnboardingCallbackDelivery delivery,
        CallbackSubscription subscription,
        string claimOwner,
        CancellationToken cancellationToken)
    {
        var interruptedAt = clock.UtcNow;
        return unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                delivery.MarkFailed(
                    claimOwner,
                    subscription.SigningKeyId,
                    subscription.SigningKeyVersion,
                    "callback_worker_interrupted",
                    interruptedAt,
                    InitialRetryDelaySeconds,
                    MaximumRetryDelaySeconds);
                if (!await outbox.MarkFailedAsync(
                        delivery.Id,
                        claimOwner,
                        "callback_worker_interrupted",
                        interruptedAt,
                        InitialRetryDelaySeconds,
                        MaximumRetryDelaySeconds,
                        transactionCancellationToken))
                {
                    throw new InvalidOperationException("The interrupted callback outbox lease was not owned.");
                }
            },
            cancellationToken);
    }

    private Task MarkPermanentFailureAsync(
        ClientOnboardingCallbackDelivery delivery,
        string claimOwner,
        string failureCode,
        CancellationToken cancellationToken)
    {
        var failedAt = clock.UtcNow;
        return unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                delivery.MarkDeadLettered(claimOwner, failureCode, failedAt);
                if (!await outbox.MarkDeadLetteredAsync(
                        delivery.Id,
                        claimOwner,
                        failureCode,
                        failedAt,
                        transactionCancellationToken))
                {
                    throw new InvalidOperationException("The callback outbox dead letter was not owned.");
                }

                await AppendAuditAsync(
                    delivery,
                    "client-onboarding.callback-dead-lettered",
                    AuditOutcome.Failed,
                    failedAt,
                    transactionCancellationToken);
                await RecordDeadLetterIncidentAsync(delivery, failedAt, transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task RecordDeadLetterIncidentAsync(
        ClientOnboardingCallbackDelivery delivery,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        if (onboardingOrders is null || operationalIncidents is null)
        {
            return;
        }

        var order = await onboardingOrders.GetAsync(
            delivery.PartnerAccountId,
            delivery.OnboardingOrderId,
            cancellationToken);
        var instanceId = order?.ResultManagedInstanceId
            ?? order?.TargetManagedInstanceId
            ?? order?.PreparedManagedInstanceId;
        if (instanceId is { } managedEventInstanceId)
        {
            await operationalIncidents.RecordCallbackDeadLetterAsync(
                managedEventInstanceId,
                occurredAt,
                cancellationToken);
        }
    }

    private Task AppendAuditAsync(
        ClientOnboardingCallbackDelivery delivery,
        string action,
        AuditOutcome outcome,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Service,
                "callback-delivery-worker",
                action,
                "client-onboarding-callback-delivery",
                delivery.Id.ToString("D"),
                outcome,
                delivery.CorrelationId,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["eventId"] = delivery.EventId.ToString("D"),
                    ["onboardingOrderId"] = delivery.OnboardingOrderId.ToString("D"),
                    ["status"] = delivery.Status.ToString(),
                    ["attemptCount"] = delivery.AttemptCount.ToString()
                },
                occurredAt),
            cancellationToken);
}

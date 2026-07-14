// ABOUTME: Defines partner-machine callback subscription and delivery status CQRS contracts.
// ABOUTME: Exposes one-time plaintext only on acquired create or rotate writes and never exposes secret references.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Domain.Onboarding;
using MediatR;

namespace Event.ControlPlane.Application.Features.Onboarding;

public sealed record CallbackSubscriptionView(
    Guid Id,
    Guid CustomerAccountId,
    Uri Endpoint,
    CallbackSubscriptionStatus Status,
    Guid SigningKeyId,
    int SigningKeyVersion,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? RotatedAt,
    DateTimeOffset? RevokedAt)
{
    internal static CallbackSubscriptionView From(CallbackSubscription subscription) =>
        new(
            subscription.Id,
            subscription.CustomerAccountId,
            subscription.Endpoint,
            subscription.Status,
            subscription.SigningKeyId,
            subscription.SigningKeyVersion,
            subscription.CreatedAt,
            subscription.UpdatedAt,
            subscription.RotatedAt,
            subscription.RevokedAt);
}

public sealed record CallbackSubscriptionWriteView(
    CallbackSubscriptionView Subscription,
    string? SigningSecret,
    bool SecretReturned);

public sealed record CallbackSubscriptionCollectionView(
    Guid CustomerAccountId,
    IReadOnlyList<CallbackSubscriptionView> Subscriptions);

public sealed record ClientOnboardingCallbackDeliveryView(
    Guid Id,
    Guid SubscriptionId,
    Guid OnboardingOrderId,
    Guid EventId,
    string EventType,
    ClientOnboardingOrderState State,
    int SchemaVersion,
    string PayloadHash,
    ClientOnboardingCallbackDeliveryStatus Status,
    int AttemptCount,
    int MaxAttempts,
    string? FailureCode,
    DateTimeOffset OccurredAt,
    DateTimeOffset? LastAttemptAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset? DeadLetteredAt,
    Guid? LastSigningKeyId,
    int? LastSigningKeyVersion)
{
    internal static ClientOnboardingCallbackDeliveryView From(
        ClientOnboardingCallbackDelivery delivery) =>
        new(
            delivery.Id,
            delivery.SubscriptionId,
            delivery.OnboardingOrderId,
            delivery.EventId,
            delivery.EventType,
            delivery.State,
            delivery.SchemaVersion,
            delivery.PayloadHash,
            delivery.Status,
            delivery.AttemptCount,
            delivery.MaxAttempts,
            delivery.FailureCode,
            delivery.OccurredAt,
            delivery.LastAttemptAt,
            delivery.NextAttemptAt,
            delivery.DeliveredAt,
            delivery.DeadLetteredAt,
            delivery.LastSigningKeyId,
            delivery.LastSigningKeyVersion);
}

public sealed record ClientOnboardingCallbackDeliveryCollectionView(
    Guid OnboardingOrderId,
    IReadOnlyList<ClientOnboardingCallbackDeliveryView> Deliveries);

public sealed record CreateCallbackSubscriptionCommand(
    Guid CustomerAccountId,
    Uri? Endpoint,
    string IdempotencyKey)
    : IRequest<CommandResult<CallbackSubscriptionWriteView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

public sealed record GetCallbackSubscriptionQuery(Guid SubscriptionId)
    : IRequest<CommandResult<CallbackSubscriptionView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

public sealed record ListCallbackSubscriptionsQuery(Guid CustomerAccountId)
    : IRequest<CommandResult<CallbackSubscriptionCollectionView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

public sealed record RotateCallbackSubscriptionCommand(
    Guid SubscriptionId,
    string IdempotencyKey)
    : IRequest<CommandResult<CallbackSubscriptionWriteView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

public sealed record RevokeCallbackSubscriptionCommand(
    Guid SubscriptionId,
    string IdempotencyKey)
    : IRequest<CommandResult<CallbackSubscriptionView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCancel;
}

public sealed record GetClientOnboardingCallbackDeliveryQuery(Guid DeliveryId)
    : IRequest<CommandResult<ClientOnboardingCallbackDeliveryView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

public sealed record ListClientOnboardingCallbackDeliveriesQuery(
    Guid OnboardingOrderId,
    ClientOnboardingCallbackDeliveryStatus? Status)
    : IRequest<CommandResult<ClientOnboardingCallbackDeliveryCollectionView>>,
      IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

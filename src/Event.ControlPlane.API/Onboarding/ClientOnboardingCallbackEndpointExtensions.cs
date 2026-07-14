// ABOUTME: Exposes strict partner-machine callback subscription and delivery-status HTTP resources.
// ABOUTME: Applies exact R5 scopes, idempotent writes, RFC7807, bounded policies, and state-derived HAL.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Domain.Onboarding;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Event.ControlPlane.API.Onboarding;

public static class ClientOnboardingCallbackEndpointExtensions
{
    public static WebApplication MapClientOnboardingCallbackEndpoints(this WebApplication app)
    {
        var subscriptions = app.MapGroup("/api/callback-subscriptions")
            .WithTags("Client Onboarding Callbacks");

        subscriptions.MapPost("", async (
                CreateCallbackSubscriptionRequest request,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new CreateCallbackSubscriptionCommand(
                        request.CustomerAccountId,
                        request.Endpoint,
                        idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Created(
                    CallbackSubscriptionResource.Path(value.Subscription.Id),
                    CallbackSubscriptionWriteResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Create)
            .WithName("CreateCallbackSubscription")
            .WithSummary("Creates a customer-scoped signed onboarding callback subscription")
            .Produces<CallbackSubscriptionWriteResource>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        subscriptions.MapGet("", async (
                [FromQuery] Guid customerAccountId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ListCallbackSubscriptionsQuery(customerAccountId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CallbackSubscriptionCollectionResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("ListCallbackSubscriptions")
            .WithSummary("Lists bounded callback subscriptions for one partner-owned customer")
            .Produces<CallbackSubscriptionCollectionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        subscriptions.MapGet("/{subscriptionId:guid}", async (
                Guid subscriptionId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetCallbackSubscriptionQuery(subscriptionId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CallbackSubscriptionResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetCallbackSubscription")
            .WithSummary("Gets one partner-owned callback subscription without signing secret material")
            .Produces<CallbackSubscriptionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        subscriptions.MapPost("/{subscriptionId:guid}/rotate", async (
                Guid subscriptionId,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new RotateCallbackSubscriptionCommand(subscriptionId, idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CallbackSubscriptionWriteResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Rotate)
            .WithName("RotateCallbackSubscription")
            .WithSummary("Rotates a callback signing key and returns its secret once")
            .Produces<CallbackSubscriptionWriteResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        subscriptions.MapPost("/{subscriptionId:guid}/revoke", async (
                Guid subscriptionId,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new RevokeCallbackSubscriptionCommand(subscriptionId, idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CallbackSubscriptionResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCancelPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Revoke)
            .WithName("RevokeCallbackSubscription")
            .WithSummary("Revokes a callback subscription and its protected signing secret")
            .Produces<CallbackSubscriptionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        app.MapGet("/api/client-onboarding/{onboardingOrderId:guid}/callback-deliveries", async (
                Guid onboardingOrderId,
                [FromQuery] ClientOnboardingCallbackDeliveryStatus? status,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ListClientOnboardingCallbackDeliveriesQuery(onboardingOrderId, status),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ClientOnboardingCallbackDeliveryCollectionResource.From(value, status)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithTags("Client Onboarding Callbacks")
            .WithName("ListClientOnboardingCallbackDeliveries")
            .WithSummary("Lists callback delivery and dead-letter status for one onboarding order")
            .Produces<ClientOnboardingCallbackDeliveryCollectionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        app.MapGet("/api/callback-deliveries/{deliveryId:guid}", async (
                Guid deliveryId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetClientOnboardingCallbackDeliveryQuery(deliveryId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ClientOnboardingCallbackDeliveryResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithTags("Client Onboarding Callbacks")
            .WithName("GetClientOnboardingCallbackDelivery")
            .WithSummary("Gets one partner-owned callback delivery status resource")
            .Produces<ClientOnboardingCallbackDeliveryResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateCallbackSubscriptionRequest
{
    public required Guid CustomerAccountId { get; init; }
    public required Uri Endpoint { get; init; }
}

public sealed record CallbackSubscriptionResource(
    Guid Id,
    Guid CustomerAccountId,
    Uri Endpoint,
    CallbackSubscriptionStatus Status,
    Guid SigningKeyId,
    int SigningKeyVersion,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? RotatedAt,
    DateTimeOffset? RevokedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static string Path(Guid id) => $"/api/callback-subscriptions/{id:D}";

    public static CallbackSubscriptionResource From(CallbackSubscriptionView subscription)
    {
        var path = Path(subscription.Id);
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(path, "GET")
        };
        if (subscription.Status == CallbackSubscriptionStatus.Active)
        {
            ControlPlaneMutationRelations.Add(links, ControlPlaneMutationRelations.Rotate, $"{path}/rotate");
            ControlPlaneMutationRelations.Add(links, ControlPlaneMutationRelations.Revoke, $"{path}/revoke");
        }

        return new(
            subscription.Id,
            subscription.CustomerAccountId,
            subscription.Endpoint,
            subscription.Status,
            subscription.SigningKeyId,
            subscription.SigningKeyVersion,
            subscription.CreatedAt,
            subscription.UpdatedAt,
            subscription.RotatedAt,
            subscription.RevokedAt,
            links);
    }
}

public sealed record CallbackSubscriptionWriteResource(
    CallbackSubscriptionResource Subscription,
    string? SigningSecret,
    bool SecretReturned)
{
    public static CallbackSubscriptionWriteResource From(CallbackSubscriptionWriteView value) =>
        new(
            CallbackSubscriptionResource.From(value.Subscription),
            value.SigningSecret,
            value.SecretReturned);
}

public sealed record CallbackSubscriptionCollectionResource(
    Guid CustomerAccountId,
    IReadOnlyList<CallbackSubscriptionResource> Subscriptions,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static CallbackSubscriptionCollectionResource From(
        CallbackSubscriptionCollectionView collection)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(
                $"/api/callback-subscriptions?customerAccountId={collection.CustomerAccountId:D}",
                "GET")
        };
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.Create,
            "/api/callback-subscriptions");
        return new(
            collection.CustomerAccountId,
            collection.Subscriptions.Select(CallbackSubscriptionResource.From).ToArray(),
            links);
    }
}

public sealed record ClientOnboardingCallbackDeliveryResource(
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
    int? LastSigningKeyVersion,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ClientOnboardingCallbackDeliveryResource From(
        ClientOnboardingCallbackDeliveryView delivery)
    {
        var orderUrl = ClientOnboardingOrderResource.StatusPath(delivery.OnboardingOrderId);
        return new(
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
            delivery.LastSigningKeyVersion,
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                ["self"] = new($"/api/callback-deliveries/{delivery.Id:D}", "GET"),
                ["subscription"] = new(CallbackSubscriptionResource.Path(delivery.SubscriptionId), "GET"),
                ["order"] = new(orderUrl, "GET"),
                ["deliveries"] = new($"{orderUrl}/callback-deliveries", "GET")
            });
    }
}

public sealed record ClientOnboardingCallbackDeliveryCollectionResource(
    Guid OnboardingOrderId,
    IReadOnlyList<ClientOnboardingCallbackDeliveryResource> Deliveries,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ClientOnboardingCallbackDeliveryCollectionResource From(
        ClientOnboardingCallbackDeliveryCollectionView collection,
        ClientOnboardingCallbackDeliveryStatus? status)
    {
        var orderUrl = ClientOnboardingOrderResource.StatusPath(collection.OnboardingOrderId);
        var self = status is null
            ? $"{orderUrl}/callback-deliveries"
            : $"{orderUrl}/callback-deliveries?status={status}";
        return new(
            collection.OnboardingOrderId,
            collection.Deliveries.Select(ClientOnboardingCallbackDeliveryResource.From).ToArray(),
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                ["self"] = new(self, "GET"),
                ["order"] = new(orderUrl, "GET"),
                ["dead-letters"] = new(
                    $"{orderUrl}/callback-deliveries?status={ClientOnboardingCallbackDeliveryStatus.DeadLettered}",
                    "GET")
            });
    }
}

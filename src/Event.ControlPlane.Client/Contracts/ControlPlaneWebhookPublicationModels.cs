// ABOUTME: Defines secret-free outbound webhook publication models for the operator UI.
// ABOUTME: Retains immutable evidence while excluding payload bytes and provider transport details.

namespace Event.ControlPlane.Client.Contracts;

public enum ControlPlaneWebhookPublicationStatus
{
    Pending,
    Claimed,
    RetryScheduled,
    Ambiguous,
    Published,
    DeadLettered
}

public sealed record ControlPlaneWebhookPublication(
    Guid Id,
    Guid PartnerAccountId,
    Guid? CustomerAccountId,
    string OwnerType,
    Guid OwnerId,
    string EventType,
    int SchemaVersion,
    string PayloadHash,
    int PayloadLength,
    ControlPlaneWebhookPublicationStatus Status,
    int AttemptCount,
    DateTimeOffset OccurredAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastAttemptAt,
    DateTimeOffset? NextAttemptAt,
    string? FailureCode,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? DeadLetteredAt,
    Guid? ResolvedByOperatorAccountId,
    string? ResolutionReason,
    DateTimeOffset? ResolvedAt,
    DateTimeOffset? PayloadPurgedAt,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

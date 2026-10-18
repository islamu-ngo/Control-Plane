// ABOUTME: Shapes bounded webhook publication metadata and server-authoritative dead-letter HAL links.
// ABOUTME: Excludes canonical bytes, provider references, URLs, tokens, and transport response details.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Webhooks;

namespace Event.ControlPlane.API.Webhooks;

public sealed record OutboundWebhookPublicationResource(
    Guid Id,
    Guid PartnerAccountId,
    Guid? CustomerAccountId,
    string OwnerType,
    Guid OwnerId,
    string EventType,
    int SchemaVersion,
    string PayloadHash,
    int PayloadLength,
    OutboundWebhookPublicationStatus Status,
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
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static OutboundWebhookPublicationResource From(OutboundWebhookPublicationView publication)
    {
        string root = $"/api/webhooks/publications/{publication.Id}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(root, HttpMethods.Get),
            ["collection"] = new("/api/webhooks/publications", HttpMethods.Get)
        };
        var facts = new CerbosResourceFacts(
            publication.Id,
            publication.PartnerAccountId,
            publication.CustomerAccountId,
            publication.Status.ToString());
        if (publication.CanRetry)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Retry,
                $"{root}/retry",
                HttpMethods.Post,
                "outbound_webhook_publication",
                resourceFacts: facts);
        }

        if (publication.CanResolve)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Resolve,
                $"{root}/resolve",
                HttpMethods.Post,
                "outbound_webhook_publication",
                resourceFacts: facts);
        }

        return new(
            publication.Id,
            publication.PartnerAccountId,
            publication.CustomerAccountId,
            publication.OwnerType,
            publication.OwnerId,
            publication.EventType,
            publication.SchemaVersion,
            publication.PayloadHash,
            publication.PayloadLength,
            publication.Status,
            publication.AttemptCount,
            publication.OccurredAt,
            publication.CreatedAt,
            publication.LastAttemptAt,
            publication.NextAttemptAt,
            publication.FailureCode,
            publication.PublishedAt,
            publication.DeadLetteredAt,
            publication.ResolvedByOperatorAccountId,
            publication.ResolutionReason,
            publication.ResolvedAt,
            publication.PayloadPurgedAt,
            links);
    }

    public static IReadOnlyDictionary<string, ControlPlaneHalLink> CollectionLinks() =>
        new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/webhooks/publications", HttpMethods.Get)
        };
}

public sealed record ResolveOutboundWebhookPublicationRequest(string Reason);

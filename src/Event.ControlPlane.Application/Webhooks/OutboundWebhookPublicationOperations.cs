// ABOUTME: Defines secret-free operator views and authorized requests for outbound webhook publications.
// ABOUTME: Keeps provider URLs, tokens, opaque provider references, and canonical payload bytes outside API contracts.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Domain.Webhooks;
using MediatR;

namespace Event.ControlPlane.Application.Webhooks;

public sealed record OutboundWebhookPublicationView(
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
    bool CanRetry,
    bool CanResolve)
{
    public static OutboundWebhookPublicationView From(OutboundWebhookPublication publication) =>
        new(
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
            publication.Status == OutboundWebhookPublicationStatus.DeadLettered
                && publication.ResolvedAt is null
                && publication.PayloadPurgedAt is null
                && publication.ProviderApplicationReference is not null,
            publication.Status == OutboundWebhookPublicationStatus.DeadLettered
                && publication.ResolvedAt is null);
}

public sealed record ListOutboundWebhookPublicationsQuery(
    int PageNumber = PageRequest.DefaultPageNumber,
    int PageSize = PageRequest.DefaultPageSize)
    : IRequest<CommandResult<PaginatedResult<OutboundWebhookPublicationView>>>, IAuthorizedRequest;

public sealed record GetOutboundWebhookPublicationQuery(Guid PublicationId)
    : IRequest<CommandResult<OutboundWebhookPublicationView>>, IAuthorizedRequest;

public sealed record RetryOutboundWebhookPublicationCommand(Guid PublicationId)
    : IRequest<CommandResult<OutboundWebhookPublicationView>>, IAuthorizedRequest;

public sealed record ResolveOutboundWebhookPublicationCommand(Guid PublicationId, string Reason)
    : IRequest<CommandResult<OutboundWebhookPublicationView>>, IAuthorizedRequest;

// ABOUTME: Retries or resolves one dead-letter publication with transactional audit evidence.
// ABOUTME: Preserves event identity and makes every operator retry enter Svix lookup before identical publish.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Webhooks;
using MediatR;

namespace Event.ControlPlane.Application.Webhooks;

public sealed class OutboundWebhookPublicationCommandHandler(
    ICurrentActor actor,
    IRequestContext requestContext,
    IPartnerAccountRepository partnerAccounts,
    IOutboundWebhookPublicationRepository publications,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    IUuidGenerator uuidGenerator,
    IClock clock) :
    IRequestHandler<RetryOutboundWebhookPublicationCommand, CommandResult<OutboundWebhookPublicationView>>,
    IRequestHandler<ResolveOutboundWebhookPublicationCommand, CommandResult<OutboundWebhookPublicationView>>
{
    public Task<CommandResult<OutboundWebhookPublicationView>> Handle(
        RetryOutboundWebhookPublicationCommand request,
        CancellationToken cancellationToken) =>
        MutateAsync(request.PublicationId, null, retry: true, cancellationToken);

    public Task<CommandResult<OutboundWebhookPublicationView>> Handle(
        ResolveOutboundWebhookPublicationCommand request,
        CancellationToken cancellationToken)
    {
        string reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length is 0 or > OutboundWebhookPublication.MaximumResolutionReasonLength)
        {
            return Task.FromResult(CommandResult<OutboundWebhookPublicationView>.Failed(new(
                "webhook_resolution_reason_invalid",
                ApplicationErrorCategory.Validation,
                "A resolution reason no longer than 500 characters is required.")));
        }

        return MutateAsync(request.PublicationId, reason, retry: false, cancellationToken);
    }

    private async Task<CommandResult<OutboundWebhookPublicationView>> MutateAsync(
        Guid publicationId,
        string? reason,
        bool retry,
        CancellationToken cancellationToken)
    {
        if (publicationId.Version != 7)
        {
            return CommandResult<OutboundWebhookPublicationView>.Failed(
                OutboundWebhookPublicationQueryHandler.InvalidId());
        }

        if (actor.OperatorAccountId is not { Version: 7 } operatorAccountId
            || string.IsNullOrWhiteSpace(actor.Subject))
        {
            return CommandResult<OutboundWebhookPublicationView>.Failed(new(
                "operator_identity_missing",
                ApplicationErrorCategory.Authentication,
                "An active operator identity is required."));
        }

        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    PartnerAccount? partner = await partnerAccounts.GetActiveAsync(token);
                    OutboundWebhookPublication? publication =
                        await publications.GetByIdAsync(publicationId, token);
                    if (partner is null
                        || publication is null
                        || publication.PartnerAccountId != partner.Id)
                    {
                        return CommandResult<OutboundWebhookPublicationView>.Failed(
                            OutboundWebhookPublicationQueryHandler.NotFound());
                    }

                    DateTimeOffset now = clock.UtcNow;
                    if (retry)
                    {
                        byte[]? payload = await publications.GetCanonicalPayloadAsync(publication.Id, token);
                        if (payload is null || publication.PayloadPurgedAt is not null)
                        {
                            return Conflict(
                                "webhook_payload_purged",
                                "The retained webhook payload is unavailable and cannot be retried.");
                        }

                        publication.RequestOperatorRetry(
                            now,
                            SvixAmbiguousAcceptanceContract.GetReconcileUntil(now));
                    }
                    else
                    {
                        publication.Resolve(operatorAccountId, reason!, now);
                    }

                    await auditWriter.AppendAsync(
                        CreateAudit(publication, retry, actor.Subject!, now),
                        token);
                    return CommandResult<OutboundWebhookPublicationView>.Succeeded(
                        OutboundWebhookPublicationView.From(publication));
                },
                cancellationToken);
        }
        catch (UnitOfWorkConcurrencyException)
        {
            return Conflict(
                "webhook_publication_changed",
                "The webhook publication changed before the operation completed.");
        }
        catch (InvalidOperationException)
        {
            return Conflict(
                retry ? "webhook_retry_not_allowed" : "webhook_resolve_not_allowed",
                retry
                    ? "Only an unresolved dead-letter publication with retained payload can be retried."
                    : "Only an unresolved dead-letter publication can be resolved.");
        }
    }

    private AuditEntry CreateAudit(
        OutboundWebhookPublication publication,
        bool retry,
        string subject,
        DateTimeOffset occurredAt)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["eventId"] = publication.EventId.ToString("D"),
            ["eventType"] = publication.EventType,
            ["status"] = publication.Status.ToString(),
            ["payloadRetained"] = (publication.PayloadPurgedAt is null).ToString()
        };
        if (publication.CustomerAccountId is { } customerAccountId)
        {
            metadata["customerAccountId"] = customerAccountId.ToString("D");
        }

        if (!retry)
        {
            metadata["resolutionReasonRecorded"] = bool.TrueString;
        }

        return AuditEntry.Create(
            uuidGenerator.New(),
            AuditActorKind.HumanOperator,
            subject,
            retry ? "outbound-webhook.retry-requested" : "outbound-webhook.resolved",
            "outbound-webhook-publication",
            publication.Id.ToString("D"),
            AuditOutcome.Succeeded,
            requestContext.CorrelationId,
            metadata,
            occurredAt);
    }

    private static CommandResult<OutboundWebhookPublicationView> Conflict(
        string code,
        string message) =>
        CommandResult<OutboundWebhookPublicationView>.Failed(
            new(code, ApplicationErrorCategory.Conflict, message));
}

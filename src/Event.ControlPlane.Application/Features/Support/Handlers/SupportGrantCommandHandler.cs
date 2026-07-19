// ABOUTME: Governs time-bounded support grants for exact managed-instance read and reconciliation actions.
// ABOUTME: Retains the authenticated human actor and audits grant creation, use, revocation, and observed expiry.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Support;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Support;

public sealed class SupportGrantCommandHandler(
    ActivePartnerManagedInstanceAccess access,
    IPartnerAccountRepository partnerAccounts,
    ISupportGrantRepository supportGrants,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<CreateSupportGrantCommand, CommandResult<SupportGrantView>>,
      IRequestHandler<GetSupportGrantQuery, CommandResult<SupportGrantView>>,
      IRequestHandler<ListSupportGrantsQuery, CommandResult<PaginatedResult<SupportGrantView>>>,
      IRequestHandler<RevokeSupportGrantCommand, CommandResult<SupportGrantView>>
{
    public async Task<CommandResult<SupportGrantView>> Handle(
        CreateSupportGrantCommand request,
        CancellationToken cancellationToken)
    {
        await new CreateSupportGrantCommandValidator().ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetInstanceContextAsync(request.ManagedEventInstanceId, cancellationToken);
        if (!context.IsSuccess || context.Value!.Customer.Id != request.CustomerAccountId)
        {
            return Failed("managed_event_instance_not_found", ApplicationErrorCategory.NotFound, "The managed Event instance was not found.");
        }

        var now = clock.UtcNow;
        if (request.ExpiresAt <= now
            || request.ExpiresAt > now.Add(SupportGrant.MaximumLifetime))
        {
            return Failed(
                "support_grant_expiry_invalid",
                ApplicationErrorCategory.Validation,
                "Support grant expiry must be future-dated and no more than eight hours away.");
        }

        var grantId = uuidGenerator.New();
        var partnerId = context.Value.Partner.Id;
        var customerId = context.Value.Customer.Id;
        var instanceId = context.Value.Instance.Id;
        var actor = RequiredActor();
        var grant = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var created = SupportGrant.Create(
                    grantId,
                    partnerId,
                    customerId,
                    instanceId,
                    actor,
                    request.TicketReference,
                    request.Reason,
                    request.AccessMode,
                    request.Actions,
                    now,
                    request.ExpiresAt,
                    now);
                await supportGrants.AddAsync(created, transactionCancellationToken);
                await AppendAuditAsync(
                    created,
                    "support-grant.created",
                    AuditOutcome.Succeeded,
                    null,
                    now,
                    transactionCancellationToken);
                return created;
            },
            cancellationToken);
        return Succeeded(grant);
    }

    public async Task<CommandResult<SupportGrantView>> Handle(
        GetSupportGrantQuery request,
        CancellationToken cancellationToken)
    {
        await new SupportGrantIdValidator<GetSupportGrantQuery>(value => value.SupportGrantId)
            .ValidateAndThrowAsync(request, cancellationToken);
        var grant = await LoadOwnedAsync(request.SupportGrantId, cancellationToken);
        return grant is null
            ? NotFound()
            : Succeeded(grant);
    }

    public async Task<CommandResult<PaginatedResult<SupportGrantView>>> Handle(
        ListSupportGrantsQuery request,
        CancellationToken cancellationToken)
    {
        await new ListSupportGrantsQueryValidator().ValidateAndThrowAsync(request, cancellationToken);
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return CommandResult<PaginatedResult<SupportGrantView>>.Failed(
                new ApplicationError("partner_not_bootstrapped", ApplicationErrorCategory.NotFound, "This Control Plane does not have an active partner account."));
        }

        var page = await supportGrants.ListAsync(
            new QuerySpecification<SupportGrant>(
                grant => grant.PartnerAccountId == partner.Id
                    && (request.ManagedEventInstanceId == null
                        || grant.ManagedEventInstanceId == request.ManagedEventInstanceId),
                [new(grant => grant.CreatedAt, Descending: true), new(grant => grant.Id)],
                new PageRequest(request.PageNumber, request.PageSize)),
            cancellationToken);
        var observedAt = clock.UtcNow;
        return CommandResult<PaginatedResult<SupportGrantView>>.Succeeded(
            new(
                page.Items.Select(grant => SupportGrantView.From(grant, observedAt)).ToArray(),
                page.PageNumber,
                page.PageSize,
                page.TotalCount));
    }

    public async Task<CommandResult<SupportGrantView>> Handle(
        RevokeSupportGrantCommand request,
        CancellationToken cancellationToken)
    {
        await new RevokeSupportGrantCommandValidator().ValidateAndThrowAsync(request, cancellationToken);
        var grant = await LoadOwnedAsync(request.SupportGrantId, cancellationToken);
        if (grant is null)
        {
            return NotFound();
        }

        var now = clock.UtcNow;
        if (grant.Status != SupportGrantStatus.Active || now >= grant.ExpiresAt)
        {
            await RecordExpiryIfRequiredAsync(grant, now, cancellationToken);
            return Failed("support_grant_not_active", ApplicationErrorCategory.Conflict, "The support grant is not active.");
        }

        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                grant = await supportGrants.ReloadAsync(grant.Id, transactionCancellationToken)
                    ?? throw new InvalidOperationException("The support grant could not be reloaded.");
                grant.Revoke(RequiredActor(), request.Reason, now);
                await AppendAuditAsync(grant, "support-grant.revoked", AuditOutcome.Succeeded, null, now, transactionCancellationToken);
            },
            cancellationToken);
        return Succeeded(grant);
    }

    private async Task<SupportGrant?> LoadOwnedAsync(Guid id, CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        var grant = await supportGrants.GetByIdAsync(id, cancellationToken);
        return partner is not null && grant?.PartnerAccountId == partner.Id ? grant : null;
    }

    private async Task RecordExpiryIfRequiredAsync(
        SupportGrant grant,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (grant.Status != SupportGrantStatus.Active || now < grant.ExpiresAt)
        {
            return;
        }

        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                grant = await supportGrants.ReloadAsync(grant.Id, transactionCancellationToken)
                    ?? throw new InvalidOperationException("The support grant could not be reloaded.");
                grant.RecordExpiry(now);
                await AppendAuditAsync(grant, "support-grant.expired", AuditOutcome.Succeeded, null, now, transactionCancellationToken);
            },
            cancellationToken);
    }

    private string RequiredActor() => currentActor.Subject
        ?? throw new InvalidOperationException("The operator subject is unavailable.");

    private Task AppendAuditAsync(
        SupportGrant grant,
        string action,
        AuditOutcome outcome,
        SupportGrantAction? grantAction,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        SupportGrantAudit.AppendAsync(
            auditWriter,
            uuidGenerator,
            requestContext,
            RequiredActor(),
            grant,
            action,
            outcome,
            grantAction,
            occurredAt,
            cancellationToken);

    private CommandResult<SupportGrantView> Succeeded(SupportGrant grant) =>
        CommandResult<SupportGrantView>.Succeeded(SupportGrantView.From(grant, clock.UtcNow));

    private static CommandResult<SupportGrantView> NotFound() =>
        Failed("support_grant_not_found", ApplicationErrorCategory.NotFound, "The support grant was not found.");

    private static CommandResult<SupportGrantView> Failed(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<SupportGrantView>.Failed(new ApplicationError(code, category, message));
}

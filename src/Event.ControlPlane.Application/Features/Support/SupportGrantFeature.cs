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

public sealed record SupportGrantView(
    Guid Id,
    Guid PartnerAccountId,
    Guid CustomerAccountId,
    Guid ManagedEventInstanceId,
    string CreatedByActorId,
    string TicketReference,
    string Reason,
    SupportAccessMode AccessMode,
    IReadOnlyList<SupportGrantAction> Actions,
    SupportGrantStatus Status,
    bool CanRevoke,
    DateTimeOffset StartsAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RevokedAt,
    DateTimeOffset? ExpiredAt,
    string? RevokedByActorId,
    string? RevocationReason)
{
    internal static SupportGrantView From(SupportGrant grant, DateTimeOffset observedAt) =>
        new(
            grant.Id,
            grant.PartnerAccountId,
            grant.CustomerAccountId,
            grant.ManagedEventInstanceId,
            grant.ActorId,
            grant.TicketReference,
            grant.Reason,
            grant.AccessMode,
            grant.Actions,
            grant.Status,
            grant.IsActiveAt(observedAt),
            grant.StartsAt,
            grant.ExpiresAt,
            grant.CreatedAt,
            grant.RevokedAt,
            grant.ExpiredAt,
            grant.RevokedByActorId,
            grant.RevocationReason);
}

public sealed record CreateSupportGrantCommand(
    Guid CustomerAccountId,
    Guid ManagedEventInstanceId,
    string TicketReference,
    string Reason,
    SupportAccessMode AccessMode,
    IReadOnlyList<SupportGrantAction> Actions,
    DateTimeOffset ExpiresAt)
    : IRequest<CommandResult<SupportGrantView>>, IAuthorizedRequest;

public sealed record GetSupportGrantQuery(Guid SupportGrantId)
    : IRequest<CommandResult<SupportGrantView>>, IAuthorizedRequest;

public sealed record ListSupportGrantsQuery(
    Guid? ManagedEventInstanceId,
    int PageNumber,
    int PageSize)
    : IRequest<CommandResult<PaginatedResult<SupportGrantView>>>, IAuthorizedRequest;

public sealed record RevokeSupportGrantCommand(Guid SupportGrantId, string Reason)
    : IRequest<CommandResult<SupportGrantView>>, IAuthorizedRequest;

public sealed record AuthorizeSupportGrantInstanceActionCommand(
    Guid SupportGrantId,
    Guid ManagedEventInstanceId,
    SupportGrantAction Action)
    : IRequest<CommandResult<bool>>, IAuthorizedRequest;

public sealed record AuthorizeSupportGrantOperationReadCommand(
    Guid SupportGrantId,
    Guid ProvisioningOperationId)
    : IRequest<CommandResult<bool>>, IAuthorizedRequest;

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

        var grant = SupportGrant.Create(
            uuidGenerator.New(),
            context.Value.Partner.Id,
            context.Value.Customer.Id,
            context.Value.Instance.Id,
            RequiredActor(),
            request.TicketReference,
            request.Reason,
            request.AccessMode,
            request.Actions,
            now,
            request.ExpiresAt,
            now);
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                await supportGrants.AddAsync(grant, transactionCancellationToken);
                await AppendAuditAsync(grant, "support-grant.created", AuditOutcome.Succeeded, null, now, transactionCancellationToken);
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

public sealed class SupportGrantUseCommandHandler(
    ActivePartnerManagedInstanceAccess access,
    IProvisioningOperationRepository operations,
    ISupportGrantRepository supportGrants,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<AuthorizeSupportGrantInstanceActionCommand, CommandResult<bool>>,
      IRequestHandler<AuthorizeSupportGrantOperationReadCommand, CommandResult<bool>>
{
    public async Task<CommandResult<bool>> Handle(
        AuthorizeSupportGrantInstanceActionCommand request,
        CancellationToken cancellationToken)
    {
        await new AuthorizeSupportGrantInstanceActionCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        return await AuthorizeAsync(
            request.SupportGrantId,
            request.ManagedEventInstanceId,
            request.Action,
            cancellationToken);
    }

    public async Task<CommandResult<bool>> Handle(
        AuthorizeSupportGrantOperationReadCommand request,
        CancellationToken cancellationToken)
    {
        await new AuthorizeSupportGrantOperationReadCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var operation = await operations.GetByIdAsync(request.ProvisioningOperationId, cancellationToken);
        return operation?.ManagedEventInstanceId is { } instanceId
            ? await AuthorizeAsync(
                request.SupportGrantId,
                instanceId,
                SupportGrantAction.ReadProvisioningOperation,
                cancellationToken)
            : Failed("support_grant_scope_mismatch", ApplicationErrorCategory.Authorization, "The support grant does not authorize this resource.");
    }

    private async Task<CommandResult<bool>> AuthorizeAsync(
        Guid grantId,
        Guid instanceId,
        SupportGrantAction action,
        CancellationToken cancellationToken)
    {
        if (!currentActor.IsAuthenticated
            || currentActor.Kind != CurrentActorKind.HumanOperator
            || string.IsNullOrWhiteSpace(currentActor.Subject))
        {
            return Failed("operator_authority_required", ApplicationErrorCategory.Authorization, "Human operator authority is required.");
        }

        var context = await access.GetInstanceContextAsync(instanceId, cancellationToken);
        var grant = await supportGrants.GetByIdAsync(grantId, cancellationToken);
        if (!context.IsSuccess
            || grant is null
            || !grant.ActorId.Equals(currentActor.Subject, StringComparison.Ordinal)
            || grant.PartnerAccountId != context.Value!.Partner.Id
            || grant.CustomerAccountId != context.Value.Customer.Id
            || grant.ManagedEventInstanceId != context.Value.Instance.Id)
        {
            return Failed("support_grant_scope_mismatch", ApplicationErrorCategory.Authorization, "The support grant does not authorize this resource.");
        }

        var now = clock.UtcNow;
        if (grant.Status == SupportGrantStatus.Active && now >= grant.ExpiresAt)
        {
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    grant.RecordExpiry(now);
                    await AppendAuditAsync(grant, "support-grant.expired", null, now, transactionCancellationToken);
                },
                cancellationToken);
        }

        if (!grant.Allows(action, now))
        {
            return Failed("support_grant_action_not_allowed", ApplicationErrorCategory.Authorization, "The support grant is inactive or does not allow this action.");
        }

        await unitOfWork.ExecuteInTransactionAsync(
            transactionCancellationToken => AppendAuditAsync(
                grant,
                "support-grant.used",
                action,
                now,
                transactionCancellationToken),
            cancellationToken);
        return CommandResult<bool>.Succeeded(true);
    }

    private Task AppendAuditAsync(
        SupportGrant grant,
        string action,
        SupportGrantAction? grantAction,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        SupportGrantAudit.AppendAsync(
            auditWriter,
            uuidGenerator,
            requestContext,
            currentActor.Subject!,
            grant,
            action,
            AuditOutcome.Succeeded,
            grantAction,
            occurredAt,
            cancellationToken);

    private static CommandResult<bool> Failed(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<bool>.Failed(new ApplicationError(code, category, message));
}

internal static class SupportGrantAudit
{
    public static Task AppendAsync(
        IAuditWriter auditWriter,
        IUuidGenerator uuidGenerator,
        IRequestContext requestContext,
        string actorId,
        SupportGrant grant,
        string action,
        AuditOutcome outcome,
        SupportGrantAction? grantAction,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["customerAccountId"] = grant.CustomerAccountId.ToString("D"),
            ["managedEventInstanceId"] = grant.ManagedEventInstanceId.ToString("D"),
            ["status"] = grant.Status.ToString()
        };
        if (grantAction is { } allowedAction)
        {
            metadata["supportAction"] = allowedAction.ToString();
        }

        return auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.HumanOperator,
                actorId,
                action,
                "support-grant",
                grant.Id.ToString("D"),
                outcome,
                requestContext.CorrelationId,
                metadata,
                occurredAt),
            cancellationToken);
    }
}

internal sealed class CreateSupportGrantCommandValidator : AbstractValidator<CreateSupportGrantCommand>
{
    public CreateSupportGrantCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(BeVersion7);
        RuleFor(request => request.ManagedEventInstanceId).Must(BeVersion7);
        RuleFor(request => request.TicketReference).NotEmpty().MinimumLength(3).MaximumLength(200);
        RuleFor(request => request.Reason).NotEmpty().MinimumLength(10).MaximumLength(1_000);
        RuleFor(request => request.AccessMode).IsInEnum();
        RuleFor(request => request.Actions).NotNull().Must(actions => actions.Count is >= 1 and <= 3);
        RuleForEach(request => request.Actions).IsInEnum();
        RuleFor(request => request).Must(request =>
            request.AccessMode != SupportAccessMode.ReadOnly
            || !request.Actions.Contains(SupportGrantAction.ReconcileManagedInstanceStatus));
        RuleFor(request => request.ExpiresAt).NotEmpty();
    }

    private static bool BeVersion7(Guid value) => value.Version == 7;
}

internal sealed class RevokeSupportGrantCommandValidator : AbstractValidator<RevokeSupportGrantCommand>
{
    public RevokeSupportGrantCommandValidator()
    {
        RuleFor(request => request.SupportGrantId).Must(value => value.Version == 7);
        RuleFor(request => request.Reason).NotEmpty().MinimumLength(10).MaximumLength(1_000);
    }
}

internal sealed class ListSupportGrantsQueryValidator : AbstractValidator<ListSupportGrantsQuery>
{
    public ListSupportGrantsQueryValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PageRequest.MaximumPageSize);
    }
}

internal sealed class AuthorizeSupportGrantInstanceActionCommandValidator
    : AbstractValidator<AuthorizeSupportGrantInstanceActionCommand>
{
    public AuthorizeSupportGrantInstanceActionCommandValidator()
    {
        RuleFor(request => request.SupportGrantId).Must(value => value.Version == 7);
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
        RuleFor(request => request.Action).IsInEnum();
    }
}

internal sealed class AuthorizeSupportGrantOperationReadCommandValidator
    : AbstractValidator<AuthorizeSupportGrantOperationReadCommand>
{
    public AuthorizeSupportGrantOperationReadCommandValidator()
    {
        RuleFor(request => request.SupportGrantId).Must(value => value.Version == 7);
        RuleFor(request => request.ProvisioningOperationId).Must(value => value.Version == 7);
    }
}

internal sealed class SupportGrantIdValidator<T> : AbstractValidator<T>
{
    public SupportGrantIdValidator(
        System.Linq.Expressions.Expression<Func<T, Guid>> selector) =>
        RuleFor(selector).Must(value => value.Version == 7);
}

// ABOUTME: Authorizes exact support-grant instance actions and provisioning-operation reads.
// ABOUTME: Preserves human-actor binding, scope checks, expiry recording, and use auditing.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Support;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Support;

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
        if (!context.IsSuccess)
        {
            return Failed("support_grant_scope_mismatch", ApplicationErrorCategory.Authorization, "The support grant does not authorize this resource.");
        }

        var now = clock.UtcNow;
        var actorId = currentActor.Subject!;
        var partnerId = context.Value!.Partner.Id;
        var customerId = context.Value.Customer.Id;
        var managedEventInstanceId = context.Value.Instance.Id;
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var grant = await supportGrants.ReloadAsync(grantId, transactionCancellationToken);
                if (grant is null
                    || !grant.ActorId.Equals(actorId, StringComparison.Ordinal)
                    || grant.PartnerAccountId != partnerId
                    || grant.CustomerAccountId != customerId
                    || grant.ManagedEventInstanceId != managedEventInstanceId)
                {
                    return Failed("support_grant_scope_mismatch", ApplicationErrorCategory.Authorization, "The support grant does not authorize this resource.");
                }

                if (grant.Status == SupportGrantStatus.Active && now >= grant.ExpiresAt)
                {
                    grant.RecordExpiry(now);
                    await AppendAuditAsync(grant, "support-grant.expired", null, now, transactionCancellationToken);
                }

                if (!grant.Allows(action, now))
                {
                    return Failed("support_grant_action_not_allowed", ApplicationErrorCategory.Authorization, "The support grant is inactive or does not allow this action.");
                }

                await AppendAuditAsync(
                    grant,
                    "support-grant.used",
                    action,
                    now,
                    transactionCancellationToken);
                return CommandResult<bool>.Succeeded(true);
            },
            cancellationToken);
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

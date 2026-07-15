// ABOUTME: Provides Pending self-observation and Owner-governed operator lifecycle administration.
// ABOUTME: Serializes role and status writes with revision and last-active-Owner protection.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using FluentValidation;
using MediatR;
using System.Linq.Expressions;

namespace Event.ControlPlane.Application.Features.Operators;

public sealed class OperatorAdministrationHandler(
    IOperatorAccountRepository operatorAccounts,
    IControlPlaneInitializationRepository initialization,
    IUnitOfWork unitOfWork,
    ICurrentActor currentActor,
    IClock clock)
    : IRequestHandler<GetCurrentOperatorQuery, CommandResult<OperatorAccountView>>,
      IRequestHandler<GetOperatorAccountQuery, CommandResult<OperatorAccountView>>,
      IRequestHandler<ListOperatorAccountsQuery, CommandResult<PaginatedResult<OperatorAccountView>>>,
      IRequestHandler<ActivateOperatorCommand, CommandResult<OperatorAccountView>>,
      IRequestHandler<EnableOperatorCommand, CommandResult<OperatorAccountView>>,
      IRequestHandler<DisableOperatorCommand, CommandResult<OperatorAccountView>>,
      IRequestHandler<GrantOperatorRoleCommand, CommandResult<OperatorAccountView>>,
      IRequestHandler<RevokeOperatorRoleCommand, CommandResult<OperatorAccountView>>
{
    public async Task<CommandResult<OperatorAccountView>> Handle(
        GetCurrentOperatorQuery request,
        CancellationToken cancellationToken)
    {
        if (!TryGetHumanActor(out var actorId, out var subject))
        {
            return OwnerRequired();
        }

        if (currentActor.OperatorStatus is not (
                OperatorAccountStatus.Pending or OperatorAccountStatus.Active))
        {
            return OwnerRequired();
        }

        var account = await operatorAccounts.GetByIdAsync(actorId, cancellationToken);
        if (account is null || !account.KeycloakSubject.Equals(subject, StringComparison.Ordinal))
        {
            return NotFound();
        }

        var canAdminister = account.IsOwner;
        return CommandResult<OperatorAccountView>.Succeeded(
            await ViewAsync(account, canAdminister, cancellationToken));
    }

    public async Task<CommandResult<OperatorAccountView>> Handle(
        GetOperatorAccountQuery request,
        CancellationToken cancellationToken)
    {
        await new OperatorIdValidator<GetOperatorAccountQuery>(value => value.OperatorAccountId)
            .ValidateAndThrowAsync(request, cancellationToken);
        if (await LoadCurrentOwnerAsync(cancellationToken) is null)
        {
            return OwnerRequired();
        }

        var account = await operatorAccounts.GetByIdAsync(request.OperatorAccountId, cancellationToken);
        return account is null
            ? NotFound()
            : CommandResult<OperatorAccountView>.Succeeded(
                await ViewAsync(account, canAdminister: true, cancellationToken));
    }

    public async Task<CommandResult<PaginatedResult<OperatorAccountView>>> Handle(
        ListOperatorAccountsQuery request,
        CancellationToken cancellationToken)
    {
        await new ListOperatorAccountsQueryValidator().ValidateAndThrowAsync(request, cancellationToken);
        if (await LoadCurrentOwnerAsync(cancellationToken) is null)
        {
            return CommandResult<PaginatedResult<OperatorAccountView>>.Failed(OwnerError());
        }

        var page = await operatorAccounts.ListAsync(
            new QuerySpecification<OperatorAccount>(
                order:
                [
                    new(account => account.CreatedAt),
                    new(account => account.Id)
                ],
                page: new PageRequest(request.PageNumber, request.PageSize)),
            cancellationToken);
        var views = new List<OperatorAccountView>(page.Items.Count);
        foreach (var account in page.Items)
        {
            views.Add(await ViewAsync(account, canAdminister: true, cancellationToken));
        }

        return CommandResult<PaginatedResult<OperatorAccountView>>.Succeeded(
            new(views, page.PageNumber, page.PageSize, page.TotalCount));
    }

    public async Task<CommandResult<OperatorAccountView>> Handle(
        ActivateOperatorCommand request,
        CancellationToken cancellationToken)
    {
        await new ActivateOperatorCommandValidator().ValidateAndThrowAsync(request, cancellationToken);
        return await MutateAsync(
            request.OperatorAccountId,
            request.ExpectedRevision,
            (account, now, _) =>
            {
                if (account.Status != OperatorAccountStatus.Pending)
                {
                    return MutationResult(StateConflict("Only a pending operator can be activated."));
                }

                account.Activate(request.Roles, now);
                return MutationResult(null);
            },
            cancellationToken);
    }

    public async Task<CommandResult<OperatorAccountView>> Handle(
        EnableOperatorCommand request,
        CancellationToken cancellationToken)
    {
        await new OperatorMutationValidator<EnableOperatorCommand>(
                value => value.OperatorAccountId,
                value => value.ExpectedRevision)
            .ValidateAndThrowAsync(request, cancellationToken);
        return await MutateAsync(
            request.OperatorAccountId,
            request.ExpectedRevision,
            (account, now, _) =>
            {
                if (account.Status != OperatorAccountStatus.Disabled)
                {
                    return MutationResult(StateConflict("Only a disabled operator can be enabled."));
                }

                account.Enable(now);
                return MutationResult(null);
            },
            cancellationToken);
    }

    public async Task<CommandResult<OperatorAccountView>> Handle(
        DisableOperatorCommand request,
        CancellationToken cancellationToken)
    {
        await new OperatorMutationValidator<DisableOperatorCommand>(
                value => value.OperatorAccountId,
                value => value.ExpectedRevision)
            .ValidateAndThrowAsync(request, cancellationToken);
        return await MutateAsync(
            request.OperatorAccountId,
            request.ExpectedRevision,
            async (account, now, transactionCancellationToken) =>
            {
                if (account.Status != OperatorAccountStatus.Active)
                {
                    return StateConflict("Only an active operator can be disabled.");
                }

                if (account.IsOwner && !await operatorAccounts.HasActiveOwnerOtherThanAsync(
                        account.Id,
                        transactionCancellationToken))
                {
                    return LastOwnerError();
                }

                account.Disable(now);
                return null;
            },
            cancellationToken);
    }

    public async Task<CommandResult<OperatorAccountView>> Handle(
        GrantOperatorRoleCommand request,
        CancellationToken cancellationToken)
    {
        await new OperatorRoleMutationValidator<GrantOperatorRoleCommand>(
                value => value.OperatorAccountId,
                value => value.ExpectedRevision,
                value => value.Role)
            .ValidateAndThrowAsync(request, cancellationToken);
        return await MutateAsync(
            request.OperatorAccountId,
            request.ExpectedRevision,
            (account, now, _) =>
            {
                if (!account.IsActive || account.RoleAssignments.Any(assignment => assignment.Role == request.Role))
                {
                    return MutationResult(StateConflict("The role cannot be granted in the current operator state."));
                }

                account.GrantRole(request.Role, now);
                return MutationResult(null);
            },
            cancellationToken);
    }

    public async Task<CommandResult<OperatorAccountView>> Handle(
        RevokeOperatorRoleCommand request,
        CancellationToken cancellationToken)
    {
        await new OperatorRoleMutationValidator<RevokeOperatorRoleCommand>(
                value => value.OperatorAccountId,
                value => value.ExpectedRevision,
                value => value.Role)
            .ValidateAndThrowAsync(request, cancellationToken);
        return await MutateAsync(
            request.OperatorAccountId,
            request.ExpectedRevision,
            async (account, now, transactionCancellationToken) =>
            {
                if (!account.IsActive
                    || account.RoleAssignments.All(assignment => assignment.Role != request.Role))
                {
                    return StateConflict("The role cannot be revoked in the current operator state.");
                }

                if (request.Role == OperatorRole.Owner
                    && !await operatorAccounts.HasActiveOwnerOtherThanAsync(
                        account.Id,
                        transactionCancellationToken))
                {
                    return LastOwnerError();
                }

                if (account.RoleAssignments.Count == 1)
                {
                    return StateConflict("An active operator must retain at least one role.");
                }

                account.RevokeRole(request.Role, now);
                return null;
            },
            cancellationToken);
    }

    private Task<CommandResult<OperatorAccountView>> MutateAsync(
        Guid targetId,
        long expectedRevision,
        Func<OperatorAccount, DateTimeOffset, CancellationToken, Task<ApplicationError?>> mutation,
        CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var state = await initialization.GetForUpdateAsync(transactionCancellationToken);
                if (!state.IsClosed)
                {
                    return CommandResult<OperatorAccountView>.Failed(new ApplicationError(
                        "operator_administration_unavailable",
                        ApplicationErrorCategory.Conflict,
                        "Operator administration is unavailable until initialization is closed."));
                }

                var owner = await LoadCurrentOwnerAsync(transactionCancellationToken);
                if (owner is null)
                {
                    return OwnerRequired();
                }

                var target = owner.Id == targetId
                    ? owner
                    : await operatorAccounts.GetByIdAsync(targetId, transactionCancellationToken);
                if (target is null)
                {
                    return NotFound();
                }

                if (target.Revision != expectedRevision)
                {
                    return CommandResult<OperatorAccountView>.Failed(new ApplicationError(
                        "operator_revision_mismatch",
                        ApplicationErrorCategory.Conflict,
                        "The operator changed; reload before retrying."));
                }

                var error = await mutation(target, clock.UtcNow, transactionCancellationToken);
                return error is null
                    ? CommandResult<OperatorAccountView>.Succeeded(
                        await ViewAsync(target, canAdminister: true, transactionCancellationToken))
                    : CommandResult<OperatorAccountView>.Failed(error);
            },
            cancellationToken);

    private async Task<OperatorAccount?> LoadCurrentOwnerAsync(CancellationToken cancellationToken)
    {
        if (!TryGetHumanActor(out var actorId, out var subject)
            || currentActor.OperatorStatus != OperatorAccountStatus.Active
            || !currentActor.Roles.Contains(nameof(OperatorRole.Owner)))
        {
            return null;
        }

        var account = await operatorAccounts.GetByIdAsync(actorId, cancellationToken);
        return account is { IsOwner: true }
            && account.KeycloakSubject.Equals(subject, StringComparison.Ordinal)
                ? account
                : null;
    }

    private bool TryGetHumanActor(out Guid operatorAccountId, out string subject)
    {
        if (currentActor.IsAuthenticated
            && currentActor.Kind == CurrentActorKind.HumanOperator
            && currentActor.OperatorAccountId is { Version: 7 } actorId
            && !string.IsNullOrWhiteSpace(currentActor.Subject)
            && currentActor.Subject.Length <= 200)
        {
            operatorAccountId = actorId;
            subject = currentActor.Subject;
            return true;
        }

        operatorAccountId = default;
        subject = string.Empty;
        return false;
    }

    private async Task<OperatorAccountView> ViewAsync(
        OperatorAccount account,
        bool canAdminister,
        CancellationToken cancellationToken)
    {
        var actions = new HashSet<OperatorAction>();
        if (canAdminister)
        {
            if (account.Status == OperatorAccountStatus.Pending)
            {
                actions.Add(OperatorAction.Activate);
            }
            else if (account.Status == OperatorAccountStatus.Disabled)
            {
                actions.Add(OperatorAction.Enable);
            }
            else
            {
                var hasOtherOwner = !account.IsOwner
                    || await operatorAccounts.HasActiveOwnerOtherThanAsync(account.Id, cancellationToken);
                if (hasOtherOwner)
                {
                    actions.Add(OperatorAction.Disable);
                }

                if (account.RoleAssignments.Count < Enum.GetValues<OperatorRole>().Length)
                {
                    actions.Add(OperatorAction.GrantRole);
                }

                if (account.RoleAssignments.Count > 1
                    && (hasOtherOwner
                        || account.RoleAssignments.Any(assignment => assignment.Role != OperatorRole.Owner)))
                {
                    actions.Add(OperatorAction.RevokeRole);
                }
            }
        }

        return new(
            account.Id,
            account.KeycloakSubject,
            account.Status,
            account.RoleAssignments.Select(assignment => assignment.Role).ToArray(),
            account.Revision,
            account.CreatedAt,
            account.UpdatedAt,
            actions);
    }

    private static CommandResult<OperatorAccountView> OwnerRequired() =>
        CommandResult<OperatorAccountView>.Failed(OwnerError());

    private static ApplicationError OwnerError() =>
        new(
            "operator_owner_required",
            ApplicationErrorCategory.Authorization,
            "Active Owner authority is required.");

    private static CommandResult<OperatorAccountView> NotFound() =>
        CommandResult<OperatorAccountView>.Failed(new ApplicationError(
            "operator_not_found",
            ApplicationErrorCategory.NotFound,
            "The operator was not found."));

    private static ApplicationError StateConflict(string message) =>
        new("operator_state_conflict", ApplicationErrorCategory.Conflict, message);

    private static ApplicationError LastOwnerError() =>
        new(
            "last_active_owner_required",
            ApplicationErrorCategory.Conflict,
            "At least one active Owner must remain.");

    private static Task<ApplicationError?> MutationResult(ApplicationError? error) =>
        Task.FromResult(error);
}

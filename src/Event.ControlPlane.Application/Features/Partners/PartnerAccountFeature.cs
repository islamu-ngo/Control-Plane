// ABOUTME: Bootstraps and reads the single active managed-hosting partner for this installation.
// ABOUTME: Generates ownership identifiers server-side and never accepts a partner scope from callers.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Partners;

public sealed record PartnerAccountView(
    Guid Id,
    string DisplayName,
    AccountStatus Status,
    long Revision,
    ControlPlaneCapacityPolicy CapacityPolicy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    internal static PartnerAccountView From(PartnerAccount partner) =>
        new(
            partner.Id,
            partner.DisplayName,
            partner.Status,
            partner.Revision,
            partner.CapacityPolicy,
            partner.CreatedAt,
            partner.UpdatedAt);
}

public sealed record BootstrapPartnerAccountCommand(string DisplayName)
    : IRequest<CommandResult<PartnerAccountView>>, IAuthorizedRequest;

public sealed record GetCurrentPartnerAccountQuery
    : IRequest<CommandResult<PartnerAccountView>>, IAuthorizedRequest;

public sealed record PartnerAccountContextView(PartnerAccountView? Partner);

public sealed record GetPartnerAccountContextQuery
    : IRequest<CommandResult<PartnerAccountContextView>>, IAuthorizedRequest;

public sealed record UpdateControlPlaneCapacityPolicyCommand(
    long ExpectedRevision,
    int MaximumActiveCustomers,
    int MaximumManagedInstancesPerCustomer,
    int MaximumActiveOperations,
    int MaximumActiveOnboardingPerCustomer,
    int MaximumProviderProfilesPerCustomer,
    int MaximumActiveOperationsPerDeployment)
    : IRequest<CommandResult<PartnerAccountView>>, IAuthorizedRequest;

public sealed class BootstrapPartnerAccountCommandHandler(
    IPartnerAccountRepository partnerAccounts,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<BootstrapPartnerAccountCommand, CommandResult<PartnerAccountView>>
{
    public async Task<CommandResult<PartnerAccountView>> Handle(
        BootstrapPartnerAccountCommand request,
        CancellationToken cancellationToken)
    {
        await new BootstrapPartnerAccountCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var displayName = request.DisplayName.Trim();
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var activePartner = await partnerAccounts.GetActiveAsync(transactionCancellationToken);
                if (activePartner is not null)
                {
                    return activePartner.DisplayName.Equals(displayName, StringComparison.Ordinal)
                        ? CommandResult<PartnerAccountView>.Succeeded(
                            PartnerAccountView.From(activePartner))
                        : CommandResult<PartnerAccountView>.Failed(new ApplicationError(
                            "partner_already_bootstrapped",
                            ApplicationErrorCategory.Conflict,
                            "This Control Plane already has an active partner account."));
                }

                var partner = PartnerAccount.Create(uuidGenerator.New(), displayName, clock.UtcNow);
                await partnerAccounts.AddAsync(partner, transactionCancellationToken);
                return CommandResult<PartnerAccountView>.Succeeded(PartnerAccountView.From(partner));
            },
            cancellationToken);
    }
}

public sealed class GetCurrentPartnerAccountQueryHandler(
    IPartnerAccountRepository partnerAccounts)
    : IRequestHandler<GetCurrentPartnerAccountQuery, CommandResult<PartnerAccountView>>
{
    public async Task<CommandResult<PartnerAccountView>> Handle(
        GetCurrentPartnerAccountQuery request,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        return partner is null
            ? CommandResult<PartnerAccountView>.Failed(new ApplicationError(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account."))
            : CommandResult<PartnerAccountView>.Succeeded(PartnerAccountView.From(partner));
    }
}

public sealed class GetPartnerAccountContextQueryHandler(
    IPartnerAccountRepository partnerAccounts)
    : IRequestHandler<GetPartnerAccountContextQuery, CommandResult<PartnerAccountContextView>>
{
    public async Task<CommandResult<PartnerAccountContextView>> Handle(
        GetPartnerAccountContextQuery request,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        return CommandResult<PartnerAccountContextView>.Succeeded(
            new PartnerAccountContextView(
                partner is null ? null : PartnerAccountView.From(partner)));
    }
}

public sealed class UpdateControlPlaneCapacityPolicyCommandHandler(
    IPartnerAccountRepository partnerAccounts,
    ControlPlaneCapacityPolicyService capacity,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<UpdateControlPlaneCapacityPolicyCommand, CommandResult<PartnerAccountView>>
{
    public async Task<CommandResult<PartnerAccountView>> Handle(
        UpdateControlPlaneCapacityPolicyCommand request,
        CancellationToken cancellationToken)
    {
        await new UpdateControlPlaneCapacityPolicyCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var policy = ControlPlaneCapacityPolicy.Create(
            request.MaximumActiveCustomers,
            request.MaximumManagedInstancesPerCustomer,
            request.MaximumActiveOperations,
            request.MaximumActiveOnboardingPerCustomer,
            request.MaximumProviderProfilesPerCustomer,
            request.MaximumActiveOperationsPerDeployment);
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var partner = await partnerAccounts.GetActiveAsync(transactionCancellationToken);
                if (partner is null)
                {
                    return CommandResult<PartnerAccountView>.Failed(new ApplicationError(
                        "partner_not_bootstrapped",
                        ApplicationErrorCategory.NotFound,
                        "This Control Plane does not have an active partner account."));
                }

                await capacity.AcquireLockAsync(partner, transactionCancellationToken);
                partner = await partnerAccounts.ReloadAsync(partner.Id, transactionCancellationToken);
                if (partner is null || partner.Status != AccountStatus.Active)
                {
                    return CommandResult<PartnerAccountView>.Failed(new ApplicationError(
                        "partner_not_bootstrapped",
                        ApplicationErrorCategory.NotFound,
                        "This Control Plane does not have an active partner account."));
                }

                if (partner.Revision != request.ExpectedRevision)
                {
                    return CommandResult<PartnerAccountView>.Failed(new ApplicationError(
                        "partner_revision_mismatch",
                        ApplicationErrorCategory.Conflict,
                        "The partner capacity policy changed; reload before retrying."));
                }

                var capacityError = await capacity.ValidatePolicyAsync(
                    partner,
                    policy,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    return CommandResult<PartnerAccountView>.Failed(capacityError);
                }

                var now = clock.UtcNow;
                partner.UpdateCapacityPolicy(policy, now);
                await auditWriter.AppendAsync(
                    AuditEntry.Create(
                        uuidGenerator.New(),
                        AuditActorKind.HumanOperator,
                        currentActor.Subject!,
                        "partner.capacity-policy-updated",
                        "partner-account",
                        partner.Id.ToString("D"),
                        AuditOutcome.Succeeded,
                        requestContext.CorrelationId,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["revision"] = partner.Revision.ToString(
                                System.Globalization.CultureInfo.InvariantCulture)
                        },
                        now),
                    transactionCancellationToken);
                return CommandResult<PartnerAccountView>.Succeeded(PartnerAccountView.From(partner));
            },
            cancellationToken);
    }
}

internal sealed class BootstrapPartnerAccountCommandValidator
    : AbstractValidator<BootstrapPartnerAccountCommand>
{
    public BootstrapPartnerAccountCommandValidator() =>
        RuleFor(request => request.DisplayName)
            .NotEmpty()
            .MaximumLength(200);
}

internal sealed class UpdateControlPlaneCapacityPolicyCommandValidator
    : AbstractValidator<UpdateControlPlaneCapacityPolicyCommand>
{
    public UpdateControlPlaneCapacityPolicyCommandValidator()
    {
        RuleFor(request => request.ExpectedRevision).GreaterThan(0);
        RuleFor(request => request.MaximumActiveCustomers).InclusiveBetween(1, 10_000);
        RuleFor(request => request.MaximumManagedInstancesPerCustomer).InclusiveBetween(1, 1_000);
        RuleFor(request => request.MaximumActiveOperations).InclusiveBetween(1, 1_000);
        RuleFor(request => request.MaximumActiveOnboardingPerCustomer).InclusiveBetween(1, 1_000);
        RuleFor(request => request.MaximumProviderProfilesPerCustomer).InclusiveBetween(1, 1_000);
        RuleFor(request => request.MaximumActiveOperationsPerDeployment).InclusiveBetween(1, 20);
    }
}

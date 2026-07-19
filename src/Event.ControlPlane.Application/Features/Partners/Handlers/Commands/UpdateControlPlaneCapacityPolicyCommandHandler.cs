// ABOUTME: Updates the active partner capacity policy inside the existing transaction boundary.
// ABOUTME: Preserves locking, revision checks, capacity validation, and audit evidence.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Partners;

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
        var auditEntryId = uuidGenerator.New();
        var now = clock.UtcNow;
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

                var policy = ControlPlaneCapacityPolicy.Create(
                    request.MaximumActiveCustomers,
                    request.MaximumManagedInstancesPerCustomer,
                    request.MaximumActiveOperations,
                    request.MaximumActiveOnboardingPerCustomer,
                    request.MaximumProviderProfilesPerCustomer,
                    request.MaximumActiveOperationsPerDeployment);
                var capacityError = await capacity.ValidatePolicyAsync(
                    partner,
                    policy,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    return CommandResult<PartnerAccountView>.Failed(capacityError);
                }

                partner.UpdateCapacityPolicy(policy, now);
                await auditWriter.AppendAsync(
                    AuditEntry.Create(
                        auditEntryId,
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

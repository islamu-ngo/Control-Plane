// ABOUTME: Adopts an existing SingleTenant Event instance for the active partner.
// ABOUTME: Preserves capacity checks, manual validation, transactional writes, and audit evidence.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;
public sealed class AdoptExistingEventInstanceCommandHandler(
    ActivePartnerManagedInstanceAccess access,
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    IManagedEventInstanceRepository managedInstances,
    ControlPlaneCapacityPolicyService capacity,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IAuditWriter auditWriter,
    ICommercialAttributionRepository commercialAttributions)
    : IRequestHandler<AdoptExistingEventInstanceCommand, CommandResult<ManagedEventInstanceView>>
{
    public async Task<CommandResult<ManagedEventInstanceView>> Handle(
        AdoptExistingEventInstanceCommand request,
        CancellationToken cancellationToken)
    {
        await new AdoptExistingEventInstanceCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        if (request.EventDeploymentMode != EventDeploymentMode.SingleTenant)
        {
            return ManagedEventInstanceFeatureResults.Failed<ManagedEventInstanceView>(
                "existing_instance_mode_not_supported",
                ApplicationErrorCategory.Validation,
                "The initial existing-instance adoption path requires explicit SingleTenant mode.");
        }

        var context = await access.GetCreateContextAsync(request.CustomerAccountId, cancellationToken);
        if (!context.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<ManagedEventInstanceView>(context.Error!);
        }

        var partnerAccountId = context.Value!.Partner.Id;
        var customerAccountId = context.Value.Customer.Id;
        var managedInstanceId = uuidGenerator.New();
        var auditEntryId = uuidGenerator.New();
        var attributionEntryId = uuidGenerator.New();
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                await capacity.AcquireLockAsync(partnerAccountId, transactionCancellationToken);
                var partner = await partnerAccounts.ReloadAsync(
                    partnerAccountId,
                    transactionCancellationToken);
                var customer = await customerAccounts.ReloadAsync(
                    customerAccountId,
                    transactionCancellationToken);
                if (partner is null
                    || partner.Status != Event.ControlPlane.Domain.Accounts.AccountStatus.Active
                    || customer is null
                    || customer.PartnerAccountId != partner.Id
                    || customer.Status != Event.ControlPlane.Domain.Accounts.AccountStatus.Active)
                {
                    return ManagedEventInstanceFeatureResults.Failed<ManagedEventInstanceView>(
                        "customer_not_found",
                        ApplicationErrorCategory.NotFound,
                        "The active customer account was not found.");
                }

                var capacityError = await capacity.CheckManagedInstanceCapacityAsync(
                    partner,
                    customer.Id,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    return CommandResult<ManagedEventInstanceView>.Failed(capacityError);
                }

                var duplicate = await managedInstances.GetByPublicEndpointAsync(
                    request.PublicEndpoint,
                    transactionCancellationToken);
                if (duplicate is not null)
                {
                    return ManagedEventInstanceFeatureResults.Failed<ManagedEventInstanceView>(
                        "managed_event_instance_endpoint_conflict",
                        ApplicationErrorCategory.Conflict,
                        "That Event public endpoint is already managed.");
                }

                var now = clock.UtcNow;
                var instance = ManagedEventInstance.CreateAdopted(
                    managedInstanceId,
                    customer.Id,
                    request.DisplayName,
                    request.EventDeploymentMode,
                    request.Environment,
                    request.PublicEndpoint,
                    now);
                await managedInstances.AddAsync(instance, transactionCancellationToken);
                await auditWriter.AppendAsync(
                    CreateAudit(
                        auditEntryId,
                        "managed-event-instance.adopted",
                        instance.Id,
                        now,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["customerAccountId"] = instance.CustomerAccountId.ToString("D"),
                            ["eventDeploymentMode"] = instance.EventDeploymentMode.ToString(),
                            ["environment"] = instance.Environment.ToString()
                        }),
                    transactionCancellationToken);
                await commercialAttributions.TryAddAsync(
                    CommercialAttributionEntry.Create(
                        attributionEntryId,
                        partner.Id,
                        customer.Id,
                        null,
                        $"managed-event-instance:{instance.Id:D}:adopted",
                        "managed-instance.adopted",
                        customer.CommercialAttributionReference ?? customer.Id.ToString("D"),
                        requestContext.CorrelationId,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["managedEventInstanceId"] = instance.Id.ToString("D"),
                            ["status"] = "Adopted"
                        },
                        now,
                        now),
                    transactionCancellationToken);
                return CommandResult<ManagedEventInstanceView>.Succeeded(
                    ManagedEventInstanceView.From(instance, true, true));
            },
            cancellationToken);
    }

    private AuditEntry CreateAudit(
        Guid auditEntryId,
        string action,
        Guid instanceId,
        DateTimeOffset occurredAt,
        IReadOnlyDictionary<string, string> metadata) =>
        AuditEntry.Create(
            auditEntryId,
            AuditActorKind.HumanOperator,
            currentActor.Subject!,
            action,
            "managed-event-instance",
            instanceId.ToString("D"),
            AuditOutcome.Succeeded,
            requestContext.CorrelationId,
            metadata,
            occurredAt);
}

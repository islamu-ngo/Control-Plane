// ABOUTME: Implements the IAuditEntryRepository and IAuditWriter persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Onboarding;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class AuditEntryRepository(ControlPlaneDbContext dbContext) :
    IAuditEntryRepository,
    IAuditWriter
{
    public Task<PaginatedResult<AuditEntry>> ListAsync(
        IQuerySpecification<AuditEntry> specification,
        CancellationToken cancellationToken) =>
        dbContext.AuditEntries.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(AuditEntry auditEntry, CancellationToken cancellationToken) =>
        await dbContext.AuditEntries.AddAsync(auditEntry, cancellationToken);

    public async Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken)
    {
        var partner = await dbContext.PartnerAccounts.SingleOrDefaultAsync(
            entity => entity.Status == AccountStatus.Active,
            cancellationToken);
        if (partner is null)
        {
            if (await dbContext.PartnerAccounts.AnyAsync(cancellationToken)
                || !IsPrePartnerCredentialAudit(auditEntry))
            {
                throw new InvalidOperationException("Audit evidence requires one active partner account.");
            }

            await AddAsync(auditEntry, cancellationToken);
            return;
        }

        var attribution = await ResolveAuditAttributionAsync(
            auditEntry,
            partner.Id,
            cancellationToken);
        auditEntry.Attribute(partner.Id, attribution.CustomerAccountId, attribution.DeploymentId);
        await AddAsync(auditEntry, cancellationToken);
    }

    private static bool IsPrePartnerCredentialAudit(AuditEntry entry) =>
        entry.ActorKind == AuditActorKind.Service
        && string.Equals(entry.ActorId, "credential-file-cleanup-worker", StringComparison.Ordinal)
        && string.Equals(entry.ResourceType, "credential-file-intent", StringComparison.Ordinal)
        && entry.Action is "credential-file.deleted" or "credential-file.cleanup-failed";

    private async Task<AuditAttribution> ResolveAuditAttributionAsync(
        AuditEntry auditEntry,
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        var customerAccountId = MetadataId(auditEntry, "customerAccountId");
        var deploymentId = MetadataId(auditEntry, "deploymentId");
        var resourceId = Guid.TryParse(auditEntry.ResourceId, out var parsed) && parsed.Version == 7
            ? parsed
            : (Guid?)null;
        switch (auditEntry.ResourceType)
        {
            case "partner-account":
                if (resourceId != partnerAccountId)
                {
                    throw new InvalidOperationException("The audit partner resource is inconsistent.");
                }

                break;
            case "customer-account" when resourceId is { } id:
                customerAccountId = id;
                break;
            case "event-deployment" when resourceId is { } id:
                deploymentId = id;
                break;
            case "managed-event-instance" when resourceId is { } id:
                var instance = await dbContext.ManagedEventInstances
                    .AsNoTracking()
                    .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken)
                    ?? throw new InvalidOperationException("The audit managed instance was not found.");
                customerAccountId = instance.CustomerAccountId;
                deploymentId = instance.DeploymentId;
                break;
            case "provisioning-operation" when resourceId is { } id:
                var operation = await dbContext.ProvisioningOperations
                    .AsNoTracking()
                    .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken)
                    ?? throw new InvalidOperationException("The audit provisioning operation was not found.");
                if (operation.DeploymentId is { } operationDeploymentId)
                {
                    deploymentId = operationDeploymentId;
                }
                else if (operation.ManagedEventInstanceId is { } managedInstanceId)
                {
                    var target = await dbContext.ManagedEventInstances
                        .AsNoTracking()
                        .SingleAsync(entity => entity.Id == managedInstanceId, cancellationToken);
                    customerAccountId = target.CustomerAccountId;
                    deploymentId = target.DeploymentId;
                }
                else if (operation.ClientOnboardingOrderId is { } onboardingOrderId)
                {
                    var operationOrder = await dbContext.ClientOnboardingOrders
                        .AsNoTracking()
                        .SingleAsync(entity => entity.Id == onboardingOrderId, cancellationToken);
                    customerAccountId = operationOrder.CustomerAccountId;
                    deploymentId = await ResolveOnboardingDeploymentAsync(
                        operationOrder,
                        cancellationToken);
                }

                break;
            case "client-onboarding-order" when resourceId is { } id:
                var resourceOrder = await dbContext.ClientOnboardingOrders
                    .AsNoTracking()
                    .SingleAsync(entity => entity.Id == id, cancellationToken);
                customerAccountId = resourceOrder.CustomerAccountId;
                deploymentId = await ResolveOnboardingDeploymentAsync(
                    resourceOrder,
                    cancellationToken);
                break;
            case "support-grant" when resourceId is { } id:
                var grant = await dbContext.SupportGrants
                    .AsNoTracking()
                    .SingleAsync(entity => entity.Id == id, cancellationToken);
                customerAccountId = grant.CustomerAccountId;
                var grantInstance = await dbContext.ManagedEventInstances
                    .AsNoTracking()
                    .SingleAsync(entity => entity.Id == grant.ManagedEventInstanceId, cancellationToken);
                deploymentId = grantInstance.DeploymentId;
                break;
            case "customer-provisioning-profile" when resourceId is { } id:
                var profile = await dbContext.CustomerProvisioningProfileRevisions
                    .AsNoTracking()
                    .SingleAsync(entity => entity.Id == id, cancellationToken);
                customerAccountId = profile.CustomerAccountId;
                break;
            case "registration-challenge" when resourceId is { } id:
                var challenge = await dbContext.RegistrationChallenges
                    .AsNoTracking()
                    .SingleAsync(entity => entity.Id == id, cancellationToken);
                var challengeInstance = await dbContext.ManagedEventInstances
                    .AsNoTracking()
                    .SingleAsync(
                        entity => entity.Id == challenge.ManagedEventInstanceId,
                        cancellationToken);
                customerAccountId = challengeInstance.CustomerAccountId;
                deploymentId = challenge.DeploymentId;
                break;
        }

        EventDeployment? deployment = null;
        if (deploymentId is { } exactDeploymentId)
        {
            deployment = await dbContext.EventDeployments
                .AsNoTracking()
                .SingleOrDefaultAsync(entity => entity.Id == exactDeploymentId, cancellationToken)
                ?? throw new InvalidOperationException("The audit deployment attribution was not found.");
            customerAccountId ??= deployment.CustomerAccountId;
            if (customerAccountId != deployment.CustomerAccountId)
            {
                throw new InvalidOperationException("The audit customer and deployment attribution disagree.");
            }
        }

        if (customerAccountId is { } exactCustomerAccountId)
        {
            var customer = await dbContext.CustomerAccounts
                .AsNoTracking()
                .SingleOrDefaultAsync(entity => entity.Id == exactCustomerAccountId, cancellationToken);
            if (customer is null || customer.PartnerAccountId != partnerAccountId)
            {
                throw new InvalidOperationException("The audit customer attribution is outside the active partner.");
            }
        }

        return new AuditAttribution(customerAccountId, deployment?.Id);
    }

    private async Task<Guid?> ResolveOnboardingDeploymentAsync(
        ClientOnboardingOrder order,
        CancellationToken cancellationToken)
    {
        if (order.DedicatedDeploymentId is { } dedicatedDeploymentId)
        {
            return dedicatedDeploymentId;
        }

        if (order.TargetManagedInstanceId is not { } targetManagedInstanceId)
        {
            return null;
        }

        var target = await dbContext.ManagedEventInstances
            .AsNoTracking()
            .SingleAsync(entity => entity.Id == targetManagedInstanceId, cancellationToken);
        if (target.CustomerAccountId != order.CustomerAccountId)
        {
            throw new InvalidOperationException(
                "The audit onboarding target and customer attribution disagree.");
        }

        return target.DeploymentId;
    }

    private static Guid? MetadataId(AuditEntry entry, string key) =>
        entry.Metadata.TryGetValue(key, out var value)
            && Guid.TryParse(value, out var id)
            && id.Version == 7
                ? id
                : null;

    private sealed record AuditAttribution(Guid? CustomerAccountId, Guid? DeploymentId);

}

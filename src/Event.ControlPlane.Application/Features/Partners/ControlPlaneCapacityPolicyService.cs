// ABOUTME: Enforces finite private Control Plane fleet ceilings under the single-partner transaction lock.
// ABOUTME: Counts only local hosting operations and never evaluates Event tenant plans, quotas, or billing.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.Features.Partners;

public sealed class ControlPlaneCapacityPolicyService(
    IPartnerAccountRepository partners,
    ICustomerAccountRepository customers,
    IManagedEventInstanceRepository managedInstances,
    IProvisioningOperationRepository operations,
    IClientOnboardingOrderRepository onboardingOrders,
    ICustomerProvisioningProfileRevisionRepository profiles)
{
    public Task AcquireLockAsync(PartnerAccount partner, CancellationToken cancellationToken) =>
        partners.AcquireCapacityLockAsync(partner.Id, cancellationToken);

    public Task AcquireLockAsync(Guid partnerAccountId, CancellationToken cancellationToken) =>
        partners.AcquireCapacityLockAsync(partnerAccountId, cancellationToken);

    public async Task<ApplicationError?> CheckActiveCustomerCapacityAsync(
        PartnerAccount partner,
        CancellationToken cancellationToken) =>
        await customers.CountActiveAsync(partner.Id, cancellationToken)
            >= partner.CapacityPolicy.MaximumActiveCustomers
            ? CapacityReached(
                "partner_active_customer_capacity_reached",
                "The active customer ceiling for this Control Plane installation has been reached.")
            : null;

    public async Task<ApplicationError?> CheckManagedInstanceCapacityAsync(
        PartnerAccount partner,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        await CountManagedInstanceCapacityUsageAsync(
            partner.Id,
            customerAccountId,
            cancellationToken) >= partner.CapacityPolicy.MaximumManagedInstancesPerCustomer
            ? CapacityReached(
                "customer_managed_instance_capacity_reached",
                "The managed-instance ceiling for this customer has been reached.")
            : null;

    public async Task<ApplicationError?> CheckManagedInstanceMaterializationCapacityAsync(
        PartnerAccount partner,
        Guid customerAccountId,
        Guid onboardingOrderId,
        Guid rootOperationId,
        CancellationToken cancellationToken)
    {
        if (!await onboardingOrders.HasActiveDedicatedReservationAsync(
                partner.Id,
                customerAccountId,
                onboardingOrderId,
                rootOperationId,
                cancellationToken))
        {
            return CapacityReached(
                "dedicated_instance_reservation_invalid",
                "The dedicated managed-instance reservation is missing or no longer active.");
        }

        return await CountManagedInstanceCapacityUsageAsync(
                partner.Id,
                customerAccountId,
                cancellationToken) > partner.CapacityPolicy.MaximumManagedInstancesPerCustomer
            ? CapacityReached(
                "customer_managed_instance_capacity_reached",
                "The managed-instance ceiling for this customer has been exceeded.")
            : null;
    }

    public async Task<ApplicationError?> CheckOperationCapacityAsync(
        PartnerAccount partner,
        Guid? deploymentId,
        CancellationToken cancellationToken)
    {
        if (await operations.CountActiveAsync(cancellationToken)
            >= partner.CapacityPolicy.MaximumActiveOperations)
        {
            return CapacityReached(
                "partner_active_operation_capacity_reached",
                "The active operation ceiling for this Control Plane installation has been reached.");
        }

        return deploymentId is { } id
            && await operations.CountActiveByDeploymentAsync(id, cancellationToken)
                >= partner.CapacityPolicy.MaximumActiveOperationsPerDeployment
            ? CapacityReached(
                "deployment_active_operation_capacity_reached",
                "The active operation ceiling for this deployment has been reached.")
            : null;
    }

    public async Task<ApplicationError?> CheckOnboardingCapacityAsync(
        PartnerAccount partner,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        await onboardingOrders.CountActiveByCustomerAsync(
            partner.Id,
            customerAccountId,
            cancellationToken) >= partner.CapacityPolicy.MaximumActiveOnboardingPerCustomer
            ? CapacityReached(
                "customer_active_onboarding_capacity_reached",
                "The active onboarding ceiling for this customer has been reached.")
            : null;

    public async Task<ApplicationError?> CheckProviderProfileCapacityAsync(
        PartnerAccount partner,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        await profiles.CountByCustomerAsync(partner.Id, customerAccountId, cancellationToken)
            >= partner.CapacityPolicy.MaximumProviderProfilesPerCustomer
            ? CapacityReached(
                "customer_provider_profile_capacity_reached",
                "The provider resource profile ceiling for this customer has been reached.")
            : null;

    public async Task<ApplicationError?> ValidatePolicyAsync(
        PartnerAccount partner,
        ControlPlaneCapacityPolicy policy,
        CancellationToken cancellationToken)
    {
        if (await customers.CountActiveAsync(partner.Id, cancellationToken)
                > policy.MaximumActiveCustomers
            || await operations.CountActiveAsync(cancellationToken)
                > policy.MaximumActiveOperations
            || await operations.GetMaximumActiveByDeploymentAsync(cancellationToken)
                > policy.MaximumActiveOperationsPerDeployment)
        {
            return CapacityReached(
                "capacity_policy_below_current_usage",
                "The requested capacity policy is below current active installation usage.");
        }

        var pageNumber = 1;
        while (true)
        {
            var page = await customers.ListAsync(
                new QuerySpecification<CustomerAccount>(
                    customer => customer.PartnerAccountId == partner.Id,
                    [new(customer => customer.Id)],
                    new PageRequest(pageNumber, PageRequest.MaximumPageSize)),
                cancellationToken);
            foreach (var customer in page.Items)
            {
                if (await CountManagedInstanceCapacityUsageAsync(
                        partner.Id,
                        customer.Id,
                        cancellationToken) > policy.MaximumManagedInstancesPerCustomer
                    || await onboardingOrders.CountActiveByCustomerAsync(
                        partner.Id,
                        customer.Id,
                        cancellationToken) > policy.MaximumActiveOnboardingPerCustomer
                    || await profiles.CountByCustomerAsync(
                        partner.Id,
                        customer.Id,
                        cancellationToken) > policy.MaximumProviderProfilesPerCustomer)
                {
                    return CapacityReached(
                        "capacity_policy_below_current_usage",
                        "The requested capacity policy is below current customer usage.");
                }
            }

            if (page.Items.Count == 0 || pageNumber * page.PageSize >= page.TotalCount)
            {
                return null;
            }

            pageNumber++;
        }
    }

    private static ApplicationError CapacityReached(string code, string message) =>
        new(code, ApplicationErrorCategory.Conflict, message);

    private async Task<int> CountManagedInstanceCapacityUsageAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        checked(
            await managedInstances.CountActiveByCustomerAsync(customerAccountId, cancellationToken)
            + await onboardingOrders.CountActiveDedicatedReservationsByCustomerAsync(
                partnerAccountId,
                customerAccountId,
                cancellationToken));
}

// ABOUTME: Loads managed-instance prerequisites through the active partner and customer ownership boundary.
// ABOUTME: Returns not-found for cross-partner identifiers and requires validated Coolify discovery before binding.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.Features.ManagedInstances;

internal sealed record ManagedInstanceCreateContext(
    PartnerAccount Partner,
    CustomerAccount Customer);

internal sealed record ManagedInstanceAccessContext(
    PartnerAccount Partner,
    CustomerAccount Customer,
    ManagedEventInstance Instance);

public sealed class ActivePartnerManagedInstanceAccess(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    IManagedEventInstanceRepository managedInstances,
    IInfrastructureConnectionRepository infrastructureConnections)
{
    internal async Task<CommandResult<ManagedInstanceCreateContext>> GetCreateContextAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return Failed<ManagedInstanceCreateContext>(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account.");
        }

        var customer = await customerAccounts.GetByIdAsync(customerAccountId, cancellationToken);
        if (customer is null || customer.PartnerAccountId != partner.Id)
        {
            return Failed<ManagedInstanceCreateContext>(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found.");
        }

        if (customer.Status != AccountStatus.Active)
        {
            return Failed<ManagedInstanceCreateContext>(
                "customer_not_active",
                ApplicationErrorCategory.Conflict,
                "The customer account must be active.");
        }

        return CommandResult<ManagedInstanceCreateContext>.Succeeded(new(partner, customer));
    }

    internal async Task<CommandResult<ManagedInstanceAccessContext>> GetInstanceContextAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        var instance = await managedInstances.GetByIdAsync(managedEventInstanceId, cancellationToken);
        if (partner is null || instance is null)
        {
            return InstanceNotFound();
        }

        var customer = await customerAccounts.GetByIdAsync(instance.CustomerAccountId, cancellationToken);
        return customer is null || customer.PartnerAccountId != partner.Id
            ? InstanceNotFound()
            : CommandResult<ManagedInstanceAccessContext>.Succeeded(new(partner, customer, instance));
    }

    internal async Task<CommandResult<InfrastructureConnection>> GetDiscoverableConnectionAsync(
        Guid infrastructureConnectionId,
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        var connection = await infrastructureConnections.GetByIdAsync(
            infrastructureConnectionId,
            cancellationToken);
        if (connection is null || connection.PartnerAccountId != partnerAccountId)
        {
            return Failed<InfrastructureConnection>(
                "coolify_connection_not_found",
                ApplicationErrorCategory.NotFound,
                "The Coolify connection was not found.");
        }

        var error = ActivePartnerDeploymentAccess.EnsureDiscoverable(connection);
        return error is null
            ? CommandResult<InfrastructureConnection>.Succeeded(connection)
            : CommandResult<InfrastructureConnection>.Failed(error);
    }

    internal async Task<CommandResult<InfrastructureConnection>> GetConnectionWithCapabilityAsync(
        Guid infrastructureConnectionId,
        Guid partnerAccountId,
        string requiredCapability,
        CancellationToken cancellationToken)
    {
        var connection = await infrastructureConnections.GetByIdAsync(
            infrastructureConnectionId,
            cancellationToken);
        if (connection is null || connection.PartnerAccountId != partnerAccountId)
        {
            return Failed<InfrastructureConnection>(
                "coolify_connection_not_found",
                ApplicationErrorCategory.NotFound,
                "The Coolify connection was not found.");
        }

        return CoolifyConnectionCapabilityPolicy.Supports(connection, requiredCapability)
            ? CommandResult<InfrastructureConnection>.Succeeded(connection)
            : Failed<InfrastructureConnection>(
                "coolify_capability_unavailable",
                ApplicationErrorCategory.Conflict,
                "The validated Coolify capability snapshot does not permit this operation.");
    }

    private static CommandResult<ManagedInstanceAccessContext> InstanceNotFound() =>
        Failed<ManagedInstanceAccessContext>(
            "managed_event_instance_not_found",
            ApplicationErrorCategory.NotFound,
            "The managed Event instance was not found.");

    private static CommandResult<T> Failed<T>(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<T>.Failed(new ApplicationError(code, category, message));
}

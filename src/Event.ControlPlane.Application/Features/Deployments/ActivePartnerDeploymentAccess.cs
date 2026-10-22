// ABOUTME: Loads deployment prerequisites through the active installation partner and explicit ownership checks.
// ABOUTME: Prevents cross-partner customer, connection, and deployment identifiers from becoming access authority.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.Features.Deployments;

internal sealed record DeploymentCreateContext(
    CustomerAccount Customer,
    InfrastructureConnection Connection);

internal sealed record DeploymentAccessContext(
    PartnerAccount Partner,
    EventDeployment Deployment,
    CustomerAccount Customer,
    InfrastructureConnection Connection);

public sealed class ActivePartnerDeploymentAccess(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    IInfrastructureConnectionRepository infrastructureConnections,
    IEventDeploymentRepository deployments)
{
    internal async Task<CommandResult<DeploymentCreateContext>> GetCreateContextAsync(
        Guid customerAccountId,
        Guid infrastructureConnectionId,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return Failed<DeploymentCreateContext>(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account.");
        }

        var customer = await customerAccounts.GetByIdAsync(customerAccountId, cancellationToken);
        if (customer is null || customer.PartnerAccountId != partner.Id)
        {
            return Failed<DeploymentCreateContext>(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found.");
        }

        if (customer.Status != AccountStatus.Active)
        {
            return Failed<DeploymentCreateContext>(
                "customer_not_active",
                ApplicationErrorCategory.Conflict,
                "The customer account must be active.");
        }

        var connection = await infrastructureConnections.GetByIdAsync(
            infrastructureConnectionId,
            cancellationToken);
        if (connection is null || connection.PartnerAccountId != partner.Id)
        {
            return Failed<DeploymentCreateContext>(
                "coolify_connection_not_found",
                ApplicationErrorCategory.NotFound,
                "The Coolify connection was not found.");
        }

        var discoverable = EnsureDiscoverable(connection);
        return discoverable is null
            ? CommandResult<DeploymentCreateContext>.Succeeded(new(customer, connection))
            : CommandResult<DeploymentCreateContext>.Failed(discoverable);
    }

    internal async Task<CommandResult<DeploymentAccessContext>> GetDeploymentContextAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return Failed<DeploymentAccessContext>(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account.");
        }

        var deployment = await deployments.GetByIdAsync(deploymentId, cancellationToken);
        if (deployment is null)
        {
            return DeploymentNotFound();
        }

        var customer = await customerAccounts.GetByIdAsync(
            deployment.CustomerAccountId,
            cancellationToken);
        var connection = await infrastructureConnections.GetByIdAsync(
            deployment.InfrastructureConnectionId,
            cancellationToken);
        if (customer is null
            || customer.PartnerAccountId != partner.Id
            || connection is null
            || connection.PartnerAccountId != partner.Id)
        {
            return DeploymentNotFound();
        }

        return CommandResult<DeploymentAccessContext>.Succeeded(
            new(partner, deployment, customer, connection));
    }

    internal static ApplicationError? EnsureDiscoverable(InfrastructureConnection connection)
    {
        if (!CoolifyConnectionCapabilityPolicy.Supports(
                connection,
                CoolifyCapabilityNames.ProjectsRead,
                CoolifyCapabilityNames.EnvironmentsRead,
                CoolifyCapabilityNames.ServicesRead,
                CoolifyCapabilityNames.ServersRead))
        {
            return new ApplicationError(
                "coolify_connection_not_discoverable",
                ApplicationErrorCategory.Conflict,
                "The validated Coolify capability snapshot cannot read the resources required for a deployment preview.");
        }

        return null;
    }

    internal static ApplicationError? EnsureReconcilable(InfrastructureConnection connection)
    {
        if (!CoolifyConnectionCapabilityPolicy.Supports(
                connection,
                CoolifyCapabilityNames.ProjectsRead,
                CoolifyCapabilityNames.EnvironmentsRead,
                CoolifyCapabilityNames.ServicesRead,
                CoolifyCapabilityNames.ServicesSensitiveRead,
                CoolifyCapabilityNames.ServersRead))
        {
            return new ApplicationError(
                "coolify_reconciliation_capability_unavailable",
                ApplicationErrorCategory.Conflict,
                "The validated Coolify capability snapshot cannot perform the required provider readback.");
        }

        return null;
    }

    internal static ApplicationError? EnsureProvisionable(
        InfrastructureConnection connection,
        EventDeploymentSpecification specification)
    {
        var requiredCapabilities = specification.InfrastructurePlacement
            == InfrastructurePlacement.ExistingManagedResources
            ? new[]
            {
                CoolifyCapabilityNames.ProjectsRead,
                CoolifyCapabilityNames.EnvironmentsRead,
                CoolifyCapabilityNames.ServicesRead,
                CoolifyCapabilityNames.ServicesSensitiveRead,
                CoolifyCapabilityNames.ServersRead,
                CoolifyCapabilityNames.EnvironmentsWrite,
                CoolifyCapabilityNames.ServicesWrite,
                CoolifyCapabilityNames.ResourcesStartStop
            }
            :
            [
                CoolifyCapabilityNames.ProjectsRead,
                CoolifyCapabilityNames.EnvironmentsRead,
                CoolifyCapabilityNames.ServicesRead,
                CoolifyCapabilityNames.ServicesSensitiveRead,
                CoolifyCapabilityNames.ServersRead,
                CoolifyCapabilityNames.ProjectsWrite,
                CoolifyCapabilityNames.EnvironmentsWrite,
                CoolifyCapabilityNames.ServicesWrite,
                CoolifyCapabilityNames.ResourcesStartStop
            ];
        return CoolifyConnectionCapabilityPolicy.Supports(connection, requiredCapabilities)
            ? EventCompatibilityPolicy.Evaluate()
            : new ApplicationError(
                "coolify_provisioning_capability_unavailable",
                ApplicationErrorCategory.Conflict,
                "The validated Coolify capability snapshot does not permit the approved deployment plan.");
    }

    internal static bool CanProvision(
        InfrastructureConnection connection,
        EventDeploymentSpecification specification) =>
        EnsureProvisionable(connection, specification) is null;

    private static CommandResult<DeploymentAccessContext> DeploymentNotFound() =>
        Failed<DeploymentAccessContext>(
            "deployment_not_found",
            ApplicationErrorCategory.NotFound,
            "The Event deployment was not found.");

    private static CommandResult<T> Failed<T>(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<T>.Failed(new ApplicationError(code, category, message));
}

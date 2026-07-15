// ABOUTME: Defines explicit Event management capabilities required by Control Plane use cases.
// ABOUTME: Keeps Event business data, transport details, and credentials outside Application.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Application.Infrastructure;

public interface IEventManagementClient
{
    Task<CommandResult<EventInstanceStatus>> GetStatusAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        CancellationToken cancellationToken);

    Task<CommandResult<EventUpgradePreflight>> GetUpgradePreflightAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        string targetEventVersion,
        string targetManagementApiVersion,
        CancellationToken cancellationToken);

    Task<CommandResult<EventUpgradePostflight>> GetUpgradePostflightAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        string expectedEventVersion,
        string expectedManagementApiVersion,
        CancellationToken cancellationToken);

    Task<CommandResult<EventManagementCapabilities>> GetCapabilitiesAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        CancellationToken cancellationToken);

    Task<CommandResult<EventTenantProvisioningPreflight>> EvaluateTenantProvisioningPreflightAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        EventTenantProvisioningRequest request,
        CancellationToken cancellationToken);

    Task<CommandResult<EventTenantProvisioningOperation>> ProvisionTenantAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        EventTenantProvisioningRequest request,
        CancellationToken cancellationToken);

    Task<CommandResult<EventTenantProvisioningOperation>> GetTenantProvisioningOperationAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        Guid operationId,
        CancellationToken cancellationToken);

    Task<CommandResult<EventTenantProvisioningOperation>> CancelTenantProvisioningOperationAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        Guid operationId,
        CancellationToken cancellationToken);
}

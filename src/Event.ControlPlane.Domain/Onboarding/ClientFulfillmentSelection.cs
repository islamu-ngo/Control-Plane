// ABOUTME: Models how a partner fulfills one client order independently from Event and infrastructure modes.
// ABOUTME: Rejects tenant-in-existing-instance requests unless they target a MultiTenant managed instance.

using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

public enum ClientFulfillmentMode
{
    DedicatedInstance = 1,
    TenantInExistingInstance = 2
}

public sealed record ClientFulfillmentSelection
{
    private ClientFulfillmentSelection(
        ClientFulfillmentMode fulfillmentMode,
        EventDeploymentMode eventDeploymentMode,
        InfrastructurePlacement? infrastructurePlacement,
        Guid? targetManagedInstanceId)
    {
        ClientFulfillmentCompatibility.Validate(
            fulfillmentMode,
            eventDeploymentMode,
            infrastructurePlacement);

        if (fulfillmentMode == ClientFulfillmentMode.DedicatedInstance)
        {
            if (targetManagedInstanceId is not null)
            {
                throw new ArgumentException(
                    "A dedicated instance cannot target an existing managed instance.",
                    nameof(targetManagedInstanceId));
            }
        }
        else
        {
            DomainIdentity.RequireVersion7(
                targetManagedInstanceId ?? Guid.Empty,
                nameof(targetManagedInstanceId));
        }

        FulfillmentMode = fulfillmentMode;
        EventDeploymentMode = eventDeploymentMode;
        InfrastructurePlacement = infrastructurePlacement;
        TargetManagedInstanceId = targetManagedInstanceId;
    }

    public ClientFulfillmentMode FulfillmentMode { get; }
    public EventDeploymentMode EventDeploymentMode { get; }
    public InfrastructurePlacement? InfrastructurePlacement { get; }
    public Guid? TargetManagedInstanceId { get; }

    public static ClientFulfillmentSelection Create(
        ClientFulfillmentMode fulfillmentMode,
        EventDeploymentMode eventDeploymentMode,
        InfrastructurePlacement? infrastructurePlacement,
        Guid? targetManagedInstanceId) =>
        new(
            fulfillmentMode,
            eventDeploymentMode,
            infrastructurePlacement,
            targetManagedInstanceId);

    public static ClientFulfillmentSelection ForDedicatedInstance(
        InfrastructurePlacement infrastructurePlacement,
        EventDeploymentMode eventDeploymentMode = EventDeploymentMode.SingleTenant) =>
        new(
            ClientFulfillmentMode.DedicatedInstance,
            eventDeploymentMode,
            infrastructurePlacement,
            null);

    public static ClientFulfillmentSelection ForTenantInExistingInstance(
        Guid targetManagedInstanceId,
        EventDeploymentMode targetEventDeploymentMode) =>
        new(
            ClientFulfillmentMode.TenantInExistingInstance,
            targetEventDeploymentMode,
            null,
            targetManagedInstanceId);
}

internal static class ClientFulfillmentCompatibility
{
    public static void Validate(
        ClientFulfillmentMode fulfillmentMode,
        EventDeploymentMode eventDeploymentMode,
        InfrastructurePlacement? infrastructurePlacement)
    {
        if (!Enum.IsDefined(fulfillmentMode) || !Enum.IsDefined(eventDeploymentMode))
        {
            throw new ArgumentOutOfRangeException(
                nameof(fulfillmentMode),
                "Every fulfillment choice must be defined.");
        }

        if (fulfillmentMode == ClientFulfillmentMode.DedicatedInstance)
        {
            if (infrastructurePlacement is null || !Enum.IsDefined(infrastructurePlacement.Value))
            {
                throw new ArgumentException(
                    "A dedicated instance requires an infrastructure placement.",
                    nameof(infrastructurePlacement));
            }

            return;
        }

        if (eventDeploymentMode != EventDeploymentMode.MultiTenant)
        {
            throw new ArgumentException(
                "Tenant fulfillment requires a MultiTenant Event instance.",
                nameof(eventDeploymentMode));
        }

        if (infrastructurePlacement is not null)
        {
            throw new ArgumentException(
                "Tenant fulfillment inherits the target instance infrastructure.",
                nameof(infrastructurePlacement));
        }
    }
}

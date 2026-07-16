// ABOUTME: Defines redacted provider-reconciliation HAL resources for the MVC transport.
// ABOUTME: Exposes bounded drift evidence and authorized reconciliation affordances without credentials.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.API.ManagedInstances;

public sealed record ProviderReconciliationResource(
    Guid Id,
    Guid ManagedEventInstanceId,
    Guid DeploymentId,
    Guid InfrastructureConnectionId,
    long DesiredRevision,
    string DesiredSpecificationHash,
    string DesiredPreviewHash,
    string DesiredStateHash,
    string ObservedStateHash,
    IReadOnlyList<string> DriftCodes,
    ProviderResourceOwnership ServiceOwnership,
    bool IsDrifted,
    bool IsIndeterminate,
    bool IsFresh,
    DateTimeOffset ObservedAt,
    DateTimeOffset FreshUntil,
    bool CanReconcileProvider,
    Uri? ProviderOrigin,
    IReadOnlyList<ManagedInstanceOperationalCapabilityResource> Capabilities,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ProviderReconciliationResource From(ProviderReconciliationView view)
    {
        var root = $"/api/managed-event-instances/{view.ManagedEventInstanceId:D}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["instance"] = new(root, "GET"),
            ["history"] = new($"{root}/provider-reconciliations", "GET")
        };
        if (view.CanReconcileProvider)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.ReconcileProvider,
                $"{root}/provider:reconcile",
                HttpMethods.Post,
                "provider_reconciliation",
                resourceFacts: new CerbosResourceFacts(view.Id));
        }

        return new(
            view.Id,
            view.ManagedEventInstanceId,
            view.DeploymentId,
            view.InfrastructureConnectionId,
            view.DesiredRevision,
            view.DesiredSpecificationHash,
            view.DesiredPreviewHash,
            view.DesiredStateHash,
            view.ObservedStateHash,
            view.DriftCodes,
            view.ServiceOwnership,
            view.IsDrifted,
            view.IsIndeterminate,
            view.IsFresh,
            view.ObservedAt,
            view.FreshUntil,
            view.CanReconcileProvider,
            view.ProviderOrigin,
            view.Capabilities.Select(ManagedInstanceOperationalCapabilityResource.From).ToArray(),
            links);
    }
}

public sealed record ProviderReconciliationHistoryResource(
    Guid ManagedEventInstanceId,
    bool CanReconcileProvider,
    IReadOnlyList<ProviderReconciliationResource> Items,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ProviderReconciliationHistoryResource From(ProviderReconciliationHistoryView view)
    {
        var root = $"/api/managed-event-instances/{view.ManagedEventInstanceId:D}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new($"{root}/provider-reconciliations", "GET"),
            ["instance"] = new(root, "GET")
        };
        if (view.CanReconcileProvider)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.ReconcileProvider,
                $"{root}/provider:reconcile",
                HttpMethods.Post,
                "provider_reconciliation",
                resourceFacts: new CerbosResourceFacts(view.ManagedEventInstanceId));
        }

        return new(
            view.ManagedEventInstanceId,
            view.CanReconcileProvider,
            view.Items.Select(ProviderReconciliationResource.From).ToArray(),
            links);
    }
}

// ABOUTME: Defines the redacted HAL representation returned by provisioning operation endpoints.
// ABOUTME: Preserves deployment, managed-instance, onboarding, polling, and cancellation links.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.API.Operations;

public sealed record ProvisioningOperationResource(
    Guid Id,
    Guid? DeploymentId,
    Guid? ManagedEventInstanceId,
    Guid? ClientOnboardingOrderId,
    ProvisioningOperationKind Kind,
    ProvisioningOperationStatus Status,
    long DesiredStateVersion,
    long? ApprovedRevision,
    string? SpecificationHash,
    string? DesiredStateHash,
    string? ObservedStateHash,
    string CurrentStep,
    OperationReconciliationStatus ReconciliationStatus,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? CancellationRequestedAt,
    string? TerminalErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<OperationAttemptView> Attempts,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ProvisioningOperationResource From(ProvisioningOperationView operation)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new($"/api/operations/{operation.Id}", "GET")
        };
        if (operation.DeploymentId is { } deploymentId)
        {
            links["deployment"] = new($"/api/event-deployments/{deploymentId}", "GET");
        }

        if (operation.ManagedEventInstanceId is { } managedEventInstanceId)
        {
            links["managed-event-instance"] = new(
                $"/api/managed-event-instances/{managedEventInstanceId}",
                "GET");
        }

        if (operation.ClientOnboardingOrderId is { } onboardingOrderId)
        {
            links["client-onboarding-order"] = new(
                $"/api/client-onboarding/{onboardingOrderId}",
                "GET");
        }

        if (ManagedInstanceLifecycleOperationPolicy.CanRequestCancellation(operation))
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Cancel,
                $"/api/operations/{operation.Id}/cancel",
                HttpMethods.Post,
                "provisioning_operation",
                resourceFacts: new CerbosResourceFacts(
                    operation.Id,
                    Status: operation.Status.ToString()));
        }

        return new(
            operation.Id,
            operation.DeploymentId,
            operation.ManagedEventInstanceId,
            operation.ClientOnboardingOrderId,
            operation.Kind,
            operation.Status,
            operation.DesiredStateVersion,
            operation.ApprovedRevision,
            operation.SpecificationHash,
            operation.DesiredStateHash,
            operation.ObservedStateHash,
            operation.CurrentStep,
            operation.ReconciliationStatus,
            operation.NextAttemptAt,
            operation.CancellationRequestedAt,
            operation.TerminalErrorCode,
            operation.CreatedAt,
            operation.UpdatedAt,
            operation.CompletedAt,
            operation.Attempts,
            links);
    }
}

// ABOUTME: Centralizes fail-closed cancellation and reconciliation gates for managed lifecycle operations.
// ABOUTME: Uses exact operation and incident evidence so command handling and HAL expose the same safety state.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.Application.Features.Operations;

public static class ManagedInstanceLifecycleOperationPolicy
{
    public const string ReconciliationRequiredErrorCode = "managed_lifecycle_reconciliation_required";

    public static bool IsLifecycle(ProvisioningOperationKind kind) =>
        kind is ProvisioningOperationKind.Restart or ProvisioningOperationKind.Redeploy;

    public static bool CanRequestCancellation(ProvisioningOperation operation) =>
        CanRequestCancellation(
            operation.Kind,
            operation.Status,
            operation.CurrentStep,
            operation.ReconciliationStatus,
            operation.CancellationRequestedAt,
            operation.Attempts.Count);

    public static bool CanRequestCancellation(ProvisioningOperationView operation) =>
        CanRequestCancellation(
            operation.Kind,
            operation.Status,
            operation.CurrentStep,
            operation.ReconciliationStatus,
            operation.CancellationRequestedAt,
            operation.Attempts.Count);

    private static bool CanRequestCancellation(
        ProvisioningOperationKind kind,
        ProvisioningOperationStatus status,
        string currentStep,
        OperationReconciliationStatus reconciliationStatus,
        DateTimeOffset? cancellationRequestedAt,
        int attemptCount)
    {
        if (!IsLifecycle(kind))
        {
            return status is ProvisioningOperationStatus.Pending or ProvisioningOperationStatus.Running
                && cancellationRequestedAt is null;
        }

        var initialStep = kind == ProvisioningOperationKind.Restart
            ? ProvisioningOperationSteps.RestartEventStack
            : ProvisioningOperationSteps.RedeployEventStack;
        return status == ProvisioningOperationStatus.Pending
            && string.Equals(currentStep, initialStep, StringComparison.Ordinal)
            && reconciliationStatus == OperationReconciliationStatus.NotStarted
            && cancellationRequestedAt is null
            && attemptCount == 0;
    }
}

public sealed record ManagedInstanceLifecycleGate(
    bool IsBlocked,
    string? EvidenceCode)
{
    public static ManagedInstanceLifecycleGate Allowed { get; } = new(false, null);

    public static ManagedInstanceLifecycleGate Blocked(string evidenceCode) =>
        new(true, evidenceCode);
}

public sealed class ManagedInstanceLifecycleSafetyEvaluator(
    IProvisioningOperationRepository operations,
    IIncidentRepository incidents)
{
    private static readonly string[] BlockingIncidentCodes =
    [
        OperationalIncidentReconciler.ProviderEffectAmbiguous,
        OperationalIncidentReconciler.ProviderDrift
    ];

    public async Task<ManagedInstanceLifecycleGate> EvaluateAsync(
        Guid partnerAccountId,
        Guid managedEventInstanceId,
        CancellationToken cancellationToken)
    {
        var latest = await operations.GetLatestManagedInstanceLifecycleAsync(
            managedEventInstanceId,
            cancellationToken);
        if (latest?.ReconciliationStatus == OperationReconciliationStatus.Drifted)
        {
            return ManagedInstanceLifecycleGate.Blocked("lifecycle-operation-drifted");
        }

        return await incidents.HasAnyUnresolvedAsync(
            partnerAccountId,
            managedEventInstanceId,
            BlockingIncidentCodes,
            cancellationToken)
                ? ManagedInstanceLifecycleGate.Blocked("provider-reconciliation-incident-open")
                : ManagedInstanceLifecycleGate.Allowed;
    }
}

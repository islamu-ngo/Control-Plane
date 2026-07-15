// ABOUTME: Captures one immutable provider reconciliation observation against desired deployment state.
// ABOUTME: Binds normalized hashes, ordered drift evidence, ownership, freshness, and observation bucket.

using System.Collections.ObjectModel;
using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Domain.Observability;

public sealed class ProviderReconciliationSnapshot
{
    public static readonly TimeSpan FreshnessWindow = TimeSpan.FromMinutes(2);

    private ProviderReconciliationSnapshot()
    {
        DesiredSpecificationHash = null!;
        DesiredPreviewHash = null!;
        DesiredStateHash = null!;
        ObservedStateHash = null!;
        MaterialHash = null!;
        DriftCodes = Array.AsReadOnly(Array.Empty<ProviderReconciliationDriftCode>());
    }

    private ProviderReconciliationSnapshot(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        Guid deploymentId,
        Guid infrastructureConnectionId,
        long desiredRevision,
        string desiredSpecificationHash,
        string desiredPreviewHash,
        string desiredStateHash,
        string observedStateHash,
        string materialHash,
        IEnumerable<ProviderReconciliationDriftCode> driftCodes,
        ProviderResourceOwnership serviceOwnership,
        DateTimeOffset observedAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        DeploymentId = DomainIdentity.RequireVersion7(deploymentId, nameof(deploymentId));
        InfrastructureConnectionId = DomainIdentity.RequireVersion7(
            infrastructureConnectionId,
            nameof(infrastructureConnectionId));
        if (desiredRevision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(desiredRevision));
        }

        if (!Enum.IsDefined(serviceOwnership))
        {
            throw new ArgumentOutOfRangeException(nameof(serviceOwnership));
        }

        DesiredRevision = desiredRevision;
        DesiredSpecificationHash = DomainGuard.Sha256(
            desiredSpecificationHash,
            nameof(desiredSpecificationHash));
        DesiredPreviewHash = DomainGuard.Sha256(desiredPreviewHash, nameof(desiredPreviewHash));
        DesiredStateHash = DomainGuard.Sha256(desiredStateHash, nameof(desiredStateHash));
        ObservedStateHash = DomainGuard.Sha256(observedStateHash, nameof(observedStateHash));
        MaterialHash = DomainGuard.Sha256(materialHash, nameof(materialHash));
        ArgumentNullException.ThrowIfNull(driftCodes);
        var normalizedDriftCodes = driftCodes.Distinct().Order().ToArray();
        if (normalizedDriftCodes.Any(code => !Enum.IsDefined(code)))
        {
            throw new ArgumentOutOfRangeException(nameof(driftCodes));
        }

        DriftCodes = Array.AsReadOnly(normalizedDriftCodes);
        ServiceOwnership = serviceOwnership;
        ObservedAt = UtcTime.Require(observedAt, nameof(observedAt));
        FreshUntil = ObservedAt.Add(FreshnessWindow);
        ObservationBucket = ObservedAt.UtcDateTime.Ticks / FreshnessWindow.Ticks;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Guid ManagedEventInstanceId { get; }
    public Guid DeploymentId { get; }
    public Guid InfrastructureConnectionId { get; }
    public long DesiredRevision { get; }
    public string DesiredSpecificationHash { get; }
    public string DesiredPreviewHash { get; }
    public string DesiredStateHash { get; }
    public string ObservedStateHash { get; }
    public string MaterialHash { get; }
    public ReadOnlyCollection<ProviderReconciliationDriftCode> DriftCodes { get; private set; }
    public ProviderResourceOwnership ServiceOwnership { get; }
    public DateTimeOffset ObservedAt { get; }
    public DateTimeOffset FreshUntil { get; }
    public long ObservationBucket { get; }
    public bool IsIndeterminate => DriftCodes.Any(ProviderReconciliationEvidenceCodes.IsIndeterminate);
    public bool IsDrifted => DriftCodes.Any(code => !ProviderReconciliationEvidenceCodes.IsIndeterminate(code));
    public bool MatchesDesiredState => !IsIndeterminate && !IsDrifted;

    public static ProviderReconciliationSnapshot Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        Guid deploymentId,
        Guid infrastructureConnectionId,
        long desiredRevision,
        string desiredSpecificationHash,
        string desiredPreviewHash,
        string desiredStateHash,
        string observedStateHash,
        string materialHash,
        IEnumerable<ProviderReconciliationDriftCode> driftCodes,
        ProviderResourceOwnership serviceOwnership,
        DateTimeOffset observedAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            managedEventInstanceId,
            deploymentId,
            infrastructureConnectionId,
            desiredRevision,
            desiredSpecificationHash,
            desiredPreviewHash,
            desiredStateHash,
            observedStateHash,
            materialHash,
            driftCodes,
            serviceOwnership,
            observedAt);

    public bool IsFreshAt(DateTimeOffset at)
    {
        UtcTime.RequireNotBefore(at, ObservedAt, nameof(at));
        return at <= FreshUntil;
    }
}

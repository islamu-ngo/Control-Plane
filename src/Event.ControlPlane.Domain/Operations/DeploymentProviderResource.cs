// ABOUTME: Records deployment-scoped provider identities and whether Control Plane created each resource.
// ABOUTME: Prevents reconciliation and compensation from mutating unknown or pre-existing infrastructure.

using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Domain.Operations;

public enum DeploymentProviderResourceKind
{
    Project,
    Environment,
    Service
}

public sealed class DeploymentProviderResource
{
    private DeploymentProviderResource()
    {
        LogicalKey = null!;
        ExternalReference = null!;
    }

    private DeploymentProviderResource(
        Guid id,
        Guid deploymentId,
        Guid infrastructureConnectionId,
        DeploymentProviderResourceKind kind,
        string logicalKey,
        string externalReference,
        ProviderResourceOwnership ownership,
        Guid? createdByOperationId,
        DateTimeOffset observedAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        DeploymentId = DomainIdentity.RequireVersion7(deploymentId, nameof(deploymentId));
        InfrastructureConnectionId = DomainIdentity.RequireVersion7(
            infrastructureConnectionId,
            nameof(infrastructureConnectionId));
        Kind = kind;
        LogicalKey = DomainGuard.Required(logicalKey, 200, nameof(logicalKey));
        ExternalReference = DomainGuard.Required(externalReference, 200, nameof(externalReference));
        Ownership = ownership;
        CreatedByOperationId = createdByOperationId is null
            ? null
            : DomainIdentity.RequireVersion7(createdByOperationId.Value, nameof(createdByOperationId));
        if (ownership == ProviderResourceOwnership.CreatedByControlPlane
            && CreatedByOperationId is null)
        {
            throw new ArgumentException(
                "A Control Plane-owned resource requires its creating operation.",
                nameof(createdByOperationId));
        }

        if (ownership == ProviderResourceOwnership.PreExisting
            && CreatedByOperationId is not null)
        {
            throw new ArgumentException(
                "A pre-existing resource cannot have a creating Control Plane operation.",
                nameof(createdByOperationId));
        }

        FirstObservedAt = UtcTime.Require(observedAt, nameof(observedAt));
        LastObservedAt = FirstObservedAt;
    }

    public Guid Id { get; }
    public Guid DeploymentId { get; }
    public Guid InfrastructureConnectionId { get; }
    public DeploymentProviderResourceKind Kind { get; }
    public string LogicalKey { get; }
    public string ExternalReference { get; private set; }
    public ProviderResourceOwnership Ownership { get; }
    public Guid? CreatedByOperationId { get; }
    public DateTimeOffset FirstObservedAt { get; }
    public DateTimeOffset LastObservedAt { get; private set; }
    public bool CanMutate => Ownership == ProviderResourceOwnership.CreatedByControlPlane;

    public static DeploymentProviderResource Create(
        Guid id,
        Guid deploymentId,
        Guid infrastructureConnectionId,
        DeploymentProviderResourceKind kind,
        string logicalKey,
        string externalReference,
        ProviderResourceOwnership ownership,
        Guid? createdByOperationId,
        DateTimeOffset observedAt) =>
        new(
            id,
            deploymentId,
            infrastructureConnectionId,
            kind,
            logicalKey,
            externalReference,
            ownership,
            createdByOperationId,
            observedAt);

    public void ConfirmObservation(
        Guid infrastructureConnectionId,
        string externalReference,
        DateTimeOffset observedAt)
    {
        var normalizedConnectionId = DomainIdentity.RequireVersion7(
            infrastructureConnectionId,
            nameof(infrastructureConnectionId));
        var normalizedReference = DomainGuard.Required(
            externalReference,
            200,
            nameof(externalReference));
        UtcTime.RequireNotBefore(observedAt, LastObservedAt, nameof(observedAt));
        if (InfrastructureConnectionId != normalizedConnectionId
            || !string.Equals(ExternalReference, normalizedReference, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("A provider resource identity cannot be rebound.");
        }

        LastObservedAt = observedAt;
    }
}

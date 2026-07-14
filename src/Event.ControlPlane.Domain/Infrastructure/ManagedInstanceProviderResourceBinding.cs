// ABOUTME: Binds managed Event instances to typed opaque provider resources with explicit ownership.
// ABOUTME: Keeps placement, runtime, and data roles observable without inferring identity from provider names.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Infrastructure;

public enum ProviderResourceOwnership
{
    PreExisting,
    CreatedByControlPlane
}

public enum ManagedInstanceProviderResourceKind
{
    Server,
    Project,
    Environment,
    Service,
    Database
}

public enum ManagedInstanceProviderResourceRole
{
    Placement,
    Runtime,
    Data
}

public sealed class ManagedInstanceProviderResourceBinding
{
    private ManagedInstanceProviderResourceBinding()
    {
        ExternalReference = null!;
    }

    private ManagedInstanceProviderResourceBinding(
        Guid id,
        Guid managedEventInstanceId,
        Guid infrastructureConnectionId,
        ManagedInstanceProviderResourceKind kind,
        ManagedInstanceProviderResourceRole role,
        string externalReference,
        ProviderResourceOwnership ownership,
        Guid? createdByOperationId,
        DateTimeOffset observedAt)
    {
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(role) || !Enum.IsDefined(ownership))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        EnsureCompatibleRole(kind, role);
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        InfrastructureConnectionId = DomainIdentity.RequireVersion7(
            infrastructureConnectionId,
            nameof(infrastructureConnectionId));
        Kind = kind;
        Role = role;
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
    public Guid ManagedEventInstanceId { get; }
    public Guid InfrastructureConnectionId { get; }
    public ManagedInstanceProviderResourceKind Kind { get; }
    public ManagedInstanceProviderResourceRole Role { get; }
    public string ExternalReference { get; }
    public ProviderResourceOwnership Ownership { get; }
    public Guid? CreatedByOperationId { get; }
    public DateTimeOffset FirstObservedAt { get; }
    public DateTimeOffset LastObservedAt { get; private set; }
    public bool CanMutate => Ownership == ProviderResourceOwnership.CreatedByControlPlane;

    public static ManagedInstanceProviderResourceBinding Create(
        Guid id,
        Guid managedEventInstanceId,
        Guid infrastructureConnectionId,
        ManagedInstanceProviderResourceKind kind,
        ManagedInstanceProviderResourceRole role,
        string externalReference,
        ProviderResourceOwnership ownership,
        Guid? createdByOperationId,
        DateTimeOffset observedAt) =>
        new(
            id,
            managedEventInstanceId,
            infrastructureConnectionId,
            kind,
            role,
            externalReference,
            ownership,
            createdByOperationId,
            observedAt);

    public void ConfirmObservation(
        Guid infrastructureConnectionId,
        string externalReference,
        DateTimeOffset observedAt)
    {
        var validatedConnectionId = DomainIdentity.RequireVersion7(
            infrastructureConnectionId,
            nameof(infrastructureConnectionId));
        var validatedReference = DomainGuard.Required(
            externalReference,
            200,
            nameof(externalReference));
        UtcTime.RequireNotBefore(observedAt, LastObservedAt, nameof(observedAt));
        if (InfrastructureConnectionId != validatedConnectionId
            || !string.Equals(ExternalReference, validatedReference, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("A provider resource identity cannot be rebound.");
        }

        LastObservedAt = observedAt;
    }

    private static void EnsureCompatibleRole(
        ManagedInstanceProviderResourceKind kind,
        ManagedInstanceProviderResourceRole role)
    {
        var compatible = kind switch
        {
            ManagedInstanceProviderResourceKind.Server
                or ManagedInstanceProviderResourceKind.Project
                or ManagedInstanceProviderResourceKind.Environment =>
                role == ManagedInstanceProviderResourceRole.Placement,
            ManagedInstanceProviderResourceKind.Service =>
                role == ManagedInstanceProviderResourceRole.Runtime,
            ManagedInstanceProviderResourceKind.Database =>
                role == ManagedInstanceProviderResourceRole.Data,
            _ => false
        };
        if (!compatible)
        {
            throw new ArgumentException("The provider resource kind and role are incompatible.", nameof(role));
        }
    }
}

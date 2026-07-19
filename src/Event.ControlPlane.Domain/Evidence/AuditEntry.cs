// ABOUTME: Defines append-only operational audit evidence with bounded redacted metadata.
// ABOUTME: Keeps actor, outcome, correlation, and immutable attribution in the Evidence domain.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Evidence;

public enum AuditActorKind
{
    HumanOperator,
    Machine,
    Service
}

public enum AuditOutcome
{
    Succeeded,
    Denied,
    Failed
}

public sealed class AuditEntry
{
    private AuditEntry(
        Guid id,
        AuditActorKind actorKind,
        string actorId,
        string action,
        string resourceType,
        string resourceId,
        AuditOutcome outcome,
        string correlationId,
        IReadOnlyDictionary<string, string>? metadata,
        DateTimeOffset occurredAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        ActorKind = actorKind;
        ActorId = DomainGuard.Required(actorId, 200, nameof(actorId));
        Action = DomainGuard.Required(action, 200, nameof(action));
        ResourceType = DomainGuard.Required(resourceType, 100, nameof(resourceType));
        ResourceId = DomainGuard.Required(resourceId, 200, nameof(resourceId));
        Outcome = outcome;
        CorrelationId = DomainGuard.Required(correlationId, 200, nameof(correlationId));
        Metadata = DomainGuard.Metadata(metadata, nameof(metadata));
        OccurredAt = UtcTime.Require(occurredAt, nameof(occurredAt));
    }

    public Guid Id { get; }
    public Guid? PartnerAccountId { get; private set; }
    public Guid? CustomerAccountId { get; private set; }
    public Guid? DeploymentId { get; private set; }
    public AuditActorKind ActorKind { get; }
    public string ActorId { get; }
    public string Action { get; }
    public string ResourceType { get; }
    public string ResourceId { get; }
    public AuditOutcome Outcome { get; }
    public string CorrelationId { get; }
    public IReadOnlyDictionary<string, string> Metadata { get; }
    public DateTimeOffset OccurredAt { get; }

    public static AuditEntry Create(
        Guid id,
        AuditActorKind actorKind,
        string actorId,
        string action,
        string resourceType,
        string resourceId,
        AuditOutcome outcome,
        string correlationId,
        IReadOnlyDictionary<string, string>? metadata,
        DateTimeOffset occurredAt) =>
        new(
            id,
            actorKind,
            actorId,
            action,
            resourceType,
            resourceId,
            outcome,
            correlationId,
            metadata,
            occurredAt);

    public void Attribute(Guid partnerAccountId, Guid? customerAccountId, Guid? deploymentId)
    {
        if (PartnerAccountId != Guid.Empty)
        {
            throw new InvalidOperationException("Audit attribution is immutable once assigned.");
        }

        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = customerAccountId is null
            ? null
            : DomainIdentity.RequireVersion7(customerAccountId.Value, nameof(customerAccountId));
        DeploymentId = deploymentId is null
            ? null
            : DomainIdentity.RequireVersion7(deploymentId.Value, nameof(deploymentId));
    }
}

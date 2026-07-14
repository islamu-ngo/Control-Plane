// ABOUTME: Defines append-only operational audit and commercial attribution evidence records.
// ABOUTME: Uses bounded redacted metadata and deliberately excludes pricing, invoices, tax, and payment logic.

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
    public Guid PartnerAccountId { get; private set; }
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

public sealed class CommercialAttributionEntry
{
    private CommercialAttributionEntry(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid? deploymentId,
        string factKey,
        string evidenceType,
        string attributionReference,
        string correlationId,
        IReadOnlyDictionary<string, string>? metadata,
        DateTimeOffset effectiveAt,
        DateTimeOffset recordedAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        DeploymentId = deploymentId is null
            ? null
            : DomainIdentity.RequireVersion7(deploymentId.Value, nameof(deploymentId));
        FactKey = DomainGuard.Required(factKey, 200, nameof(factKey));
        EvidenceType = DomainGuard.Required(evidenceType, 100, nameof(evidenceType));
        AttributionReference = DomainGuard.Required(
            attributionReference,
            200,
            nameof(attributionReference));
        CorrelationId = DomainGuard.Required(correlationId, 200, nameof(correlationId));
        Metadata = DomainGuard.Metadata(metadata, nameof(metadata));
        EffectiveAt = UtcTime.Require(effectiveAt, nameof(effectiveAt));
        RecordedAt = UtcTime.Require(recordedAt, nameof(recordedAt));
        if (RecordedAt < EffectiveAt)
        {
            throw new ArgumentOutOfRangeException(nameof(recordedAt));
        }
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Guid? DeploymentId { get; }
    public string FactKey { get; }
    public string EvidenceType { get; }
    public string AttributionReference { get; }
    public string CorrelationId { get; }
    public IReadOnlyDictionary<string, string> Metadata { get; }
    public DateTimeOffset EffectiveAt { get; }
    public DateTimeOffset RecordedAt { get; }

    public static CommercialAttributionEntry Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid? deploymentId,
        string factKey,
        string evidenceType,
        string attributionReference,
        string correlationId,
        IReadOnlyDictionary<string, string>? metadata,
        DateTimeOffset effectiveAt,
        DateTimeOffset recordedAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            deploymentId,
            factKey,
            evidenceType,
            attributionReference,
            correlationId,
            metadata,
            effectiveAt,
            recordedAt);
}

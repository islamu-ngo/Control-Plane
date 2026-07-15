// ABOUTME: Defines append-only commercial attribution evidence without billing or pricing logic.
// ABOUTME: Preserves bounded references, redacted metadata, and effective-versus-recorded time ordering.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Evidence;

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

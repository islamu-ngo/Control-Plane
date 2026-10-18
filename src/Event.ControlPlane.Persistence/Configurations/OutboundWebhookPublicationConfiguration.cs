// ABOUTME: Maps OutboundWebhookPublication through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class OutboundWebhookPublicationConfiguration
    : IEntityTypeConfiguration<OutboundWebhookPublication>
{
    internal const string CanonicalPayloadPropertyName = "CanonicalPayload";

    public void Configure(EntityTypeBuilder<OutboundWebhookPublication> builder)
    {
        builder.ConfigureRoot("outbound_webhook_publications");
        builder.Ignore(entity => entity.EventId);
        builder.Property(entity => entity.OwnerType).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.IdempotencyKey).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.EventType).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.SchemaVersion).IsRequired();
        builder.Property<byte[]?>(CanonicalPayloadPropertyName)
            .HasColumnName("canonical_payload")
            .HasColumnType("bytea")
            .HasMaxLength(OutboundWebhookPublication.MaximumPayloadLength);
        builder.Property(entity => entity.PayloadHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.PayloadLength).IsRequired();
        builder.Property(entity => entity.CorrelationId)
            .HasMaxLength(OutboundWebhookPublication.MaximumCorrelationIdLength)
            .IsRequired();
        builder.Property(entity => entity.TraceParent)
            .HasMaxLength(OutboundWebhookPublication.MaximumTraceParentLength);
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.ClaimOwner)
            .HasMaxLength(OutboundWebhookPublication.MaximumClaimOwnerLength);
        builder.Property(entity => entity.ProviderApplicationReference)
            .HasMaxLength(OutboundWebhookPublication.MaximumProviderReferenceLength);
        builder.Property(entity => entity.ProviderMessageReference)
            .HasMaxLength(OutboundWebhookPublication.MaximumProviderReferenceLength);
        builder.Property(entity => entity.FailureCode)
            .HasMaxLength(OutboundWebhookPublication.MaximumFailureCodeLength);
        builder.Property(entity => entity.ResolutionReason)
            .HasMaxLength(OutboundWebhookPublication.MaximumResolutionReasonLength);
        builder.Property(entity => entity.OccurredAt).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OperatorAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.ResolvedByOperatorAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_webhook_publications_resolved_operator");
        builder.HasIndex(entity => new { entity.OwnerType, entity.OwnerId, entity.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("ux_outbound_webhook_publications_owner_idempotency");
        builder.HasIndex(entity => new
        { entity.Status, entity.NextAttemptAt, entity.ClaimExpiresAt, entity.CreatedAt })
            .HasDatabaseName("ix_outbound_webhook_publications_due");
        builder.HasIndex(entity => new
        { entity.Status, entity.NextAttemptAt, entity.ReconcileUntil, entity.CreatedAt })
            .HasDatabaseName("ix_outbound_webhook_publications_reconcile");
        builder.HasIndex(entity => new { entity.PartnerAccountId, entity.Status, entity.CreatedAt });
        builder.HasIndex(entity => entity.ResolvedByOperatorAccountId)
            .HasDatabaseName("ix_webhook_publications_resolved_operator");
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_payload_integrity",
                $"payload_length > 0 AND payload_length <= {OutboundWebhookPublication.MaximumPayloadLength} "
                + "AND payload_hash ~ '^[0-9a-f]{64}$' "
                + "AND ((canonical_payload IS NOT NULL "
                + "AND payload_purged_at IS NULL "
                + "AND payload_length = octet_length(canonical_payload) "
                + "AND payload_hash = encode(sha256(canonical_payload), 'hex')) "
                + "OR (canonical_payload IS NULL AND payload_purged_at IS NOT NULL "
                + "AND ((status = 'Published' AND published_at IS NOT NULL) "
                + "OR (status = 'DeadLettered' AND resolved_at IS NOT NULL))))");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_attempt_count",
                "attempt_count >= 0");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_correlation",
                "correlation_id = btrim(correlation_id) AND length(correlation_id) BETWEEN 1 AND 200");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_trace_parent",
                "trace_parent IS NULL OR trace_parent ~ '^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$'");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_claim",
                "(status = 'Claimed') = (claim_owner IS NOT NULL AND claimed_at IS NOT NULL AND claim_expires_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_ambiguity",
                "status <> 'Ambiguous' OR (ambiguous_since_at IS NOT NULL AND reconcile_until IS NOT NULL "
                + "AND next_attempt_at IS NOT NULL AND provider_application_reference IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_terminal",
                "(status <> 'Published' OR (published_at IS NOT NULL AND provider_application_reference IS NOT NULL "
                + "AND provider_message_reference IS NOT NULL)) "
                + "AND (status <> 'DeadLettered' OR (dead_lettered_at IS NOT NULL AND failure_code IS NOT NULL))");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_resolution",
                "(resolved_at IS NULL AND resolved_by_operator_account_id IS NULL AND resolution_reason IS NULL) "
                + "OR (resolved_at IS NOT NULL AND resolved_by_operator_account_id IS NOT NULL "
                + "AND resolution_reason IS NOT NULL AND dead_lettered_at IS NOT NULL)");
        });
    }
}

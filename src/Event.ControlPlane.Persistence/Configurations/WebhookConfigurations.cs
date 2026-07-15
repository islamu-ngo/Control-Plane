// ABOUTME: Maps durable outbound webhook publications and opaque partner application identities.
// ABOUTME: Enforces canonical payload integrity, uniqueness, claims, reconciliation, and secret exclusion.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class PartnerWebhookApplicationConfiguration
    : IEntityTypeConfiguration<PartnerWebhookApplication>
{
    public void Configure(EntityTypeBuilder<PartnerWebhookApplication> builder)
    {
        builder.ConfigureRoot("partner_webhook_applications");
        builder.Property(entity => entity.ProviderApplicationReference)
            .HasMaxLength(PartnerWebhookApplication.MaximumProviderReferenceLength)
            .IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(entity => entity.PartnerAccountId)
            .IsUnique()
            .HasDatabaseName("ux_partner_webhook_applications_partner");
        builder.HasIndex(entity => entity.ProviderApplicationReference)
            .IsUnique()
            .HasDatabaseName("ux_partner_webhook_applications_provider_reference");
    }
}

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
        builder.Property<byte[]>(CanonicalPayloadPropertyName)
            .HasColumnName("canonical_payload")
            .HasColumnType("bytea")
            .HasMaxLength(OutboundWebhookPublication.MaximumPayloadLength)
            .IsRequired();
        builder.Property(entity => entity.PayloadHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.PayloadLength).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.ClaimOwner)
            .HasMaxLength(OutboundWebhookPublication.MaximumClaimOwnerLength);
        builder.Property(entity => entity.ProviderApplicationReference)
            .HasMaxLength(OutboundWebhookPublication.MaximumProviderReferenceLength);
        builder.Property(entity => entity.ProviderMessageReference)
            .HasMaxLength(OutboundWebhookPublication.MaximumProviderReferenceLength);
        builder.Property(entity => entity.FailureCode)
            .HasMaxLength(OutboundWebhookPublication.MaximumFailureCodeLength);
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
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_payload_integrity",
                $"payload_length > 0 AND payload_length <= {OutboundWebhookPublication.MaximumPayloadLength} "
                + "AND payload_hash ~ '^[0-9a-f]{64}$' "
                + "AND payload_length = octet_length(canonical_payload) "
                + "AND payload_hash = encode(sha256(canonical_payload), 'hex')");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_attempt_count",
                "attempt_count >= 0");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_claim",
                "(status = 'Claimed') = (claim_owner IS NOT NULL AND claimed_at IS NOT NULL AND claim_expires_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_ambiguity",
                "status <> 'Ambiguous' OR (ambiguous_since_at IS NOT NULL AND reconcile_until IS NOT NULL "
                + "AND next_attempt_at IS NOT NULL AND provider_application_reference IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_outbound_webhook_publications_terminal",
                "(status = 'Published') = (published_at IS NOT NULL AND provider_application_reference IS NOT NULL "
                + "AND provider_message_reference IS NOT NULL) "
                + "AND (status = 'DeadLettered') = (dead_lettered_at IS NOT NULL AND failure_code IS NOT NULL)");
        });
    }
}

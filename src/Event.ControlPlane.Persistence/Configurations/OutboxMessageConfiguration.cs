// ABOUTME: Maps OutboxMessage through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ConfigureRoot("outbox_messages");
        builder.Property(entity => entity.AggregateType).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.EventType).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Payload)
            .HasColumnType("jsonb")
            .HasMaxLength(OutboxMessage.MaximumPayloadLength);
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.MaxRetries).IsRequired();
        builder.Property(entity => entity.LastError).HasMaxLength(OutboxMessage.MaximumErrorLength);
        builder.Property(entity => entity.ClaimOwner).HasMaxLength(200);
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.HasIndex(entity => new
            { entity.Status, entity.NextRetryAt, entity.ClaimExpiresAt, entity.CreatedAt })
            .HasDatabaseName("ix_outbox_messages_worker_poll");
        builder.HasIndex(entity => new { entity.AggregateType, entity.AggregateId });
        builder.HasIndex(entity => new
        {
            entity.AggregateType,
            entity.AggregateId,
            entity.EventType,
            entity.CreatedAt
        }).HasDatabaseName("ix_outbox_messages_dedup");
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("ck_outbox_messages_retry_count", "retry_count >= 0");
            table.HasCheckConstraint(
                "ck_outbox_messages_max_retries",
                $"max_retries > 0 AND max_retries <= {OutboxMessage.MaximumRetryCount}");
            table.HasCheckConstraint(
                "ck_outbox_messages_retry_bound",
                "retry_count <= max_retries");
            table.HasCheckConstraint(
                "ck_outbox_messages_claim",
                "(status = 'Processing') = (claim_owner IS NOT NULL AND claim_expires_at IS NOT NULL)");
        });
    }
}

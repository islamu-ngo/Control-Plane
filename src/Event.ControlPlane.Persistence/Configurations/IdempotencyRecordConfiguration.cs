// ABOUTME: Maps IdempotencyRecord through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ConfigureRoot("idempotency_records");
        builder.Ignore(entity => entity.RequestHash);
        builder.Property<byte[]>("_requestHash")
            .HasColumnName("request_hash")
            .HasMaxLength(IdempotencyRecord.RequestHashLength)
            .IsFixedLength()
            .IsRequired();
        builder.Property(entity => entity.Route).HasMaxLength(500).IsRequired();
        builder.Property(entity => entity.ActorId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Key).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.Result).HasMaxLength(IdempotencyRecord.MaximumResultLength);
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.ExpiresAt).IsRequired();
        builder.HasIndex(entity => new { entity.Route, entity.ActorId, entity.Key }).IsUnique();
        builder.HasIndex(entity => entity.ExpiresAt);
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_idempotency_records_request_hash_length",
            $"octet_length(request_hash) = {IdempotencyRecord.RequestHashLength}"));
    }
}

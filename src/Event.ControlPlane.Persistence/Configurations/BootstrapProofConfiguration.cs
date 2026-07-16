// ABOUTME: Maps BootstrapProof through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class BootstrapProofConfiguration : IEntityTypeConfiguration<BootstrapProof>
{
    public void Configure(EntityTypeBuilder<BootstrapProof> builder)
    {
        builder.ToTable("bootstrap_proofs");
        builder.Ignore(entity => entity.ProofHash);
        builder.Property<byte[]>("_proofHash")
            .HasColumnName("proof_hash")
            .HasMaxLength(BootstrapProof.ProofHashLength)
            .IsRequired()
            .ValueGeneratedNever();
        builder.HasKey("_proofHash");
        builder.Property(entity => entity.Subject).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.ExpiresAt).IsRequired();
        builder.HasIndex(entity => new { entity.Subject, entity.ExpiresAt });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_bootstrap_proofs_hash_length",
                $"octet_length(proof_hash) = {BootstrapProof.ProofHashLength}");
            table.HasCheckConstraint(
                "ck_bootstrap_proofs_consumption",
                "consumed_at IS NULL OR consumed_at < expires_at");
        });
    }
}

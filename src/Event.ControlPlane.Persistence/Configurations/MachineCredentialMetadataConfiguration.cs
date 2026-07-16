// ABOUTME: Maps MachineCredentialMetadata through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Registration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class MachineCredentialMetadataConfiguration
    : IEntityTypeConfiguration<MachineCredentialMetadata>
{
    public void Configure(EntityTypeBuilder<MachineCredentialMetadata> builder)
    {
        builder.ConfigureRoot("machine_credential_metadata");
        builder.Property(entity => entity.Direction).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.KeyId).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.CredentialReference).HasMaxLength(500).IsRequired();
        builder.Property(entity => entity.Fingerprint).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Scopes).ConfigureStringSet().IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.Version).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.ExpiresAt).IsRequired();
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ManagedEventInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.ManagedEventInstanceId, entity.Direction }).IsUnique();
        builder.HasIndex(entity => entity.KeyId).IsUnique();
        builder.HasIndex(entity => new { entity.Status, entity.ExpiresAt });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("ck_machine_credential_metadata_key_id", "length(key_id) > 0");
            table.HasCheckConstraint("ck_machine_credential_metadata_version", "version > 0");
            table.HasCheckConstraint("ck_machine_credential_metadata_expiry", "expires_at > created_at");
        });
    }
}

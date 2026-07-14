// ABOUTME: Maps single-use registration challenges and directional machine credential metadata.
// ABOUTME: Persists hashes and opaque references only, with active uniqueness and bounded lifecycle constraints.

using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Registration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class RegistrationChallengeConfiguration : IEntityTypeConfiguration<RegistrationChallenge>
{
    public void Configure(EntityTypeBuilder<RegistrationChallenge> builder)
    {
        builder.ConfigureRoot("registration_challenges");
        builder.Ignore(entity => entity.ChallengeHash);
        builder.Property<byte[]>("_challengeHash")
            .HasColumnName("challenge_hash")
            .HasMaxLength(RegistrationChallenge.ChallengeHashLength)
            .IsFixedLength()
            .IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entity => entity.CleanupState)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(RegistrationChallengeCleanupState.NotRequired)
            .IsRequired();
        builder.Property(entity => entity.CleanupReason).HasConversion<string>().HasMaxLength(30);
        builder.Property(entity => entity.LastCleanupFailureCode).HasMaxLength(100);
        builder.Property(entity => entity.MaximumAllowedAttempts).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.ExpiresAt).IsRequired();
        builder.HasOne<EventDeployment>()
            .WithMany()
            .HasForeignKey(entity => entity.DeploymentId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ManagedEventInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => entity.ManagedEventInstanceId)
            .IsUnique()
            .HasFilter("status = 'Active'");
        builder.HasIndex(entity => entity.ExpiresAt);
        builder.HasIndex(entity => new { entity.CleanupState, entity.NextCleanupAttemptAt })
            .HasDatabaseName("ix_registration_challenges_cleanup_due");
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_registration_challenges_hash_length",
                $"octet_length(challenge_hash) = {RegistrationChallenge.ChallengeHashLength}");
            table.HasCheckConstraint(
                "ck_registration_challenges_attempts",
                $"maximum_allowed_attempts > 0 AND maximum_allowed_attempts <= {RegistrationChallenge.MaximumAttempts} "
                + "AND attempt_count >= 0 AND attempt_count <= maximum_allowed_attempts");
            table.HasCheckConstraint(
                "ck_registration_challenges_expiry",
                "expires_at > created_at");
            table.HasCheckConstraint(
                "ck_registration_challenges_consumption",
                "(status = 'Consumed') = (consumed_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_registration_challenges_cleanup",
                "(cleanup_state = 'NotRequired' AND cleanup_reason IS NULL "
                + "AND cleanup_requested_at IS NULL AND next_cleanup_attempt_at IS NULL "
                + "AND cleanup_completed_at IS NULL AND cleanup_attempt_count = 0 "
                + "AND last_cleanup_failure_code IS NULL) OR "
                + "(cleanup_state = 'Pending' AND cleanup_reason IS NOT NULL "
                + "AND cleanup_requested_at IS NOT NULL AND next_cleanup_attempt_at IS NOT NULL "
                + "AND cleanup_completed_at IS NULL AND cleanup_attempt_count >= 0) OR "
                + "(cleanup_state = 'Completed' AND cleanup_reason IS NOT NULL "
                + "AND cleanup_requested_at IS NOT NULL AND next_cleanup_attempt_at IS NULL "
                + "AND cleanup_completed_at IS NOT NULL AND cleanup_attempt_count >= 0 "
                + "AND last_cleanup_failure_code IS NULL)");
        });
    }
}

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

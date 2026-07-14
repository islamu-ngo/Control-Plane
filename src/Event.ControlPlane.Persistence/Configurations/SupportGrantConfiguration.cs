// ABOUTME: Maps bounded support grants to explicit partner, customer, and optional instance scope.
// ABOUTME: Constrains expiry and revocation evidence without introducing impersonation state.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class SupportGrantConfiguration : IEntityTypeConfiguration<SupportGrant>
{
    public void Configure(EntityTypeBuilder<SupportGrant> builder)
    {
        builder.ConfigureRoot("support_grants");
        builder.Property(entity => entity.ActorId).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.TicketReference).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Reason).HasMaxLength(1_000).IsRequired();
        builder.Property(entity => entity.AccessMode).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.ActionMask).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.RevokedByActorId).HasMaxLength(200);
        builder.Property(entity => entity.RevocationReason).HasMaxLength(1_000);
        builder.Property(entity => entity.StartsAt).IsRequired();
        builder.Property(entity => entity.ExpiresAt).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.RevokedAt);
        builder.Property(entity => entity.ExpiredAt);
        builder.HasOne<PartnerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.PartnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(entity => entity.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ManagedEventInstance>()
            .WithMany()
            .HasForeignKey(entity => entity.ManagedEventInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.CustomerAccountId, entity.Status, entity.ExpiresAt });
        builder.HasIndex(entity => new { entity.ManagedEventInstanceId, entity.Status, entity.ExpiresAt });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_support_grants_expiry",
                "starts_at >= created_at AND expires_at > starts_at "
                + "AND expires_at - starts_at <= INTERVAL '8 hours'");
            table.HasCheckConstraint(
                "ck_support_grants_terminal_state",
                "(status = 'Active' AND revoked_at IS NULL AND expired_at IS NULL) OR "
                + "(status = 'Revoked' AND revoked_at IS NOT NULL AND expired_at IS NULL "
                + "AND revoked_by_actor_id IS NOT NULL AND revocation_reason IS NOT NULL) OR "
                + "(status = 'Expired' AND expired_at IS NOT NULL AND revoked_at IS NULL "
                + "AND revoked_by_actor_id IS NULL AND revocation_reason IS NULL)");
            table.HasCheckConstraint(
                "ck_support_grants_actions",
                "action_mask BETWEEN 1 AND 7 "
                + "AND (access_mode = 'Reconcile' OR (action_mask & 4) = 0)");
        });
    }
}

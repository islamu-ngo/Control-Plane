// ABOUTME: Maps PartnerWebhookApplication through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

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

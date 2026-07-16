// ABOUTME: Maps OperatorAccount through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class OperatorAccountConfiguration : IEntityTypeConfiguration<OperatorAccount>
{
    public void Configure(EntityTypeBuilder<OperatorAccount> builder)
    {
        builder.ConfigureRoot("operator_accounts");
        builder.Property(entity => entity.KeycloakSubject).HasMaxLength(200).IsRequired();
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entity => entity.Revision).IsRequired();
        builder.Property(entity => entity.CreatedAt).IsRequired();
        builder.Property(entity => entity.UpdatedAt).IsRequired();
        builder.HasIndex(entity => entity.KeycloakSubject)
            .IsUnique()
            .HasDatabaseName("ux_operator_accounts_keycloak_subject");
        builder.HasMany(entity => entity.RoleAssignments)
            .WithOne()
            .HasForeignKey(assignment => assignment.OperatorAccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(entity => entity.RoleAssignments)
            .HasField("_roleAssignments")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("ck_operator_accounts_revision", "revision > 0");
            table.HasCheckConstraint(
                "ck_operator_accounts_status",
                "status IN ('Pending', 'Active', 'Disabled')");
        });
    }
}

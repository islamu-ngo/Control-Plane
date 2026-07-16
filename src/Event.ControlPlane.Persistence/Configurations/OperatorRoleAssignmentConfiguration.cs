// ABOUTME: Maps OperatorRoleAssignment through its focused Control Plane EF Core configuration.
// ABOUTME: Preserves the existing PostgreSQL table, constraints, indexes, and relationships.

using Event.ControlPlane.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Event.ControlPlane.Persistence.Configurations;

public sealed class OperatorRoleAssignmentConfiguration : IEntityTypeConfiguration<OperatorRoleAssignment>
{
    public void Configure(EntityTypeBuilder<OperatorRoleAssignment> builder)
    {
        builder.ToTable("operator_role_assignments");
        builder.HasKey(entity => new { entity.OperatorAccountId, entity.Role });
        builder.Property(entity => entity.OperatorAccountId).ValueGeneratedNever();
        builder.Property(entity => entity.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(entity => entity.AssignedAt).IsRequired();
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_operator_role_assignments_role",
            "role IN ('Owner', 'Administrator', 'OperationsEngineer', 'SupportEngineer', 'Auditor')"));
    }
}

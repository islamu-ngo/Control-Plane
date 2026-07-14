// ABOUTME: Allows durable operations to target exactly one deployment or adopted managed Event instance.
// ABOUTME: Adds restrictive ownership and active-operation constraints without fabricating deployment identities.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    public partial class TargetManagedInstanceOperations : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "deployment_id",
                table: "provisioning_operations",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "managed_event_instance_id",
                table: "provisioning_operations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_provisioning_operations_managed_event_instance_id_kind",
                table: "provisioning_operations",
                columns: new[] { "managed_event_instance_id", "kind" },
                unique: true,
                filter: "managed_event_instance_id IS NOT NULL AND status IN ('Pending', 'Running')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_provisioning_operations_target",
                table: "provisioning_operations",
                sql: "(deployment_id IS NOT NULL) <> (managed_event_instance_id IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "fk_provisioning_operations_managed_event_instances_managed_eve",
                table: "provisioning_operations",
                column: "managed_event_instance_id",
                principalTable: "managed_event_instances",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_provisioning_operations_managed_event_instances_managed_eve",
                table: "provisioning_operations");

            migrationBuilder.DropIndex(
                name: "ix_provisioning_operations_managed_event_instance_id_kind",
                table: "provisioning_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_provisioning_operations_target",
                table: "provisioning_operations");

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM provisioning_operations
                        WHERE managed_event_instance_id IS NOT NULL) THEN
                        RAISE EXCEPTION 'Cannot downgrade without discarding managed-instance operation targets.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "managed_event_instance_id",
                table: "provisioning_operations");

            migrationBuilder.AlterColumn<Guid>(
                name: "deployment_id",
                table: "provisioning_operations",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}

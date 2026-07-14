// ABOUTME: Serializes active managed-instance lifecycle operations across restart and redeploy kinds.
// ABOUTME: Replaces the per-kind uniqueness index without rewriting or discarding operation rows.

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    public partial class SerializeManagedInstanceLifecycleOperations : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT managed_event_instance_id
                        FROM provisioning_operations
                        WHERE managed_event_instance_id IS NOT NULL
                          AND status IN ('Pending', 'Running')
                        GROUP BY managed_event_instance_id
                        HAVING COUNT(*) > 1) THEN
                        RAISE EXCEPTION 'Cannot serialize managed-instance lifecycle operations while multiple active rows exist.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "ix_provisioning_operations_managed_event_instance_id_kind",
                table: "provisioning_operations");

            migrationBuilder.CreateIndex(
                name: "ix_provisioning_operations_managed_event_instance_id",
                table: "provisioning_operations",
                column: "managed_event_instance_id",
                unique: true,
                filter: "managed_event_instance_id IS NOT NULL AND status IN ('Pending', 'Running')");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_provisioning_operations_managed_event_instance_id",
                table: "provisioning_operations");

            migrationBuilder.CreateIndex(
                name: "ix_provisioning_operations_managed_event_instance_id_kind",
                table: "provisioning_operations",
                columns: new[] { "managed_event_instance_id", "kind" },
                unique: true,
                filter: "managed_event_instance_id IS NOT NULL AND status IN ('Pending', 'Running')");
        }
    }
}

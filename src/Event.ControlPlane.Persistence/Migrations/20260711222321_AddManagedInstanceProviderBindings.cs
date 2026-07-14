// ABOUTME: Adds typed managed-instance bindings to opaque provider resource identities.
// ABOUTME: Persists resource roles, ownership provenance, and observation freshness without name inference.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    public partial class AddManagedInstanceProviderBindings : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "managed_instance_provider_resource_bindings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    managed_event_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    infrastructure_connection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    external_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ownership = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_by_operation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    first_observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_managed_instance_provider_resource_bindings", x => x.id);
                    table.CheckConstraint("ck_managed_instance_provider_bindings_freshness", "last_observed_at >= first_observed_at");
                    table.CheckConstraint("ck_managed_instance_provider_bindings_ownership", "(ownership = 'PreExisting' AND created_by_operation_id IS NULL) OR (ownership = 'CreatedByControlPlane' AND created_by_operation_id IS NOT NULL)");
                    table.CheckConstraint("ck_managed_instance_provider_bindings_role", "(kind IN ('Server', 'Project', 'Environment') AND role = 'Placement') OR (kind = 'Service' AND role = 'Runtime') OR (kind = 'Database' AND role = 'Data')");
                    table.ForeignKey(
                        name: "fk_managed_instance_provider_resource_bindings_infrastructure_",
                        column: x => x.infrastructure_connection_id,
                        principalTable: "infrastructure_connections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_managed_instance_provider_resource_bindings_managed_event_i",
                        column: x => x.managed_event_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_managed_instance_provider_resource_bindings_provisioning_op",
                        column: x => x.created_by_operation_id,
                        principalTable: "provisioning_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_managed_instance_provider_resource_bindings_created_by_oper",
                table: "managed_instance_provider_resource_bindings",
                column: "created_by_operation_id");

            migrationBuilder.CreateIndex(
                name: "ix_managed_instance_provider_resource_bindings_infrastructure_",
                table: "managed_instance_provider_resource_bindings",
                columns: new[] { "infrastructure_connection_id", "kind", "external_reference" });

            migrationBuilder.CreateIndex(
                name: "ix_managed_instance_provider_resource_bindings_managed_event_i",
                table: "managed_instance_provider_resource_bindings",
                columns: new[] { "managed_event_instance_id", "kind", "role" },
                unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "managed_instance_provider_resource_bindings");
        }
    }
}

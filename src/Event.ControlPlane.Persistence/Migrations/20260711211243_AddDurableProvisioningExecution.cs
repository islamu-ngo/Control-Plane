using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDurableProvisioningExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "approved_revision",
                table: "provisioning_operations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cancellation_requested_at",
                table: "provisioning_operations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "completed_at",
                table: "provisioning_operations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "correlation_id",
                table: "provisioning_operations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "current_step",
                table: "provisioning_operations",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "initialize");

            migrationBuilder.AddColumn<string>(
                name: "desired_state_hash",
                table: "provisioning_operations",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "heartbeat_at",
                table: "provisioning_operations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "idempotency_record_id",
                table: "provisioning_operations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "next_attempt_at",
                table: "provisioning_operations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observed_state_hash",
                table: "provisioning_operations",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "operation_schema_version",
                table: "provisioning_operations",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "reconciliation_status",
                table: "provisioning_operations",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NotStarted");

            migrationBuilder.AddColumn<string>(
                name: "specification_hash",
                table: "provisioning_operations",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "deployment_provider_resources",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    infrastructure_connection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    logical_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    external_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ownership = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_by_operation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    first_observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deployment_provider_resources", x => x.id);
                    table.ForeignKey(
                        name: "fk_deployment_provider_resources_event_deployments_deployment_",
                        column: x => x.deployment_id,
                        principalTable: "event_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deployment_provider_resources_infrastructure_connections_in",
                        column: x => x.infrastructure_connection_id,
                        principalTable: "infrastructure_connections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deployment_provider_resources_provisioning_operations_creat",
                        column: x => x.created_by_operation_id,
                        principalTable: "provisioning_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_provisioning_operations_deployment_id_kind_approved_revisio",
                table: "provisioning_operations",
                columns: new[] { "deployment_id", "kind", "approved_revision", "desired_state_hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_provisioning_operations_idempotency_record_id",
                table: "provisioning_operations",
                column: "idempotency_record_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_provisioning_operations_status_next_attempt_at_lease_expire",
                table: "provisioning_operations",
                columns: new[] { "status", "next_attempt_at", "lease_expires_at" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_provisioning_operations_schema_version",
                table: "provisioning_operations",
                sql: "operation_schema_version > 0");

            migrationBuilder.CreateIndex(
                name: "ix_deployment_provider_resources_created_by_operation_id",
                table: "deployment_provider_resources",
                column: "created_by_operation_id");

            migrationBuilder.CreateIndex(
                name: "ix_deployment_provider_resources_deployment_id_kind_logical_key",
                table: "deployment_provider_resources",
                columns: new[] { "deployment_id", "kind", "logical_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_deployment_provider_resources_infrastructure_connection_id_",
                table: "deployment_provider_resources",
                columns: new[] { "infrastructure_connection_id", "kind", "external_reference" });

            migrationBuilder.AddForeignKey(
                name: "fk_provisioning_operations_idempotency_records_idempotency_rec",
                table: "provisioning_operations",
                column: "idempotency_record_id",
                principalTable: "idempotency_records",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_provisioning_operations_idempotency_records_idempotency_rec",
                table: "provisioning_operations");

            migrationBuilder.DropTable(
                name: "deployment_provider_resources");

            migrationBuilder.DropIndex(
                name: "ix_provisioning_operations_deployment_id_kind_approved_revisio",
                table: "provisioning_operations");

            migrationBuilder.DropIndex(
                name: "ix_provisioning_operations_idempotency_record_id",
                table: "provisioning_operations");

            migrationBuilder.DropIndex(
                name: "ix_provisioning_operations_status_next_attempt_at_lease_expire",
                table: "provisioning_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_provisioning_operations_schema_version",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "approved_revision",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "cancellation_requested_at",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "completed_at",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "correlation_id",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "current_step",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "desired_state_hash",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "heartbeat_at",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "idempotency_record_id",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "next_attempt_at",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "observed_state_hash",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "operation_schema_version",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "reconciliation_status",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "specification_hash",
                table: "provisioning_operations");
        }
    }
}

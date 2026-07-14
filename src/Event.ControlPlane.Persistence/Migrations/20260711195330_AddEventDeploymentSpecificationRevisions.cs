using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEventDeploymentSpecificationRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM event_deployments) THEN
                        RAISE EXCEPTION 'Classify legacy Event deployment rows before applying the versioned specification migration.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "desired_environment_name",
                table: "event_deployments");

            migrationBuilder.RenameColumn(
                name: "desired_mode",
                table: "event_deployments",
                newName: "desired_storage_mode");

            migrationBuilder.RenameColumn(
                name: "desired_base_domain",
                table: "event_deployments",
                newName: "desired_tenant_hostname");

            migrationBuilder.AddColumn<string>(
                name: "desired_admin_hostname",
                table: "event_deployments",
                type: "character varying(253)",
                maxLength: 253,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_backup_profile",
                table: "event_deployments",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "desired_database_secret_ref",
                table: "event_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "desired_email_mode",
                table: "event_deployments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "desired_existing_project_uuid",
                table: "event_deployments",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_keycloak_admin_secret_ref",
                table: "event_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_keycloak_client_secret_ref",
                table: "event_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "desired_keycloak_database_secret_ref",
                table: "event_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_keycloak_endpoint",
                table: "event_deployments",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_keycloak_mode",
                table: "event_deployments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "desired_keycloak_realm",
                table: "event_deployments",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_object_storage_secret_ref",
                table: "event_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_public_base_uri",
                table: "event_deployments",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "desired_redis_secret_ref",
                table: "event_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_release_channel",
                table: "event_deployments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "desired_resource_profile",
                table: "event_deployments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false);

            migrationBuilder.AddColumn<int>(
                name: "desired_schema_version",
                table: "event_deployments",
                type: "integer",
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "desired_setup_secret_ref",
                table: "event_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "desired_smtp_host",
                table: "event_deployments",
                type: "character varying(253)",
                maxLength: 253,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "desired_smtp_port",
                table: "event_deployments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_smtp_secret_ref",
                table: "event_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_storage_endpoint",
                table: "event_deployments",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desired_target_server_uuid",
                table: "event_deployments",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "desired_topology",
                table: "event_deployments",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false);

            migrationBuilder.CreateTable(
                name: "event_deployment_revisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    specification_json = table.Column<string>(type: "jsonb", nullable: false),
                    specification_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    preview_json = table.Column<string>(type: "jsonb", nullable: false),
                    preview_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    has_blocked_steps = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_event_deployment_revisions", x => x.id);
                    table.CheckConstraint("ck_event_deployment_revisions_revision", "revision > 0");
                    table.ForeignKey(
                        name: "fk_event_deployment_revisions_event_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalTable: "event_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_event_deployment_revisions_deployment_id_revision",
                table: "event_deployment_revisions",
                columns: new[] { "deployment_id", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_event_deployment_revisions_deployment_id_status",
                table: "event_deployment_revisions",
                columns: new[] { "deployment_id", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM event_deployments)
                        OR EXISTS (SELECT 1 FROM event_deployment_revisions) THEN
                        RAISE EXCEPTION 'Export versioned Event deployment rows before reverting this migration.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "event_deployment_revisions");

            migrationBuilder.DropColumn(
                name: "desired_admin_hostname",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_backup_profile",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_database_secret_ref",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_email_mode",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_existing_project_uuid",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_keycloak_admin_secret_ref",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_keycloak_client_secret_ref",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_keycloak_database_secret_ref",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_keycloak_endpoint",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_keycloak_mode",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_keycloak_realm",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_object_storage_secret_ref",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_public_base_uri",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_redis_secret_ref",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_release_channel",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_resource_profile",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_schema_version",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_setup_secret_ref",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_smtp_host",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_smtp_port",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_smtp_secret_ref",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_storage_endpoint",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_target_server_uuid",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_topology",
                table: "event_deployments");

            migrationBuilder.RenameColumn(
                name: "desired_storage_mode",
                table: "event_deployments",
                newName: "desired_mode");

            migrationBuilder.RenameColumn(
                name: "desired_tenant_hostname",
                table: "event_deployments",
                newName: "desired_base_domain");

            migrationBuilder.AddColumn<string>(
                name: "desired_environment_name",
                table: "event_deployments",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false);
        }
    }
}

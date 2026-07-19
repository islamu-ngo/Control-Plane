using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCredentialFileIntents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "partner_account_id",
                table: "audit_entries",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<string>(
                name: "credential_reference",
                table: "infrastructure_connections",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500);

            migrationBuilder.AddColumn<string>(
                name: "deployment_secret_credential_reference",
                table: "control_plane_initialization",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "deployment-bootstrap:0198683f3d4070008000000000000001");

            migrationBuilder.CreateTable(
                name: "credential_file_intents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    purpose = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    credential_reference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    claim_owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    claimed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    claim_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_failure_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_credential_file_intents", x => x.id);
                    table.CheckConstraint("ck_credential_file_intents_attempt_count", "attempt_count >= 0");
                    table.CheckConstraint("ck_credential_file_intents_claim", "(status = 'Claimed') = (claim_owner IS NOT NULL AND claimed_at IS NOT NULL AND claim_expires_at IS NOT NULL)");
                    table.CheckConstraint("ck_credential_file_intents_due", "due_at >= created_at");
                    table.CheckConstraint("ck_credential_file_intents_reference", "(kind = 'Connector' AND credential_reference ~ '^connector:[0-9a-f]{32}$') OR (kind = 'Machine' AND credential_reference ~ '^machine:[0-9a-f]{32}$') OR (kind = 'DeploymentBootstrap' AND credential_reference ~ '^deployment-bootstrap:[0-9a-f]{32}$')");
                    table.CheckConstraint("ck_credential_file_intents_state", "status IN ('Pending', 'Claimed') AND purpose IN ('Staged', 'Delete') AND (purpose <> 'Staged' OR status = 'Pending')");
                });

            migrationBuilder.UpdateData(
                table: "control_plane_initialization",
                keyColumn: "id",
                keyValue: 1,
                column: "deployment_secret_credential_reference",
                value: "deployment-bootstrap:0198683f3d4070008000000000000001");

            migrationBuilder.AddCheckConstraint(
                name: "ck_control_plane_initialization_deployment_secret_reference",
                table: "control_plane_initialization",
                sql: "deployment_secret_credential_reference ~ '^deployment-bootstrap:[0-9a-f]{32}$'");

            migrationBuilder.CreateIndex(
                name: "ix_credential_file_intents_due",
                table: "credential_file_intents",
                columns: new[] { "status", "due_at", "claim_expires_at", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_credential_file_intents_kind_reference",
                table: "credential_file_intents",
                columns: new[] { "kind", "credential_reference" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DO $$ BEGIN "
                + "IF EXISTS (SELECT 1 FROM audit_entries WHERE partner_account_id IS NULL) THEN "
                + "RAISE EXCEPTION 'AddCredentialFileIntents downgrade would discard pre-partner audit evidence.'; "
                + "END IF; END $$;");

            migrationBuilder.DropTable(
                name: "credential_file_intents");

            migrationBuilder.DropCheckConstraint(
                name: "ck_control_plane_initialization_deployment_secret_reference",
                table: "control_plane_initialization");

            migrationBuilder.DropColumn(
                name: "deployment_secret_credential_reference",
                table: "control_plane_initialization");

            migrationBuilder.Sql(
                "UPDATE infrastructure_connections "
                + "SET credential_reference = 'revoked:' || replace(id::text, '-', '') "
                + "WHERE credential_reference IS NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "credential_reference",
                table: "infrastructure_connections",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "partner_account_id",
                table: "audit_entries",
                type: "uuid",
                nullable: false,
                defaultValue: Guid.Empty,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}

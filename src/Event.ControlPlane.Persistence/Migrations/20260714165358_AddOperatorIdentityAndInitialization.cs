// ABOUTME: Adds private operator identity, typed role assignments, and singleton initialization state.
// ABOUTME: Enforces unique subjects, closed role/status catalogs, concurrency, and permanent closure coherence.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOperatorIdentityAndInitialization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "operator_accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    keycloak_subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_operator_accounts", x => x.id);
                    table.CheckConstraint("ck_operator_accounts_revision", "revision > 0");
                    table.CheckConstraint("ck_operator_accounts_status", "status IN ('Pending', 'Active', 'Disabled')");
                });

            migrationBuilder.CreateTable(
                name: "control_plane_initialization",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    is_closed = table.Column<bool>(type: "boolean", nullable: false),
                    closed_by_operator_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_control_plane_initialization", x => x.id);
                    table.CheckConstraint("ck_control_plane_initialization_closed_state", "(is_closed AND closed_at IS NOT NULL AND closed_by_operator_account_id IS NOT NULL) OR (NOT is_closed AND closed_at IS NULL AND closed_by_operator_account_id IS NULL)");
                    table.CheckConstraint("ck_control_plane_initialization_revision", "revision > 0");
                    table.CheckConstraint("ck_control_plane_initialization_singleton", "id = 1");
                    table.ForeignKey(
                        name: "fk_control_plane_initialization_operator_accounts_closed_by_op",
                        column: x => x.closed_by_operator_account_id,
                        principalTable: "operator_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "operator_role_assignments",
                columns: table => new
                {
                    operator_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_operator_role_assignments", x => new { x.operator_account_id, x.role });
                    table.CheckConstraint("ck_operator_role_assignments_role", "role IN ('Owner', 'Administrator', 'OperationsEngineer', 'SupportEngineer', 'Auditor')");
                    table.ForeignKey(
                        name: "fk_operator_role_assignments_operator_accounts_operator_accoun",
                        column: x => x.operator_account_id,
                        principalTable: "operator_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "control_plane_initialization",
                columns: new[] { "id", "closed_at", "closed_by_operator_account_id", "created_at", "is_closed", "revision", "updated_at" },
                values: new object[] { 1, null, null, new DateTimeOffset(new DateTime(2026, 7, 14, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), false, 1L, new DateTimeOffset(new DateTime(2026, 7, 14, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });

            migrationBuilder.CreateIndex(
                name: "ix_control_plane_initialization_closed_by_operator_account_id",
                table: "control_plane_initialization",
                column: "closed_by_operator_account_id");

            migrationBuilder.CreateIndex(
                name: "ux_operator_accounts_keycloak_subject",
                table: "operator_accounts",
                column: "keycloak_subject",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "control_plane_initialization");

            migrationBuilder.DropTable(
                name: "operator_role_assignments");

            migrationBuilder.DropTable(
                name: "operator_accounts");
        }
    }
}

// ABOUTME: Activates partner-scoped deduplicated incidents for managed-instance operational evidence.
// ABOUTME: Refuses lossy activation or downgrade instead of inventing incident ownership and identity.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ActivateOperationalIncidents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $migration$
                BEGIN
                    IF EXISTS (SELECT 1 FROM incidents) THEN
                        RAISE EXCEPTION USING
                            ERRCODE = 'P0001',
                            MESSAGE = 'ActivateOperationalIncidents cannot infer partner scope and stable codes for legacy incidents.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "managed_event_instance_id",
                table: "incidents",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "deployment_id",
                table: "incidents",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "incidents",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false);

            migrationBuilder.AddColumn<Guid>(
                name: "partner_account_id",
                table: "incidents",
                type: "uuid",
                nullable: false);

            migrationBuilder.CreateIndex(
                name: "ix_incidents_unresolved_scope",
                table: "incidents",
                columns: new[] { "partner_account_id", "managed_event_instance_id", "code" },
                unique: true,
                filter: "status IN ('Open', 'Acknowledged')");

            migrationBuilder.AddForeignKey(
                name: "fk_incidents_partner_accounts_partner_account_id",
                table: "incidents",
                column: "partner_account_id",
                principalTable: "partner_accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $migration$
                BEGIN
                    IF EXISTS (SELECT 1 FROM incidents) THEN
                        RAISE EXCEPTION USING
                            ERRCODE = 'P0001',
                            MESSAGE = 'ActivateOperationalIncidents downgrade would discard scoped operational incident evidence.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_incidents_partner_accounts_partner_account_id",
                table: "incidents");

            migrationBuilder.DropIndex(
                name: "ix_incidents_unresolved_scope",
                table: "incidents");

            migrationBuilder.DropColumn(
                name: "code",
                table: "incidents");

            migrationBuilder.DropColumn(
                name: "partner_account_id",
                table: "incidents");

            migrationBuilder.AlterColumn<Guid>(
                name: "managed_event_instance_id",
                table: "incidents",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "deployment_id",
                table: "incidents",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}

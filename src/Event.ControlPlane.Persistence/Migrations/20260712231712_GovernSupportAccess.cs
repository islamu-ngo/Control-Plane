// ABOUTME: Activates exact instance-scoped, action-bounded, expiring support grants.
// ABOUTME: Refuses upgrade or downgrade when existing grant rows would require guessed or lost authority.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GovernSupportAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $migration$
                BEGIN
                    IF EXISTS (SELECT 1 FROM support_grants LIMIT 1) THEN
                        RAISE EXCEPTION USING
                            ERRCODE = 'P0001',
                            MESSAGE = 'GovernSupportAccess refuses to infer exact instance scope or action authority for existing support grants.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_support_grants_expiry",
                table: "support_grants");

            migrationBuilder.DropCheckConstraint(
                name: "ck_support_grants_revocation",
                table: "support_grants");

            migrationBuilder.AlterColumn<Guid>(
                name: "managed_event_instance_id",
                table: "support_grants",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddColumn<int>(
                name: "action_mask",
                table: "support_grants",
                type: "integer",
                nullable: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "expired_at",
                table: "support_grants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_support_grants_actions",
                table: "support_grants",
                sql: "action_mask BETWEEN 1 AND 7 AND (access_mode = 'Reconcile' OR (action_mask & 4) = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_support_grants_expiry",
                table: "support_grants",
                sql: "starts_at >= created_at AND expires_at > starts_at AND expires_at - starts_at <= INTERVAL '8 hours'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_support_grants_terminal_state",
                table: "support_grants",
                sql: "(status = 'Active' AND revoked_at IS NULL AND expired_at IS NULL) OR (status = 'Revoked' AND revoked_at IS NOT NULL AND expired_at IS NULL AND revoked_by_actor_id IS NOT NULL AND revocation_reason IS NOT NULL) OR (status = 'Expired' AND expired_at IS NOT NULL AND revoked_at IS NULL AND revoked_by_actor_id IS NULL AND revocation_reason IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $migration$
                BEGIN
                    IF EXISTS (SELECT 1 FROM support_grants LIMIT 1) THEN
                        RAISE EXCEPTION USING
                            ERRCODE = 'P0001',
                            MESSAGE = 'GovernSupportAccess downgrade refuses to discard governed support scope, actions, or expiry evidence.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_support_grants_actions",
                table: "support_grants");

            migrationBuilder.DropCheckConstraint(
                name: "ck_support_grants_expiry",
                table: "support_grants");

            migrationBuilder.DropCheckConstraint(
                name: "ck_support_grants_terminal_state",
                table: "support_grants");

            migrationBuilder.DropColumn(
                name: "action_mask",
                table: "support_grants");

            migrationBuilder.DropColumn(
                name: "expired_at",
                table: "support_grants");

            migrationBuilder.AlterColumn<Guid>(
                name: "managed_event_instance_id",
                table: "support_grants",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddCheckConstraint(
                name: "ck_support_grants_expiry",
                table: "support_grants",
                sql: "starts_at >= created_at AND expires_at > starts_at");

            migrationBuilder.AddCheckConstraint(
                name: "ck_support_grants_revocation",
                table: "support_grants",
                sql: "(status = 'Revoked') = (revoked_at IS NOT NULL AND revoked_by_actor_id IS NOT NULL AND revocation_reason IS NOT NULL)");
        }
    }
}

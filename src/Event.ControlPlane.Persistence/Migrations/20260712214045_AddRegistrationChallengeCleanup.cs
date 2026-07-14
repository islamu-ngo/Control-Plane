// ABOUTME: Adds durable retry and completion evidence for challenge-ID bootstrap ciphertext cleanup.
// ABOUTME: Refuses downgrade whenever cleanup lifecycle evidence would be discarded.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRegistrationChallengeCleanup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "cleanup_attempt_count",
                table: "registration_challenges",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cleanup_completed_at",
                table: "registration_challenges",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cleanup_reason",
                table: "registration_challenges",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cleanup_requested_at",
                table: "registration_challenges",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cleanup_state",
                table: "registration_challenges",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NotRequired");

            migrationBuilder.AddColumn<string>(
                name: "last_cleanup_failure_code",
                table: "registration_challenges",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "next_cleanup_attempt_at",
                table: "registration_challenges",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_registration_challenges_cleanup_due",
                table: "registration_challenges",
                columns: new[] { "cleanup_state", "next_cleanup_attempt_at" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_registration_challenges_cleanup",
                table: "registration_challenges",
                sql: "(cleanup_state = 'NotRequired' AND cleanup_reason IS NULL AND cleanup_requested_at IS NULL AND next_cleanup_attempt_at IS NULL AND cleanup_completed_at IS NULL AND cleanup_attempt_count = 0 AND last_cleanup_failure_code IS NULL) OR (cleanup_state = 'Pending' AND cleanup_reason IS NOT NULL AND cleanup_requested_at IS NOT NULL AND next_cleanup_attempt_at IS NOT NULL AND cleanup_completed_at IS NULL AND cleanup_attempt_count >= 0) OR (cleanup_state = 'Completed' AND cleanup_reason IS NOT NULL AND cleanup_requested_at IS NOT NULL AND next_cleanup_attempt_at IS NULL AND cleanup_completed_at IS NOT NULL AND cleanup_attempt_count >= 0 AND last_cleanup_failure_code IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $migration$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM registration_challenges
                        WHERE cleanup_state IS DISTINCT FROM 'NotRequired'
                            OR cleanup_reason IS NOT NULL
                            OR cleanup_requested_at IS NOT NULL
                            OR next_cleanup_attempt_at IS NOT NULL
                            OR cleanup_completed_at IS NOT NULL
                            OR last_cleanup_failure_code IS NOT NULL
                            OR cleanup_attempt_count IS DISTINCT FROM 0) THEN
                        RAISE EXCEPTION USING
                            ERRCODE = 'P0001',
                            MESSAGE = 'AddRegistrationChallengeCleanup downgrade would discard registration bootstrap cleanup evidence.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropIndex(
                name: "ix_registration_challenges_cleanup_due",
                table: "registration_challenges");

            migrationBuilder.DropCheckConstraint(
                name: "ck_registration_challenges_cleanup",
                table: "registration_challenges");

            migrationBuilder.DropColumn(
                name: "cleanup_attempt_count",
                table: "registration_challenges");

            migrationBuilder.DropColumn(
                name: "cleanup_completed_at",
                table: "registration_challenges");

            migrationBuilder.DropColumn(
                name: "cleanup_reason",
                table: "registration_challenges");

            migrationBuilder.DropColumn(
                name: "cleanup_requested_at",
                table: "registration_challenges");

            migrationBuilder.DropColumn(
                name: "cleanup_state",
                table: "registration_challenges");

            migrationBuilder.DropColumn(
                name: "last_cleanup_failure_code",
                table: "registration_challenges");

            migrationBuilder.DropColumn(
                name: "next_cleanup_attempt_at",
                table: "registration_challenges");
        }
    }
}

// ABOUTME: Adds retry-safe Event registration receipts, optional adopted-instance challenges, and key identifiers.
// ABOUTME: Refuses schema transitions that would fabricate or discard machine trust data.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    public partial class CompleteManagedInstanceRegistration : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "deployment_id",
                table: "registration_challenges",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "event_instance_id",
                table: "managed_event_instances",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "management_api_version",
                table: "managed_event_instances",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "registration_attempt_id",
                table: "managed_event_instances",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "registration_request_hash",
                table: "managed_event_instances",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "key_id",
                table: "machine_credential_metadata",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM managed_event_instances
                        WHERE registration_state IN ('Registered', 'Revoked')) THEN
                        RAISE EXCEPTION 'Cannot infer retry-safe registration receipts for existing registered instances.';
                    END IF;

                    IF EXISTS (SELECT 1 FROM machine_credential_metadata) THEN
                        RAISE EXCEPTION 'Cannot infer key identifiers for existing machine credential metadata.';
                    END IF;
                END $$;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "key_id",
                table: "machine_credential_metadata",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_managed_event_instances_registration_attempt_id",
                table: "managed_event_instances",
                column: "registration_attempt_id",
                unique: true,
                filter: "registration_attempt_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_managed_event_instances_registration_receipt",
                table: "managed_event_instances",
                sql: "(registration_state IN ('Registered', 'Revoked')) = (management_endpoint IS NOT NULL AND event_instance_id IS NOT NULL AND event_version IS NOT NULL AND management_api_version IS NOT NULL AND registration_attempt_id IS NOT NULL AND registration_request_hash IS NOT NULL AND registered_at IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_machine_credential_metadata_key_id",
                table: "machine_credential_metadata",
                column: "key_id",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_machine_credential_metadata_key_id",
                table: "machine_credential_metadata",
                sql: "length(key_id) > 0");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_managed_event_instances_registration_attempt_id",
                table: "managed_event_instances");

            migrationBuilder.DropCheckConstraint(
                name: "ck_managed_event_instances_registration_receipt",
                table: "managed_event_instances");

            migrationBuilder.DropIndex(
                name: "ix_machine_credential_metadata_key_id",
                table: "machine_credential_metadata");

            migrationBuilder.DropCheckConstraint(
                name: "ck_machine_credential_metadata_key_id",
                table: "machine_credential_metadata");

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM registration_challenges
                        WHERE deployment_id IS NULL) THEN
                        RAISE EXCEPTION 'Cannot downgrade while adopted-instance registration challenges exist.';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM managed_event_instances
                        WHERE registration_attempt_id IS NOT NULL) THEN
                        RAISE EXCEPTION 'Cannot downgrade without discarding registration receipts.';
                    END IF;

                    IF EXISTS (SELECT 1 FROM machine_credential_metadata) THEN
                        RAISE EXCEPTION 'Cannot downgrade without discarding machine credential key identifiers.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "event_instance_id",
                table: "managed_event_instances");

            migrationBuilder.DropColumn(
                name: "management_api_version",
                table: "managed_event_instances");

            migrationBuilder.DropColumn(
                name: "registration_attempt_id",
                table: "managed_event_instances");

            migrationBuilder.DropColumn(
                name: "registration_request_hash",
                table: "managed_event_instances");

            migrationBuilder.DropColumn(
                name: "key_id",
                table: "machine_credential_metadata");

            migrationBuilder.AlterColumn<Guid>(
                name: "deployment_id",
                table: "registration_challenges",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}

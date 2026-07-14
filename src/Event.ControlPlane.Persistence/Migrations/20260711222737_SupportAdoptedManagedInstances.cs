// ABOUTME: Evolves managed instances so existing Event installations can be adopted without fake deployments.
// ABOUTME: Backfills provisioned provenance from explicit deployment state and refuses lossy adopted-instance downgrade.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    public partial class SupportAdoptedManagedInstances : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "deployment_id",
                table: "managed_event_instances",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "customer_account_id",
                table: "managed_event_instances",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "display_name",
                table: "managed_event_instances",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "environment",
                table: "managed_event_instances",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "event_deployment_mode",
                table: "managed_event_instances",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "origin",
                table: "managed_event_instances",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "public_endpoint",
                table: "managed_event_instances",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE managed_event_instances AS instance
                SET customer_account_id = deployment.customer_account_id,
                    display_name = deployment.display_name,
                    environment = 'Production',
                    event_deployment_mode = deployment.desired_event_deployment_mode,
                    origin = 'Provisioned',
                    public_endpoint = deployment.desired_public_base_uri
                FROM event_deployments AS deployment
                WHERE instance.deployment_id = deployment.id;

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM managed_event_instances
                        WHERE customer_account_id IS NULL
                           OR display_name IS NULL
                           OR environment IS NULL
                           OR event_deployment_mode IS NULL
                           OR origin IS NULL
                           OR public_endpoint IS NULL
                    ) THEN
                        RAISE EXCEPTION 'SupportAdoptedManagedInstances could not backfill provisioned instance provenance.';
                    END IF;
                END $$;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "customer_account_id",
                table: "managed_event_instances",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "display_name",
                table: "managed_event_instances",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "environment",
                table: "managed_event_instances",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "event_deployment_mode",
                table: "managed_event_instances",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "origin",
                table: "managed_event_instances",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "public_endpoint",
                table: "managed_event_instances",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(2048)",
                oldMaxLength: 2048,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_managed_event_instances_customer_account_id_display_name",
                table: "managed_event_instances",
                columns: new[] { "customer_account_id", "display_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_managed_event_instances_public_endpoint",
                table: "managed_event_instances",
                column: "public_endpoint",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_managed_event_instances_origin",
                table: "managed_event_instances",
                sql: "(origin = 'Provisioned' AND deployment_id IS NOT NULL) OR (origin = 'Adopted' AND deployment_id IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "fk_managed_event_instances_customer_accounts_customer_account_",
                table: "managed_event_instances",
                column: "customer_account_id",
                principalTable: "customer_accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM managed_event_instances WHERE deployment_id IS NULL) THEN
                        RAISE EXCEPTION 'SupportAdoptedManagedInstances cannot be reversed while adopted instances exist.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_managed_event_instances_customer_accounts_customer_account_",
                table: "managed_event_instances");

            migrationBuilder.DropIndex(
                name: "ix_managed_event_instances_customer_account_id_display_name",
                table: "managed_event_instances");

            migrationBuilder.DropIndex(
                name: "ix_managed_event_instances_public_endpoint",
                table: "managed_event_instances");

            migrationBuilder.DropCheckConstraint(
                name: "ck_managed_event_instances_origin",
                table: "managed_event_instances");

            migrationBuilder.DropColumn(
                name: "customer_account_id",
                table: "managed_event_instances");

            migrationBuilder.DropColumn(
                name: "display_name",
                table: "managed_event_instances");

            migrationBuilder.DropColumn(
                name: "environment",
                table: "managed_event_instances");

            migrationBuilder.DropColumn(
                name: "event_deployment_mode",
                table: "managed_event_instances");

            migrationBuilder.DropColumn(
                name: "origin",
                table: "managed_event_instances");

            migrationBuilder.DropColumn(
                name: "public_endpoint",
                table: "managed_event_instances");

            migrationBuilder.AlterColumn<Guid>(
                name: "deployment_id",
                table: "managed_event_instances",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}

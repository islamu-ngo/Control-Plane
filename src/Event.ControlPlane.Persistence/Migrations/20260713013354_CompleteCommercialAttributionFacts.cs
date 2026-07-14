// ABOUTME: Adds idempotent commercial fact keys and permits legitimately deploymentless retained facts.
// ABOUTME: Backfills legacy keys deterministically and refuses downgrade when fact evidence would be lost.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompleteCommercialAttributionFacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_commercial_attribution_entries_deployment_id_evidence_type_",
                table: "commercial_attribution_entries");

            migrationBuilder.AlterColumn<Guid>(
                name: "deployment_id",
                table: "commercial_attribution_entries",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "fact_key",
                table: "commercial_attribution_entries",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE commercial_attribution_entries
                SET fact_key = 'legacy:' || id::text;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "fact_key",
                table: "commercial_attribution_entries",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_commercial_attribution_partner_fact_key",
                table: "commercial_attribution_entries",
                columns: new[] { "partner_account_id", "fact_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_commercial_attribution_entries_deployment_id_evidence_type_",
                table: "commercial_attribution_entries",
                columns: new[] { "deployment_id", "evidence_type", "attribution_reference", "effective_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $migration$
                BEGIN
                    IF EXISTS (SELECT 1 FROM commercial_attribution_entries) THEN
                        RAISE EXCEPTION 'Refusing downgrade because commercial fact deduplication or deploymentless attribution would be discarded.';
                    END IF;
                END $migration$;
                """);

            migrationBuilder.DropIndex(
                name: "ux_commercial_attribution_partner_fact_key",
                table: "commercial_attribution_entries");

            migrationBuilder.DropIndex(
                name: "ix_commercial_attribution_entries_deployment_id_evidence_type_",
                table: "commercial_attribution_entries");

            migrationBuilder.DropColumn(
                name: "fact_key",
                table: "commercial_attribution_entries");

            migrationBuilder.AlterColumn<Guid>(
                name: "deployment_id",
                table: "commercial_attribution_entries",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_commercial_attribution_entries_deployment_id_evidence_type_",
                table: "commercial_attribution_entries",
                columns: new[] { "deployment_id", "evidence_type", "attribution_reference", "effective_at" },
                unique: true);
        }
    }
}

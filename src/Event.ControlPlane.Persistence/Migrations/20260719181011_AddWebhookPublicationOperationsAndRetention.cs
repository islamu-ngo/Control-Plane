using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebhookPublicationOperationsAndRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_outbound_webhook_publications_payload_integrity",
                table: "outbound_webhook_publications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbound_webhook_publications_terminal",
                table: "outbound_webhook_publications");

            migrationBuilder.AlterColumn<byte[]>(
                name: "canonical_payload",
                table: "outbound_webhook_publications",
                type: "bytea",
                maxLength: 65536,
                nullable: true,
                oldClrType: typeof(byte[]),
                oldType: "bytea",
                oldMaxLength: 65536);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "payload_purged_at",
                table: "outbound_webhook_publications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "resolution_reason",
                table: "outbound_webhook_publications",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resolved_at",
                table: "outbound_webhook_publications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "resolved_by_operator_account_id",
                table: "outbound_webhook_publications",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_webhook_publications_resolved_operator",
                table: "outbound_webhook_publications",
                column: "resolved_by_operator_account_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbound_webhook_publications_payload_integrity",
                table: "outbound_webhook_publications",
                sql: "payload_length > 0 AND payload_length <= 65536 AND payload_hash ~ '^[0-9a-f]{64}$' AND ((canonical_payload IS NOT NULL AND payload_purged_at IS NULL AND payload_length = octet_length(canonical_payload) AND payload_hash = encode(sha256(canonical_payload), 'hex')) OR (canonical_payload IS NULL AND payload_purged_at IS NOT NULL AND ((status = 'Published' AND published_at IS NOT NULL) OR (status = 'DeadLettered' AND resolved_at IS NOT NULL))))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbound_webhook_publications_resolution",
                table: "outbound_webhook_publications",
                sql: "(resolved_at IS NULL AND resolved_by_operator_account_id IS NULL AND resolution_reason IS NULL) OR (resolved_at IS NOT NULL AND resolved_by_operator_account_id IS NOT NULL AND resolution_reason IS NOT NULL AND dead_lettered_at IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbound_webhook_publications_terminal",
                table: "outbound_webhook_publications",
                sql: "(status <> 'Published' OR (published_at IS NOT NULL AND provider_application_reference IS NOT NULL AND provider_message_reference IS NOT NULL)) AND (status <> 'DeadLettered' OR (dead_lettered_at IS NOT NULL AND failure_code IS NOT NULL))");

            migrationBuilder.AddForeignKey(
                name: "fk_webhook_publications_resolved_operator",
                table: "outbound_webhook_publications",
                column: "resolved_by_operator_account_id",
                principalTable: "operator_accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_webhook_publications_resolved_operator",
                table: "outbound_webhook_publications");

            migrationBuilder.DropIndex(
                name: "ix_webhook_publications_resolved_operator",
                table: "outbound_webhook_publications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbound_webhook_publications_payload_integrity",
                table: "outbound_webhook_publications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbound_webhook_publications_resolution",
                table: "outbound_webhook_publications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbound_webhook_publications_terminal",
                table: "outbound_webhook_publications");

            migrationBuilder.DropColumn(
                name: "payload_purged_at",
                table: "outbound_webhook_publications");

            migrationBuilder.DropColumn(
                name: "resolution_reason",
                table: "outbound_webhook_publications");

            migrationBuilder.DropColumn(
                name: "resolved_at",
                table: "outbound_webhook_publications");

            migrationBuilder.DropColumn(
                name: "resolved_by_operator_account_id",
                table: "outbound_webhook_publications");

            migrationBuilder.AlterColumn<byte[]>(
                name: "canonical_payload",
                table: "outbound_webhook_publications",
                type: "bytea",
                maxLength: 65536,
                nullable: false,
                defaultValue: new byte[0],
                oldClrType: typeof(byte[]),
                oldType: "bytea",
                oldMaxLength: 65536,
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbound_webhook_publications_payload_integrity",
                table: "outbound_webhook_publications",
                sql: "payload_length > 0 AND payload_length <= 65536 AND payload_hash ~ '^[0-9a-f]{64}$' AND payload_length = octet_length(canonical_payload) AND payload_hash = encode(sha256(canonical_payload), 'hex')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbound_webhook_publications_terminal",
                table: "outbound_webhook_publications",
                sql: "(status = 'Published') = (published_at IS NOT NULL AND provider_application_reference IS NOT NULL AND provider_message_reference IS NOT NULL) AND (status = 'DeadLettered') = (dead_lettered_at IS NOT NULL AND failure_code IS NOT NULL)");
        }
    }
}

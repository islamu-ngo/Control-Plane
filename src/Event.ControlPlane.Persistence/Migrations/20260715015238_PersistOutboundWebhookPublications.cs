// ABOUTME: Persists canonical outbound webhook publications and opaque partner application identities.
// ABOUTME: Enforces payload integrity, idempotency, claims, reconciliation indexes, and secret exclusion.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PersistOutboundWebhookPublications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "outbound_webhook_publications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    owner_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    event_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    schema_version = table.Column<int>(type: "integer", nullable: false),
                    payload_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    payload_length = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    claim_owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    claimed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    claim_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ambiguous_since_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reconcile_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    provider_application_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    provider_message_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    failure_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dead_lettered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    canonical_payload = table.Column<byte[]>(type: "bytea", maxLength: 65536, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbound_webhook_publications", x => x.id);
                    table.CheckConstraint("ck_outbound_webhook_publications_ambiguity", "status <> 'Ambiguous' OR (ambiguous_since_at IS NOT NULL AND reconcile_until IS NOT NULL AND next_attempt_at IS NOT NULL AND provider_application_reference IS NOT NULL)");
                    table.CheckConstraint("ck_outbound_webhook_publications_attempt_count", "attempt_count >= 0");
                    table.CheckConstraint("ck_outbound_webhook_publications_claim", "(status = 'Claimed') = (claim_owner IS NOT NULL AND claimed_at IS NOT NULL AND claim_expires_at IS NOT NULL)");
                    table.CheckConstraint("ck_outbound_webhook_publications_payload_integrity", "payload_length > 0 AND payload_length <= 65536 AND payload_hash ~ '^[0-9a-f]{64}$' AND payload_length = octet_length(canonical_payload) AND payload_hash = encode(sha256(canonical_payload), 'hex')");
                    table.CheckConstraint("ck_outbound_webhook_publications_terminal", "(status = 'Published') = (published_at IS NOT NULL AND provider_application_reference IS NOT NULL AND provider_message_reference IS NOT NULL) AND (status = 'DeadLettered') = (dead_lettered_at IS NOT NULL AND failure_code IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_outbound_webhook_publications_customer_accounts_customer_ac",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_outbound_webhook_publications_partner_accounts_partner_acco",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "partner_webhook_applications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_application_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner_webhook_applications", x => x.id);
                    table.ForeignKey(
                        name: "fk_partner_webhook_applications_partner_accounts_partner_accou",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbound_webhook_publications_customer_account_id",
                table: "outbound_webhook_publications",
                column: "customer_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_webhook_publications_due",
                table: "outbound_webhook_publications",
                columns: new[] { "status", "next_attempt_at", "claim_expires_at", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_outbound_webhook_publications_partner_account_id_status_cre",
                table: "outbound_webhook_publications",
                columns: new[] { "partner_account_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_outbound_webhook_publications_reconcile",
                table: "outbound_webhook_publications",
                columns: new[] { "status", "next_attempt_at", "reconcile_until", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_outbound_webhook_publications_owner_idempotency",
                table: "outbound_webhook_publications",
                columns: new[] { "owner_type", "owner_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_partner_webhook_applications_partner",
                table: "partner_webhook_applications",
                column: "partner_account_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_partner_webhook_applications_provider_reference",
                table: "partner_webhook_applications",
                column: "provider_application_reference",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outbound_webhook_publications");

            migrationBuilder.DropTable(
                name: "partner_webhook_applications");
        }
    }
}

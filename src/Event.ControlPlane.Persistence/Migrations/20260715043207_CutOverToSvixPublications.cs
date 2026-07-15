// ABOUTME: Atomically migrates legacy callback evidence to canonical Svix publications and removes the custom engine.
// ABOUTME: Preserves event identity and bounded outcomes without copying endpoints, signing secrets, or attempt details.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CutOverToSvixPublications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO audit_entries (
                    id,
                    actor_kind,
                    actor_id,
                    action,
                    resource_type,
                    resource_id,
                    outcome,
                    correlation_id,
                    metadata,
                    occurred_at)
                SELECT
                    uuidv7(),
                    'Service',
                    'callback-cutover-migration',
                    'webhook.legacy-cutover',
                    'outbound-webhook-publication',
                    delivery.event_id::text,
                    CASE WHEN delivery.status = 'Delivered' THEN 'Succeeded' ELSE 'Failed' END,
                    delivery.correlation_id,
                    jsonb_strip_nulls(jsonb_build_object(
                        'eventId', delivery.event_id,
                        'eventType', delivery.event_type,
                        'payloadHash', delivery.payload_hash,
                        'legacyStatus', delivery.status,
                        'legacyFailureCode', delivery.failure_code)),
                    delivery.occurred_at
                FROM client_onboarding_callback_deliveries AS delivery;

                WITH canonical AS (
                    SELECT
                        delivery.*,
                        convert_to(
                            jsonb_strip_nulls(jsonb_build_object(
                                'eventId', delivery.event_id,
                                'eventType', delivery.event_type,
                                'schemaVersion', 1,
                                'occurredAt', delivery.occurred_at,
                                'partnerId', delivery.partner_account_id,
                                'customerId', delivery.customer_account_id,
                                'correlationId', delivery.correlation_id,
                                'data', jsonb_strip_nulls(jsonb_build_object(
                                    'onboardingOrderId', delivery.onboarding_order_id,
                                    'state', delivery.state,
                                    'statusUrl', delivery.payload ->> 'statusUrl',
                                    'eventsUrl', delivery.payload ->> 'eventsUrl',
                                    'operationStatusUrl', delivery.payload ->> 'operationStatusUrl'))))::text,
                            'UTF8') AS canonical_payload
                    FROM client_onboarding_callback_deliveries AS delivery
                    WHERE delivery.status IN ('Pending', 'Failed', 'Processing', 'DeadLettered')
                )
                INSERT INTO outbound_webhook_publications (
                    id,
                    partner_account_id,
                    customer_account_id,
                    owner_type,
                    owner_id,
                    idempotency_key,
                    event_type,
                    schema_version,
                    payload_hash,
                    payload_length,
                    status,
                    attempt_count,
                    claim_owner,
                    claimed_at,
                    claim_expires_at,
                    occurred_at,
                    created_at,
                    last_attempt_at,
                    next_attempt_at,
                    ambiguous_since_at,
                    reconcile_until,
                    provider_application_reference,
                    provider_message_reference,
                    failure_code,
                    published_at,
                    dead_lettered_at,
                    canonical_payload)
                SELECT
                    canonical.event_id,
                    canonical.partner_account_id,
                    canonical.customer_account_id,
                    'client_onboarding_order',
                    canonical.onboarding_order_id,
                    canonical.event_id::text,
                    canonical.event_type,
                    1,
                    encode(sha256(canonical.canonical_payload), 'hex'),
                    octet_length(canonical.canonical_payload),
                    CASE canonical.status
                        WHEN 'Pending' THEN 'Pending'
                        WHEN 'Failed' THEN 'RetryScheduled'
                        ELSE 'DeadLettered'
                    END,
                    canonical.attempt_count,
                    NULL,
                    NULL,
                    NULL,
                    canonical.occurred_at,
                    canonical.created_at,
                    canonical.last_attempt_at,
                    CASE WHEN canonical.status = 'Failed'
                        THEN COALESCE(canonical.next_attempt_at, NOW())
                        ELSE NULL
                    END,
                    NULL,
                    NULL,
                    NULL,
                    NULL,
                    CASE canonical.status
                        WHEN 'Pending' THEN 'legacy_callback_cutover_pending'
                        WHEN 'Failed' THEN 'legacy_callback_cutover_retry'
                        WHEN 'Processing' THEN 'legacy_callback_cutover_ambiguous'
                        ELSE 'legacy_callback_cutover_dead_lettered'
                    END,
                    NULL,
                    CASE WHEN canonical.status IN ('Processing', 'DeadLettered')
                        THEN COALESCE(canonical.dead_lettered_at, NOW())
                        ELSE NULL
                    END,
                    canonical.canonical_payload
                FROM canonical;

                DELETE FROM outbox_messages
                WHERE aggregate_type = 'ClientOnboardingCallbackDelivery'
                   OR event_type = 'client-onboarding.callback';
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_client_onboarding_orders_callback_subscriptions_callback_su",
                table: "client_onboarding_orders");

            migrationBuilder.DropTable(
                name: "client_onboarding_callback_deliveries");

            migrationBuilder.DropTable(
                name: "callback_subscriptions");

            migrationBuilder.DropIndex(
                name: "ix_client_onboarding_orders_callback_subscription_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "callback_subscription_id",
                table: "client_onboarding_orders");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM audit_entries
                WHERE action = 'webhook.legacy-cutover'
                  AND actor_id = 'callback-cutover-migration';

                DELETE FROM outbound_webhook_publications
                WHERE failure_code LIKE 'legacy_callback_cutover_%';
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "callback_subscription_id",
                table: "client_onboarding_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "callback_subscriptions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rotated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    signing_key_id = table.Column<Guid>(type: "uuid", nullable: false),
                    signing_key_version = table.Column<int>(type: "integer", nullable: false),
                    signing_secret_reference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_callback_subscriptions", x => x.id);
                    table.CheckConstraint("ck_callback_subscriptions_revoked", "(status = 'Revoked') = (revoked_at IS NOT NULL)");
                    table.CheckConstraint("ck_callback_subscriptions_secret_reference", "signing_secret_reference ~ '^callback:[0-9a-f]{32}$'");
                    table.CheckConstraint("ck_callback_subscriptions_signing_key_version", "signing_key_version > 0");
                    table.ForeignKey(
                        name: "fk_callback_subscriptions_customer_accounts_customer_account_id",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_callback_subscriptions_partner_accounts_partner_account_id",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "client_onboarding_callback_deliveries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    claim_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    claim_owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    correlation_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dead_lettered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    failure_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_signing_key_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_signing_key_version = table.Column<int>(type: "integer", nullable: true),
                    max_attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    onboarding_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payload = table.Column<string>(type: "jsonb", maxLength: 8192, nullable: false),
                    payload_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    state = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    subscription_id = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_onboarding_callback_deliveries", x => x.id);
                    table.CheckConstraint("ck_client_onboarding_callback_deliveries_attempts", "attempt_count >= 0 AND max_attempts > 0 AND max_attempts <= 10 AND attempt_count <= max_attempts");
                    table.CheckConstraint("ck_client_onboarding_callback_deliveries_claim", "(status = 'Processing') = (claim_owner IS NOT NULL AND claim_expires_at IS NOT NULL)");
                    table.CheckConstraint("ck_client_onboarding_callback_deliveries_payload_hash", "payload_hash ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_client_onboarding_callback_deliveries_terminal", "(status = 'Delivered') = (delivered_at IS NOT NULL) AND (status = 'DeadLettered') = (dead_lettered_at IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_client_onboarding_callback_deliveries_callback_subscription",
                        column: x => x.subscription_id,
                        principalTable: "callback_subscriptions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_callback_deliveries_client_onboarding_ord",
                        column: x => x.onboarding_order_id,
                        principalTable: "client_onboarding_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_callback_deliveries_customer_accounts_cus",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_callback_deliveries_partner_accounts_part",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_callback_subscription_id",
                table: "client_onboarding_orders",
                column: "callback_subscription_id");

            migrationBuilder.CreateIndex(
                name: "ix_callback_subscriptions_customer_account_id",
                table: "callback_subscriptions",
                column: "customer_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_callback_subscriptions_partner_account_id_customer_account_",
                table: "callback_subscriptions",
                columns: new[] { "partner_account_id", "customer_account_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_callback_deliveries_customer_account_id",
                table: "client_onboarding_callback_deliveries",
                column: "customer_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_callback_deliveries_event_id",
                table: "client_onboarding_callback_deliveries",
                column: "event_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_callback_deliveries_onboarding_order_id",
                table: "client_onboarding_callback_deliveries",
                column: "onboarding_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_callback_deliveries_partner_account_id_on",
                table: "client_onboarding_callback_deliveries",
                columns: new[] { "partner_account_id", "onboarding_order_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_callback_deliveries_status_next_attempt_a",
                table: "client_onboarding_callback_deliveries",
                columns: new[] { "status", "next_attempt_at", "claim_expires_at", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_callback_deliveries_subscription_id",
                table: "client_onboarding_callback_deliveries",
                column: "subscription_id");

            migrationBuilder.AddForeignKey(
                name: "fk_client_onboarding_orders_callback_subscriptions_callback_su",
                table: "client_onboarding_orders",
                column: "callback_subscription_id",
                principalTable: "callback_subscriptions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}

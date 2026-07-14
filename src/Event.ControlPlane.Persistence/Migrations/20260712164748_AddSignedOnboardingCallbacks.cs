using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSignedOnboardingCallbacks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_outbox_messages_worker_poll",
                table: "outbox_messages");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "claim_expires_at",
                table: "outbox_messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "claim_owner",
                table: "outbox_messages",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE outbox_messages
                SET status = 'Failed',
                    last_error = 'outbox_claim_migrated_for_recovery',
                    next_retry_at = NOW()
                WHERE status = 'Processing';
                """);

            migrationBuilder.CreateTable(
                name: "callback_subscriptions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    signing_key_id = table.Column<Guid>(type: "uuid", nullable: false),
                    signing_key_version = table.Column<int>(type: "integer", nullable: false),
                    signing_secret_reference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    rotated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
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
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subscription_id = table.Column<Guid>(type: "uuid", nullable: false),
                    onboarding_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    state = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    payload = table.Column<string>(type: "jsonb", maxLength: 8192, nullable: false),
                    payload_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    max_attempts = table.Column<int>(type: "integer", nullable: false),
                    failure_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    claim_owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    claim_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dead_lettered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_signing_key_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_signing_key_version = table.Column<int>(type: "integer", nullable: true),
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
                name: "ix_outbox_messages_worker_poll",
                table: "outbox_messages",
                columns: new[] { "status", "next_retry_at", "claim_expires_at", "created_at" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbox_messages_claim",
                table: "outbox_messages",
                sql: "(status = 'Processing') = (claim_owner IS NOT NULL AND claim_expires_at IS NOT NULL)");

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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $guard$
                BEGIN
                    IF EXISTS (SELECT 1 FROM client_onboarding_callback_deliveries)
                       OR EXISTS (SELECT 1 FROM callback_subscriptions)
                       OR EXISTS (
                           SELECT 1
                           FROM client_onboarding_orders
                           WHERE callback_subscription_id IS NOT NULL)
                       OR EXISTS (
                           SELECT 1
                           FROM outbox_messages
                           WHERE event_type = 'client-onboarding.callback') THEN
                        RAISE EXCEPTION
                            'Refusing to remove signed onboarding callback data; archive it explicitly first.';
                    END IF;
                END $guard$;
                """);

            migrationBuilder.Sql(
                """
                UPDATE outbox_messages
                SET status = 'Failed',
                    last_error = 'outbox_claim_downgraded_for_recovery',
                    next_retry_at = NOW(),
                    claim_owner = NULL,
                    claim_expires_at = NULL
                WHERE status = 'Processing';
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_client_onboarding_orders_callback_subscriptions_callback_su",
                table: "client_onboarding_orders");

            migrationBuilder.DropTable(
                name: "client_onboarding_callback_deliveries");

            migrationBuilder.DropTable(
                name: "callback_subscriptions");

            migrationBuilder.DropIndex(
                name: "ix_outbox_messages_worker_poll",
                table: "outbox_messages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbox_messages_claim",
                table: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "ix_client_onboarding_orders_callback_subscription_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "claim_expires_at",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "claim_owner",
                table: "outbox_messages");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_worker_poll",
                table: "outbox_messages",
                columns: new[] { "status", "next_retry_at", "created_at" });
        }
    }
}

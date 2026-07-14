using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BindTenantOnboardingExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $migration$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM managed_tenant_bindings
                        GROUP BY provisioning_operation_id
                        HAVING COUNT(*) > 1)
                    THEN
                        RAISE EXCEPTION 'Cannot enforce exactly-once tenant bindings: duplicate provisioning operation references exist.';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM client_onboarding_orders
                        WHERE fulfillment_mode = 'TenantInExistingInstance')
                    THEN
                        RAISE EXCEPTION 'Classify or recreate legacy tenant-in-existing onboarding orders before applying exact preview bindings.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropIndex(
                name: "ix_managed_tenant_bindings_provisioning_operation_id",
                table: "managed_tenant_bindings");

            migrationBuilder.AddColumn<Guid>(
                name: "client_onboarding_preview_id",
                table: "client_onboarding_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "event_tenant_provisioning_operation_id",
                table: "client_onboarding_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "execution_preflight_assessed_at",
                table: "client_onboarding_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "execution_preflight_hash",
                table: "client_onboarding_orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "preflight_hash",
                table: "client_onboarding_orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "preview_hash",
                table: "client_onboarding_orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_hash",
                table: "client_onboarding_orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "client_onboarding_tenant_previews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile_revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    target_managed_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    tenant_intent_json = table.Column<string>(type: "jsonb", maxLength: 32768, nullable: false),
                    event_normalized_request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    preflight_evidence_json = table.Column<string>(type: "jsonb", maxLength: 65536, nullable: false),
                    preflight_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    policy_evidence_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    preview_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    event_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    management_api_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    registration_state = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    event_correlation_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ready = table.Column<bool>(type: "boolean", nullable: false),
                    requires_scheduling_revalidation = table.Column<bool>(type: "boolean", nullable: false),
                    assessed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_onboarding_tenant_previews", x => x.id);
                    table.CheckConstraint("ck_client_onboarding_tenant_previews_contract", "deployment_mode = 'MultiTenant' AND ready AND requires_scheduling_revalidation AND expires_at >= assessed_at AND created_at >= assessed_at");
                    table.CheckConstraint("ck_client_onboarding_tenant_previews_hashes", "profile_hash ~ '^[0-9a-f]{64}$' AND request_hash ~ '^[0-9a-f]{64}$' AND event_normalized_request_hash ~ '^[0-9a-f]{64}$' AND preflight_hash ~ '^[0-9a-f]{64}$' AND policy_evidence_hash ~ '^[0-9a-f]{64}$' AND preview_hash ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "fk_client_onboarding_tenant_previews_customer_accounts_custome",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_tenant_previews_customer_provisioning_pro",
                        column: x => x.profile_revision_id,
                        principalTable: "customer_provisioning_profile_revisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_tenant_previews_managed_event_instances_t",
                        column: x => x.target_managed_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_tenant_previews_partner_accounts_partner_",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_managed_tenant_bindings_provisioning_operation_id",
                table: "managed_tenant_bindings",
                column: "provisioning_operation_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_client_onboarding_preview_id",
                table: "client_onboarding_orders",
                column: "client_onboarding_preview_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_client_onboarding_orders_execution_binding",
                table: "client_onboarding_orders",
                sql: "(fulfillment_mode <> 'TenantInExistingInstance') OR (client_onboarding_preview_id IS NOT NULL AND profile_hash ~ '^[0-9a-f]{64}$' AND preflight_hash ~ '^[0-9a-f]{64}$' AND preview_hash ~ '^[0-9a-f]{64}$')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_client_onboarding_orders_execution_preflight",
                table: "client_onboarding_orders",
                sql: "(execution_preflight_hash IS NULL) = (execution_preflight_assessed_at IS NULL) AND (execution_preflight_hash IS NULL OR execution_preflight_hash ~ '^[0-9a-f]{64}$')");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_tenant_previews_customer_account_id",
                table: "client_onboarding_tenant_previews",
                column: "customer_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_tenant_previews_partner_account_id_reques",
                table: "client_onboarding_tenant_previews",
                columns: new[] { "partner_account_id", "request_hash", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_tenant_previews_profile_revision_id",
                table: "client_onboarding_tenant_previews",
                column: "profile_revision_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_tenant_previews_target_managed_instance_id",
                table: "client_onboarding_tenant_previews",
                column: "target_managed_instance_id");

            migrationBuilder.AddForeignKey(
                name: "fk_client_onboarding_orders_client_onboarding_tenant_previews_",
                table: "client_onboarding_orders",
                column: "client_onboarding_preview_id",
                principalTable: "client_onboarding_tenant_previews",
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
                    IF EXISTS (SELECT 1 FROM client_onboarding_tenant_previews)
                        OR EXISTS (
                            SELECT 1
                            FROM client_onboarding_orders
                            WHERE client_onboarding_preview_id IS NOT NULL
                               OR event_tenant_provisioning_operation_id IS NOT NULL
                               OR execution_preflight_hash IS NOT NULL)
                    THEN
                        RAISE EXCEPTION 'Refusing downgrade because tenant onboarding preview or execution evidence would be lost.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_client_onboarding_orders_client_onboarding_tenant_previews_",
                table: "client_onboarding_orders");

            migrationBuilder.DropTable(
                name: "client_onboarding_tenant_previews");

            migrationBuilder.DropIndex(
                name: "ix_managed_tenant_bindings_provisioning_operation_id",
                table: "managed_tenant_bindings");

            migrationBuilder.DropIndex(
                name: "ix_client_onboarding_orders_client_onboarding_preview_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_client_onboarding_orders_execution_binding",
                table: "client_onboarding_orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_client_onboarding_orders_execution_preflight",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "client_onboarding_preview_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "event_tenant_provisioning_operation_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "execution_preflight_assessed_at",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "execution_preflight_hash",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "preflight_hash",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "preview_hash",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "profile_hash",
                table: "client_onboarding_orders");

            migrationBuilder.CreateIndex(
                name: "ix_managed_tenant_bindings_provisioning_operation_id",
                table: "managed_tenant_bindings",
                column: "provisioning_operation_id");
        }
    }
}

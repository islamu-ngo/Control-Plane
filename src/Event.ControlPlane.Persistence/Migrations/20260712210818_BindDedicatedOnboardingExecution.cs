using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BindDedicatedOnboardingExecution : Migration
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
                        FROM client_onboarding_orders AS orders
                        INNER JOIN provisioning_operations AS operations
                            ON operations.client_onboarding_order_id = orders.id
                        WHERE orders.fulfillment_mode = 'DedicatedInstance') THEN
                        RAISE EXCEPTION USING
                            ERRCODE = 'P0001',
                            MESSAGE = 'BindDedicatedOnboardingExecution cannot infer exact deployment hashes for legacy dedicated operation bindings.';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM client_onboarding_orders
                        WHERE fulfillment_mode = 'DedicatedInstance') THEN
                        RAISE EXCEPTION USING
                            ERRCODE = 'P0001',
                            MESSAGE = 'BindDedicatedOnboardingExecution cannot losslessly backfill legacy dedicated onboarding orders; reconcile them before migration.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_client_onboarding_orders_execution_binding",
                table: "client_onboarding_orders");

            migrationBuilder.AddColumn<Guid>(
                name: "dedicated_deployment_id",
                table: "client_onboarding_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "dedicated_deployment_revision",
                table: "client_onboarding_orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "dedicated_deployment_revision_id",
                table: "client_onboarding_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "dedicated_onboarding_preview_id",
                table: "client_onboarding_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "deployment_preview_hash",
                table: "client_onboarding_orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "deployment_specification_hash",
                table: "client_onboarding_orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "event_deployment_provisioning_operation_id",
                table: "client_onboarding_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "prepared_managed_instance_id",
                table: "client_onboarding_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "registration_challenge_id",
                table: "client_onboarding_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "client_onboarding_dedicated_previews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile_revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    specification_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    deployment_preview_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    infrastructure_connection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    capability_evidence_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    target_server_uuid = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    preview_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    assessed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_onboarding_dedicated_previews", x => x.id);
                    table.CheckConstraint("ck_client_onboarding_dedicated_previews_contract", "deployment_revision > 0 AND expires_at > assessed_at AND created_at >= assessed_at");
                    table.CheckConstraint("ck_client_onboarding_dedicated_previews_hashes", "profile_hash ~ '^[0-9a-f]{64}$' AND request_hash ~ '^[0-9a-f]{64}$' AND specification_hash ~ '^[0-9a-f]{64}$' AND deployment_preview_hash ~ '^[0-9a-f]{64}$' AND capability_evidence_hash ~ '^[0-9a-f]{64}$' AND preview_hash ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "fk_client_onboarding_dedicated_previews_customer_accounts_cust",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_dedicated_previews_customer_provisioning_",
                        column: x => x.profile_revision_id,
                        principalTable: "customer_provisioning_profile_revisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_dedicated_previews_event_deployment_revis",
                        column: x => x.deployment_revision_id,
                        principalTable: "event_deployment_revisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_dedicated_previews_event_deployments_depl",
                        column: x => x.deployment_id,
                        principalTable: "event_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_dedicated_previews_infrastructure_connect",
                        column: x => x.infrastructure_connection_id,
                        principalTable: "infrastructure_connections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_dedicated_previews_partner_accounts_partn",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql(
                """
                DO $migration$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM client_onboarding_dedicated_previews
                        GROUP BY partner_account_id,
                            customer_account_id,
                            profile_revision_id,
                            deployment_revision_id,
                            request_hash,
                            assessed_at
                        HAVING COUNT(*) > 1) THEN
                        RAISE EXCEPTION USING
                            ERRCODE = 'P0001',
                            MESSAGE = 'BindDedicatedOnboardingExecution found duplicate exact dedicated preview receipts.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_dedicated_deployment_id",
                table: "client_onboarding_orders",
                column: "dedicated_deployment_id",
                unique: true,
                filter: "dedicated_deployment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_dedicated_deployment_revision_id",
                table: "client_onboarding_orders",
                column: "dedicated_deployment_revision_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_dedicated_onboarding_preview_id",
                table: "client_onboarding_orders",
                column: "dedicated_onboarding_preview_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_event_deployment_provisioning_oper",
                table: "client_onboarding_orders",
                column: "event_deployment_provisioning_operation_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_prepared_managed_instance_id",
                table: "client_onboarding_orders",
                column: "prepared_managed_instance_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_client_onboarding_orders_dedicated_preparation",
                table: "client_onboarding_orders",
                sql: "(prepared_managed_instance_id IS NULL) = (registration_challenge_id IS NULL) AND (event_deployment_provisioning_operation_id IS NULL OR prepared_managed_instance_id IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_client_onboarding_orders_execution_binding",
                table: "client_onboarding_orders",
                sql: "(fulfillment_mode = 'TenantInExistingInstance' AND client_onboarding_preview_id IS NOT NULL AND dedicated_onboarding_preview_id IS NULL AND profile_hash ~ '^[0-9a-f]{64}$' AND preflight_hash ~ '^[0-9a-f]{64}$' AND preview_hash ~ '^[0-9a-f]{64}$') OR (fulfillment_mode = 'DedicatedInstance' AND client_onboarding_preview_id IS NULL AND dedicated_onboarding_preview_id IS NOT NULL AND dedicated_deployment_id IS NOT NULL AND dedicated_deployment_revision_id IS NOT NULL AND dedicated_deployment_revision > 0 AND profile_hash ~ '^[0-9a-f]{64}$' AND preflight_hash ~ '^[0-9a-f]{64}$' AND preview_hash ~ '^[0-9a-f]{64}$' AND deployment_specification_hash ~ '^[0-9a-f]{64}$' AND deployment_preview_hash ~ '^[0-9a-f]{64}$')");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_dedicated_previews_customer_account_id",
                table: "client_onboarding_dedicated_previews",
                column: "customer_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_dedicated_previews_deployment_id",
                table: "client_onboarding_dedicated_previews",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_dedicated_previews_deployment_revision_id",
                table: "client_onboarding_dedicated_previews",
                column: "deployment_revision_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_dedicated_previews_infrastructure_connect",
                table: "client_onboarding_dedicated_previews",
                column: "infrastructure_connection_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_dedicated_previews_partner_account_id_cus",
                table: "client_onboarding_dedicated_previews",
                columns: new[] { "partner_account_id", "customer_account_id", "profile_revision_id", "deployment_revision_id", "request_hash", "assessed_at" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_dedicated_previews_partner_account_id_req",
                table: "client_onboarding_dedicated_previews",
                columns: new[] { "partner_account_id", "request_hash", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_dedicated_previews_profile_revision_id",
                table: "client_onboarding_dedicated_previews",
                column: "profile_revision_id");

            migrationBuilder.AddForeignKey(
                name: "fk_client_onboarding_orders_client_onboarding_dedicated_previe",
                table: "client_onboarding_orders",
                column: "dedicated_onboarding_preview_id",
                principalTable: "client_onboarding_dedicated_previews",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_client_onboarding_orders_event_deployment_revisions_dedicat",
                table: "client_onboarding_orders",
                column: "dedicated_deployment_revision_id",
                principalTable: "event_deployment_revisions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_client_onboarding_orders_event_deployments_dedicated_deploy",
                table: "client_onboarding_orders",
                column: "dedicated_deployment_id",
                principalTable: "event_deployments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_client_onboarding_orders_managed_event_instances_prepared_m",
                table: "client_onboarding_orders",
                column: "prepared_managed_instance_id",
                principalTable: "managed_event_instances",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_client_onboarding_orders_provisioning_operations_event_depl",
                table: "client_onboarding_orders",
                column: "event_deployment_provisioning_operation_id",
                principalTable: "provisioning_operations",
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
                    IF EXISTS (SELECT 1 FROM client_onboarding_dedicated_previews)
                        OR EXISTS (
                            SELECT 1
                            FROM client_onboarding_orders
                            WHERE dedicated_onboarding_preview_id IS NOT NULL
                                OR dedicated_deployment_id IS NOT NULL
                                OR dedicated_deployment_revision_id IS NOT NULL
                                OR deployment_specification_hash IS NOT NULL
                                OR deployment_preview_hash IS NOT NULL
                                OR prepared_managed_instance_id IS NOT NULL
                                OR registration_challenge_id IS NOT NULL
                                OR event_deployment_provisioning_operation_id IS NOT NULL) THEN
                        RAISE EXCEPTION USING
                            ERRCODE = 'P0001',
                            MESSAGE = 'BindDedicatedOnboardingExecution downgrade would discard R6 dedicated onboarding evidence.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_client_onboarding_orders_client_onboarding_dedicated_previe",
                table: "client_onboarding_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_client_onboarding_orders_event_deployment_revisions_dedicat",
                table: "client_onboarding_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_client_onboarding_orders_event_deployments_dedicated_deploy",
                table: "client_onboarding_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_client_onboarding_orders_managed_event_instances_prepared_m",
                table: "client_onboarding_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_client_onboarding_orders_provisioning_operations_event_depl",
                table: "client_onboarding_orders");

            migrationBuilder.DropTable(
                name: "client_onboarding_dedicated_previews");

            migrationBuilder.DropIndex(
                name: "ix_client_onboarding_orders_dedicated_deployment_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropIndex(
                name: "ix_client_onboarding_orders_dedicated_deployment_revision_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropIndex(
                name: "ix_client_onboarding_orders_dedicated_onboarding_preview_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropIndex(
                name: "ix_client_onboarding_orders_event_deployment_provisioning_oper",
                table: "client_onboarding_orders");

            migrationBuilder.DropIndex(
                name: "ix_client_onboarding_orders_prepared_managed_instance_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_client_onboarding_orders_dedicated_preparation",
                table: "client_onboarding_orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_client_onboarding_orders_execution_binding",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "dedicated_deployment_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "dedicated_deployment_revision",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "dedicated_deployment_revision_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "dedicated_onboarding_preview_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "deployment_preview_hash",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "deployment_specification_hash",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "event_deployment_provisioning_operation_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "prepared_managed_instance_id",
                table: "client_onboarding_orders");

            migrationBuilder.DropColumn(
                name: "registration_challenge_id",
                table: "client_onboarding_orders");

            migrationBuilder.AddCheckConstraint(
                name: "ck_client_onboarding_orders_execution_binding",
                table: "client_onboarding_orders",
                sql: "(fulfillment_mode <> 'TenantInExistingInstance') OR (client_onboarding_preview_id IS NOT NULL AND profile_hash ~ '^[0-9a-f]{64}$' AND preflight_hash ~ '^[0-9a-f]{64}$' AND preview_hash ~ '^[0-9a-f]{64}$')");
        }
    }
}

// ABOUTME: Adds durable client onboarding orders and reference-only managed tenant bindings.
// ABOUTME: Enforces fulfillment targets, terminal results, external idempotency, and restrictive ownership.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    public partial class AddOnboardingKernel : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "managed_tenant_bindings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    managed_event_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    provisioning_operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_managed_tenant_bindings", x => x.id);
                    table.CheckConstraint("ck_managed_tenant_bindings_freshness", "last_observed_at >= created_at");
                    table.ForeignKey(
                        name: "fk_managed_tenant_bindings_customer_accounts_customer_account_",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_managed_tenant_bindings_managed_event_instances_managed_eve",
                        column: x => x.managed_event_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_managed_tenant_bindings_partner_accounts_partner_account_id",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_managed_tenant_bindings_provisioning_operations_provisionin",
                        column: x => x.provisioning_operation_id,
                        principalTable: "provisioning_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "client_onboarding_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    external_source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    external_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    fulfillment_mode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    requested_profile_revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_managed_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    state = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    current_operation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result_managed_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result_managed_tenant_binding_id = table.Column<Guid>(type: "uuid", nullable: true),
                    callback_subscription_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_by_actor_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_onboarding_orders", x => x.id);
                    table.CheckConstraint("ck_client_onboarding_orders_completed_result", "state <> 'Completed' OR (fulfillment_mode = 'DedicatedInstance' AND result_managed_instance_id IS NOT NULL AND result_managed_tenant_binding_id IS NULL) OR (fulfillment_mode = 'TenantInExistingInstance' AND result_managed_instance_id IS NULL AND result_managed_tenant_binding_id IS NOT NULL)");
                    table.CheckConstraint("ck_client_onboarding_orders_request_hash", "request_hash ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_client_onboarding_orders_target", "(fulfillment_mode = 'DedicatedInstance' AND target_managed_instance_id IS NULL) OR (fulfillment_mode = 'TenantInExistingInstance' AND target_managed_instance_id IS NOT NULL)");
                    table.CheckConstraint("ck_client_onboarding_orders_terminal_timestamp", "(state = 'Completed') = (completed_at IS NOT NULL) AND (state = 'Failed') = (failed_at IS NOT NULL) AND (state = 'Cancelled') = (cancelled_at IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_client_onboarding_orders_customer_accounts_customer_account",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_orders_managed_event_instances_result_man",
                        column: x => x.result_managed_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_orders_managed_event_instances_target_man",
                        column: x => x.target_managed_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_orders_managed_tenant_bindings_result_man",
                        column: x => x.result_managed_tenant_binding_id,
                        principalTable: "managed_tenant_bindings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_orders_partner_accounts_partner_account_id",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_onboarding_orders_provisioning_operations_current_op",
                        column: x => x.current_operation_id,
                        principalTable: "provisioning_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_current_operation_id",
                table: "client_onboarding_orders",
                column: "current_operation_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_customer_account_id_state",
                table: "client_onboarding_orders",
                columns: new[] { "customer_account_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_partner_account_id_external_source",
                table: "client_onboarding_orders",
                columns: new[] { "partner_account_id", "external_source", "external_reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_result_managed_instance_id",
                table: "client_onboarding_orders",
                column: "result_managed_instance_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_result_managed_tenant_binding_id",
                table: "client_onboarding_orders",
                column: "result_managed_tenant_binding_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_target_managed_instance_id",
                table: "client_onboarding_orders",
                column: "target_managed_instance_id");

            migrationBuilder.CreateIndex(
                name: "ix_managed_tenant_bindings_customer_account_id_status",
                table: "managed_tenant_bindings",
                columns: new[] { "customer_account_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_managed_tenant_bindings_managed_event_instance_id_event_ten",
                table: "managed_tenant_bindings",
                columns: new[] { "managed_event_instance_id", "event_tenant_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_managed_tenant_bindings_partner_account_id",
                table: "managed_tenant_bindings",
                column: "partner_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_managed_tenant_bindings_provisioning_operation_id",
                table: "managed_tenant_bindings",
                column: "provisioning_operation_id");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_onboarding_orders");

            migrationBuilder.DropTable(
                name: "managed_tenant_bindings");
        }
    }
}

// ABOUTME: Adds immutable typed customer provisioning profile revisions and order references.
// ABOUTME: Persists closed deployment choices and opaque secret references without arbitrary profile JSON.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    public partial class AddCustomerProvisioningProfiles : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customer_provisioning_profile_revisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    profile_fulfillment_mode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    profile_event_deployment_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    profile_infrastructure_placement = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    profile_release_channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    profile_event_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    profile_resource_profile = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    profile_keycloak_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    profile_storage_mode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    profile_email_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    profile_backup_profile = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    profile_database_secret_ref = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    profile_setup_secret_ref = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    profile_keycloak_client_secret_ref = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    profile_keycloak_admin_secret_ref = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    profile_keycloak_database_secret_ref = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    profile_object_storage_secret_ref = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    profile_smtp_secret_ref = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    profile_redis_secret_ref = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    profile_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_by_actor_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_provisioning_profile_revisions", x => x.id);
                    table.CheckConstraint("ck_customer_provisioning_profile_revisions_approval", "(status = 'Approved') = (approved_at IS NOT NULL)");
                    table.CheckConstraint("ck_customer_provisioning_profile_revisions_axes", "(profile_fulfillment_mode = 'DedicatedInstance' AND profile_infrastructure_placement IS NOT NULL AND profile_release_channel IS NOT NULL AND profile_event_version IS NOT NULL AND profile_resource_profile IS NOT NULL AND profile_keycloak_mode IS NOT NULL AND profile_storage_mode IS NOT NULL AND profile_email_mode IS NOT NULL AND profile_backup_profile IS NOT NULL AND profile_database_secret_ref IS NOT NULL AND profile_setup_secret_ref IS NOT NULL AND profile_keycloak_client_secret_ref IS NOT NULL) OR (profile_fulfillment_mode = 'TenantInExistingInstance' AND profile_event_deployment_mode = 'MultiTenant' AND profile_infrastructure_placement IS NULL AND profile_release_channel IS NULL AND profile_event_version IS NULL AND profile_resource_profile IS NULL AND profile_keycloak_mode IS NULL AND profile_storage_mode IS NULL AND profile_email_mode IS NULL AND profile_backup_profile IS NULL AND profile_database_secret_ref IS NULL AND profile_setup_secret_ref IS NULL AND profile_keycloak_client_secret_ref IS NULL)");
                    table.CheckConstraint("ck_customer_provisioning_profile_revisions_hash", "profile_hash ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_customer_provisioning_profile_revisions_revision", "revision > 0");
                    table.ForeignKey(
                        name: "fk_customer_provisioning_profile_revisions_customer_accounts_c",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_provisioning_profile_revisions_partner_accounts_pa",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_orders_requested_profile_revision_id",
                table: "client_onboarding_orders",
                column: "requested_profile_revision_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_provisioning_profile_revisions_customer_account_id",
                table: "customer_provisioning_profile_revisions",
                columns: new[] { "customer_account_id", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_provisioning_profile_revisions_customer_account_id1",
                table: "customer_provisioning_profile_revisions",
                columns: new[] { "customer_account_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_provisioning_profile_revisions_partner_account_id",
                table: "customer_provisioning_profile_revisions",
                column: "partner_account_id");

            migrationBuilder.AddForeignKey(
                name: "fk_client_onboarding_orders_customer_provisioning_profile_revi",
                table: "client_onboarding_orders",
                column: "requested_profile_revision_id",
                principalTable: "customer_provisioning_profile_revisions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_client_onboarding_orders_customer_provisioning_profile_revi",
                table: "client_onboarding_orders");

            migrationBuilder.DropTable(
                name: "customer_provisioning_profile_revisions");

            migrationBuilder.DropIndex(
                name: "ix_client_onboarding_orders_requested_profile_revision_id",
                table: "client_onboarding_orders");
        }
    }
}

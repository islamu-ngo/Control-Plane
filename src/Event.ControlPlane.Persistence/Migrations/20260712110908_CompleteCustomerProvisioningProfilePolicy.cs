// ABOUTME: Adds closed customer provisioning policy revisions without inferring intent for legacy rows.
// ABOUTME: Refuses downgrade when current profile data would otherwise be discarded.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompleteCustomerProvisioningProfilePolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_customer_provisioning_profile_revisions_customer_account_id",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropIndex(
                name: "ix_customer_provisioning_profile_revisions_partner_account_id",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customer_provisioning_profile_revisions_axes",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.RenameIndex(
                name: "ix_customer_provisioning_profile_revisions_customer_account_id1",
                table: "customer_provisioning_profile_revisions",
                newName: "ix_customer_provisioning_profile_revisions_customer_account_id");

            migrationBuilder.AddColumn<string>(
                name: "approved_by_actor_id",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "based_on_revision_id",
                table: "customer_provisioning_profile_revisions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_admin_hostname",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(253)",
                maxLength: 253,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_authorization_mode",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_authorization_secret_ref",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "profile_provider_tenant_count_ceiling",
                table: "customer_provisioning_profile_revisions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_public_base_uri",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "profile_schema_version",
                table: "customer_provisioning_profile_revisions",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "profile_tenant_branding_custom_css_url",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_tenant_branding_display_name",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_tenant_branding_favicon_url",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_tenant_branding_logo_url",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_tenant_custom_domain",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(253)",
                maxLength: 253,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_tenant_hostname",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(253)",
                maxLength: 253,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_tenant_plan_key",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "profile_tenant_plan_version_id",
                table: "customer_provisioning_profile_revisions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_tenant_subdomain",
                table: "customer_provisioning_profile_revisions",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "customer_provisioning_profile_initial_settings",
                columns: table => new
                {
                    setting_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    profile_revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    value_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_provisioning_profile_initial_settings", x => new { x.profile_revision_id, x.setting_key });
                    table.ForeignKey(
                        name: "fk_customer_provisioning_profile_initial_settings_customer_pro",
                        column: x => x.profile_revision_id,
                        principalTable: "customer_provisioning_profile_revisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "customer_provisioning_profile_modules",
                columns: table => new
                {
                    module_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    profile_revision_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_provisioning_profile_modules", x => new { x.profile_revision_id, x.module_key });
                    table.ForeignKey(
                        name: "fk_customer_provisioning_profile_modules_customer_provisioning",
                        column: x => x.profile_revision_id,
                        principalTable: "customer_provisioning_profile_revisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "customer_provisioning_profile_quota_policies",
                columns: table => new
                {
                    quota_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    profile_revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    default_limit = table.Column<long>(type: "bigint", nullable: false),
                    maximum_limit = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_provisioning_profile_quota_policies", x => new { x.profile_revision_id, x.quota_key });
                    table.CheckConstraint("ck_customer_profile_quota_policy_limits", "default_limit >= 0 AND maximum_limit >= default_limit");
                    table.ForeignKey(
                        name: "fk_customer_provisioning_profile_quota_policies_customer_provi",
                        column: x => x.profile_revision_id,
                        principalTable: "customer_provisioning_profile_revisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customer_provisioning_profile_revisions_based_on_revision_id",
                table: "customer_provisioning_profile_revisions",
                column: "based_on_revision_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_provisioning_profile_revisions_partner_account_id_",
                table: "customer_provisioning_profile_revisions",
                columns: new[] { "partner_account_id", "customer_account_id", "revision" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_customer_provisioning_profile_revisions_approval_actor",
                table: "customer_provisioning_profile_revisions",
                sql: "profile_schema_version = 1 OR ((status = 'Approved') = (approved_by_actor_id IS NOT NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customer_provisioning_profile_revisions_axes",
                table: "customer_provisioning_profile_revisions",
                sql: "(profile_schema_version = 1) OR (profile_fulfillment_mode = 'DedicatedInstance' AND profile_infrastructure_placement IS NOT NULL AND profile_release_channel IS NOT NULL AND profile_event_version IS NOT NULL AND profile_resource_profile IS NOT NULL AND profile_keycloak_mode IS NOT NULL AND profile_authorization_mode IS NOT NULL AND profile_storage_mode IS NOT NULL AND profile_email_mode IS NOT NULL AND profile_backup_profile IS NOT NULL AND profile_database_secret_ref IS NOT NULL AND profile_setup_secret_ref IS NOT NULL AND profile_keycloak_client_secret_ref IS NOT NULL AND profile_public_base_uri IS NOT NULL AND profile_tenant_hostname IS NOT NULL AND profile_provider_tenant_count_ceiling IS NULL AND profile_tenant_plan_key IS NULL) OR (profile_fulfillment_mode = 'TenantInExistingInstance' AND profile_event_deployment_mode = 'MultiTenant' AND profile_infrastructure_placement IS NULL AND profile_release_channel IS NULL AND profile_event_version IS NULL AND profile_resource_profile IS NULL AND profile_keycloak_mode IS NULL AND profile_authorization_mode IS NULL AND profile_storage_mode IS NULL AND profile_email_mode IS NULL AND profile_backup_profile IS NULL AND profile_database_secret_ref IS NULL AND profile_setup_secret_ref IS NULL AND profile_keycloak_client_secret_ref IS NULL AND profile_public_base_uri IS NULL AND profile_tenant_hostname IS NULL AND profile_provider_tenant_count_ceiling BETWEEN 1 AND 100000 AND profile_tenant_plan_key IS NOT NULL AND profile_tenant_plan_version_id IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customer_provisioning_profile_revisions_schema",
                table: "customer_provisioning_profile_revisions",
                sql: "profile_schema_version IN (1, 2)");

            migrationBuilder.AddForeignKey(
                name: "fk_customer_provisioning_profile_revisions_customer_provisioni",
                table: "customer_provisioning_profile_revisions",
                column: "based_on_revision_id",
                principalTable: "customer_provisioning_profile_revisions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM customer_provisioning_profile_revisions
                        WHERE profile_schema_version <> 1
                           OR based_on_revision_id IS NOT NULL
                           OR approved_by_actor_id IS NOT NULL
                           OR profile_authorization_mode IS NOT NULL
                           OR profile_authorization_secret_ref IS NOT NULL
                           OR profile_provider_tenant_count_ceiling IS NOT NULL
                           OR profile_public_base_uri IS NOT NULL
                           OR profile_tenant_plan_key IS NOT NULL)
                       OR EXISTS (SELECT 1 FROM customer_provisioning_profile_modules)
                       OR EXISTS (SELECT 1 FROM customer_provisioning_profile_quota_policies)
                       OR EXISTS (SELECT 1 FROM customer_provisioning_profile_initial_settings) THEN
                        RAISE EXCEPTION 'Cannot downgrade while current customer provisioning policy data exists.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_customer_provisioning_profile_revisions_customer_provisioni",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropTable(
                name: "customer_provisioning_profile_initial_settings");

            migrationBuilder.DropTable(
                name: "customer_provisioning_profile_modules");

            migrationBuilder.DropTable(
                name: "customer_provisioning_profile_quota_policies");

            migrationBuilder.DropIndex(
                name: "ix_customer_provisioning_profile_revisions_based_on_revision_id",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropIndex(
                name: "ix_customer_provisioning_profile_revisions_partner_account_id_",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customer_provisioning_profile_revisions_approval_actor",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customer_provisioning_profile_revisions_axes",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customer_provisioning_profile_revisions_schema",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "approved_by_actor_id",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "based_on_revision_id",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_admin_hostname",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_authorization_mode",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_authorization_secret_ref",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_provider_tenant_count_ceiling",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_public_base_uri",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_schema_version",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_tenant_branding_custom_css_url",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_tenant_branding_display_name",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_tenant_branding_favicon_url",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_tenant_branding_logo_url",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_tenant_custom_domain",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_tenant_hostname",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_tenant_plan_key",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_tenant_plan_version_id",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.DropColumn(
                name: "profile_tenant_subdomain",
                table: "customer_provisioning_profile_revisions");

            migrationBuilder.RenameIndex(
                name: "ix_customer_provisioning_profile_revisions_customer_account_id",
                table: "customer_provisioning_profile_revisions",
                newName: "ix_customer_provisioning_profile_revisions_customer_account_id1");

            migrationBuilder.CreateIndex(
                name: "ix_customer_provisioning_profile_revisions_customer_account_id",
                table: "customer_provisioning_profile_revisions",
                columns: new[] { "customer_account_id", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_provisioning_profile_revisions_partner_account_id",
                table: "customer_provisioning_profile_revisions",
                column: "partner_account_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customer_provisioning_profile_revisions_axes",
                table: "customer_provisioning_profile_revisions",
                sql: "(profile_fulfillment_mode = 'DedicatedInstance' AND profile_infrastructure_placement IS NOT NULL AND profile_release_channel IS NOT NULL AND profile_event_version IS NOT NULL AND profile_resource_profile IS NOT NULL AND profile_keycloak_mode IS NOT NULL AND profile_storage_mode IS NOT NULL AND profile_email_mode IS NOT NULL AND profile_backup_profile IS NOT NULL AND profile_database_secret_ref IS NOT NULL AND profile_setup_secret_ref IS NOT NULL AND profile_keycloak_client_secret_ref IS NOT NULL) OR (profile_fulfillment_mode = 'TenantInExistingInstance' AND profile_event_deployment_mode = 'MultiTenant' AND profile_infrastructure_placement IS NULL AND profile_release_channel IS NULL AND profile_event_version IS NULL AND profile_resource_profile IS NULL AND profile_keycloak_mode IS NULL AND profile_storage_mode IS NULL AND profile_email_mode IS NULL AND profile_backup_profile IS NULL AND profile_database_secret_ref IS NULL AND profile_setup_secret_ref IS NULL AND profile_keycloak_client_secret_ref IS NULL)");
        }
    }
}

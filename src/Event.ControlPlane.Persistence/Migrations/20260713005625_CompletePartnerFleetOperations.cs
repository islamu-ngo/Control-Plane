// ABOUTME: Adds finite partner capacity, optimistic account revisions, and attributed evidence columns.
// ABOUTME: Backfills existing evidence deterministically and refuses ambiguous migration or lossy downgrade.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompletePartnerFleetOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "capacity_maximum_active_customers",
                table: "partner_accounts",
                type: "integer",
                nullable: false,
                defaultValue: 100);

            migrationBuilder.AddColumn<int>(
                name: "capacity_maximum_active_onboarding_per_customer",
                table: "partner_accounts",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<int>(
                name: "capacity_maximum_active_operations",
                table: "partner_accounts",
                type: "integer",
                nullable: false,
                defaultValue: 50);

            migrationBuilder.AddColumn<int>(
                name: "capacity_maximum_active_operations_per_deployment",
                table: "partner_accounts",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "capacity_maximum_managed_instances_per_customer",
                table: "partner_accounts",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<int>(
                name: "capacity_maximum_provider_profiles_per_customer",
                table: "partner_accounts",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<long>(
                name: "revision",
                table: "partner_accounts",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<long>(
                name: "revision",
                table: "customer_accounts",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<Guid>(
                name: "partner_account_id",
                table: "commercial_attribution_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "customer_account_id",
                table: "audit_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "deployment_id",
                table: "audit_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "partner_account_id",
                table: "audit_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(
                """
                DO $migration$
                DECLARE
                    sole_partner_id uuid;
                    partner_count integer;
                BEGIN
                    IF EXISTS (SELECT 1 FROM audit_entries) THEN
                        SELECT count(*) INTO partner_count FROM partner_accounts;
                        IF partner_count <> 1 THEN
                            RAISE EXCEPTION 'Cannot attribute existing audit evidence: exactly one partner account is required, found %.', partner_count;
                        END IF;
                        SELECT id INTO sole_partner_id FROM partner_accounts LIMIT 1;
                        UPDATE audit_entries SET partner_account_id = sole_partner_id;
                    END IF;

                    UPDATE commercial_attribution_entries evidence
                    SET partner_account_id = customer.partner_account_id
                    FROM customer_accounts customer
                    WHERE customer.id = evidence.customer_account_id;

                    IF EXISTS (
                        SELECT 1
                        FROM commercial_attribution_entries evidence
                        LEFT JOIN event_deployments deployment ON deployment.id = evidence.deployment_id
                        WHERE evidence.partner_account_id IS NULL
                           OR deployment.id IS NULL
                           OR deployment.customer_account_id <> evidence.customer_account_id)
                    THEN
                        RAISE EXCEPTION 'Cannot attribute existing commercial evidence: customer/deployment ownership is inconsistent.';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM client_onboarding_orders onboarding
                        JOIN managed_event_instances target
                          ON target.id = onboarding.target_managed_instance_id
                        WHERE target.customer_account_id <> onboarding.customer_account_id)
                    THEN
                        RAISE EXCEPTION 'Cannot attribute existing onboarding evidence: target instance ownership is inconsistent.';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM client_onboarding_callback_deliveries delivery
                        JOIN client_onboarding_orders onboarding
                          ON onboarding.id = delivery.onboarding_order_id
                        WHERE delivery.customer_account_id <> onboarding.customer_account_id)
                    THEN
                        RAISE EXCEPTION 'Cannot attribute existing callback evidence: onboarding ownership is inconsistent.';
                    END IF;

                    UPDATE audit_entries audit
                    SET customer_account_id = customer.id
                    FROM customer_accounts customer
                    WHERE audit.resource_type = 'customer-account'
                      AND audit.resource_id = customer.id::text;

                    UPDATE audit_entries audit
                    SET customer_account_id = deployment.customer_account_id,
                        deployment_id = deployment.id
                    FROM event_deployments deployment
                    WHERE audit.resource_type = 'event-deployment'
                      AND audit.resource_id = deployment.id::text;

                    UPDATE audit_entries audit
                    SET customer_account_id = instance.customer_account_id,
                        deployment_id = instance.deployment_id
                    FROM managed_event_instances instance
                    WHERE audit.resource_type = 'managed-event-instance'
                      AND audit.resource_id = instance.id::text;

                    UPDATE audit_entries audit
                    SET customer_account_id = COALESCE(
                            deployment.customer_account_id,
                            instance.customer_account_id,
                            onboarding.customer_account_id),
                        deployment_id = COALESCE(
                            operation.deployment_id,
                            instance.deployment_id,
                            onboarding.dedicated_deployment_id,
                            onboarding_instance.deployment_id)
                    FROM provisioning_operations operation
                    LEFT JOIN event_deployments deployment ON deployment.id = operation.deployment_id
                    LEFT JOIN managed_event_instances instance ON instance.id = operation.managed_event_instance_id
                    LEFT JOIN client_onboarding_orders onboarding ON onboarding.id = operation.client_onboarding_order_id
                    LEFT JOIN managed_event_instances onboarding_instance
                        ON onboarding_instance.id = onboarding.target_managed_instance_id
                    WHERE audit.resource_type = 'provisioning-operation'
                      AND audit.resource_id = operation.id::text;

                    UPDATE audit_entries audit
                    SET customer_account_id = onboarding.customer_account_id,
                        deployment_id = COALESCE(
                            onboarding.dedicated_deployment_id,
                            target_instance.deployment_id)
                    FROM client_onboarding_orders onboarding
                    LEFT JOIN managed_event_instances target_instance
                        ON target_instance.id = onboarding.target_managed_instance_id
                    WHERE audit.resource_type = 'client-onboarding-order'
                      AND audit.resource_id = onboarding.id::text;

                    UPDATE audit_entries audit
                    SET customer_account_id = delivery.customer_account_id,
                        deployment_id = COALESCE(
                            onboarding.dedicated_deployment_id,
                            target_instance.deployment_id)
                    FROM client_onboarding_callback_deliveries delivery
                    LEFT JOIN client_onboarding_orders onboarding ON onboarding.id = delivery.onboarding_order_id
                    LEFT JOIN managed_event_instances target_instance
                        ON target_instance.id = onboarding.target_managed_instance_id
                    WHERE audit.resource_type = 'client-onboarding-callback-delivery'
                      AND audit.resource_id = delivery.id::text;

                    UPDATE audit_entries audit
                    SET customer_account_id = subscription.customer_account_id
                    FROM callback_subscriptions subscription
                    WHERE audit.resource_type = 'callback-subscription'
                      AND audit.resource_id = subscription.id::text;

                    UPDATE audit_entries audit
                    SET customer_account_id = support.customer_account_id,
                        deployment_id = instance.deployment_id
                    FROM support_grants support
                    JOIN managed_event_instances instance ON instance.id = support.managed_event_instance_id
                    WHERE audit.resource_type = 'support-grant'
                      AND audit.resource_id = support.id::text;

                    UPDATE audit_entries audit
                    SET customer_account_id = profile.customer_account_id
                    FROM customer_provisioning_profile_revisions profile
                    WHERE audit.resource_type = 'customer-provisioning-profile'
                      AND audit.resource_id = profile.id::text;

                    UPDATE audit_entries audit
                    SET customer_account_id = instance.customer_account_id,
                        deployment_id = challenge.deployment_id
                    FROM registration_challenges challenge
                    JOIN managed_event_instances instance ON instance.id = challenge.managed_event_instance_id
                    WHERE audit.resource_type = 'registration-challenge'
                      AND audit.resource_id = challenge.id::text;

                    IF EXISTS (
                        SELECT 1 FROM audit_entries
                        WHERE metadata ? 'customerAccountId'
                          AND (metadata ->> 'customerAccountId') !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$')
                    THEN
                        RAISE EXCEPTION 'Cannot attribute existing audit evidence: invalid customerAccountId metadata.';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM audit_entries
                        WHERE metadata ? 'deploymentId'
                          AND (metadata ->> 'deploymentId') !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$')
                    THEN
                        RAISE EXCEPTION 'Cannot attribute existing audit evidence: invalid deploymentId metadata.';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM audit_entries
                        WHERE customer_account_id IS NOT NULL
                          AND metadata ? 'customerAccountId'
                          AND customer_account_id <> (metadata ->> 'customerAccountId')::uuid)
                    THEN
                        RAISE EXCEPTION 'Cannot attribute existing audit evidence: resource and customer metadata disagree.';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM audit_entries
                        WHERE deployment_id IS NOT NULL
                          AND metadata ? 'deploymentId'
                          AND deployment_id <> (metadata ->> 'deploymentId')::uuid)
                    THEN
                        RAISE EXCEPTION 'Cannot attribute existing audit evidence: resource and deployment metadata disagree.';
                    END IF;

                    UPDATE audit_entries
                    SET customer_account_id = (metadata ->> 'customerAccountId')::uuid
                    WHERE customer_account_id IS NULL AND metadata ? 'customerAccountId';
                    UPDATE audit_entries
                    SET deployment_id = (metadata ->> 'deploymentId')::uuid
                    WHERE deployment_id IS NULL AND metadata ? 'deploymentId';
                    UPDATE audit_entries audit
                    SET customer_account_id = deployment.customer_account_id
                    FROM event_deployments deployment
                    WHERE audit.deployment_id = deployment.id
                      AND audit.customer_account_id IS NULL;

                    IF EXISTS (
                        SELECT 1
                        FROM audit_entries audit
                        LEFT JOIN customer_accounts customer ON customer.id = audit.customer_account_id
                        LEFT JOIN event_deployments deployment ON deployment.id = audit.deployment_id
                        WHERE audit.partner_account_id IS NULL
                           OR (audit.customer_account_id IS NOT NULL AND (
                                customer.id IS NULL OR customer.partner_account_id <> audit.partner_account_id))
                           OR (audit.deployment_id IS NOT NULL AND (
                                deployment.id IS NULL OR deployment.customer_account_id <> audit.customer_account_id)))
                    THEN
                        RAISE EXCEPTION 'Cannot attribute existing audit evidence: partner/customer/deployment ownership is inconsistent.';
                    END IF;

                    IF EXISTS (
                        SELECT 1 FROM audit_entries
                        WHERE resource_type IN (
                            'customer-account',
                            'event-deployment',
                            'managed-event-instance',
                            'provisioning-operation',
                            'client-onboarding-order',
                            'client-onboarding-callback-delivery',
                            'callback-subscription',
                            'support-grant',
                            'customer-provisioning-profile',
                            'registration-challenge')
                          AND customer_account_id IS NULL)
                    THEN
                        RAISE EXCEPTION 'Cannot attribute existing audit evidence: a customer-scoped resource no longer resolves.';
                    END IF;
                END $migration$;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "partner_account_id",
                table: "commercial_attribution_entries",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "partner_account_id",
                table: "audit_entries",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.Sql(
                """
                ALTER TABLE partner_accounts
                    ALTER COLUMN capacity_maximum_active_customers DROP DEFAULT,
                    ALTER COLUMN capacity_maximum_active_onboarding_per_customer DROP DEFAULT,
                    ALTER COLUMN capacity_maximum_active_operations DROP DEFAULT,
                    ALTER COLUMN capacity_maximum_active_operations_per_deployment DROP DEFAULT,
                    ALTER COLUMN capacity_maximum_managed_instances_per_customer DROP DEFAULT,
                    ALTER COLUMN capacity_maximum_provider_profiles_per_customer DROP DEFAULT,
                    ALTER COLUMN revision DROP DEFAULT;
                ALTER TABLE customer_accounts ALTER COLUMN revision DROP DEFAULT;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_partner_accounts_revision",
                table: "partner_accounts",
                sql: "revision > 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customer_accounts_revision",
                table: "customer_accounts",
                sql: "revision > 0");

            migrationBuilder.CreateIndex(
                name: "ix_commercial_attribution_entries_partner_account_id_recorded_",
                table: "commercial_attribution_entries",
                columns: new[] { "partner_account_id", "recorded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_customer_account_id_occurred_at",
                table: "audit_entries",
                columns: new[] { "customer_account_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_deployment_id",
                table: "audit_entries",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_partner_account_id_occurred_at",
                table: "audit_entries",
                columns: new[] { "partner_account_id", "occurred_at" });

            migrationBuilder.AddForeignKey(
                name: "fk_audit_entries_customer_accounts_customer_account_id",
                table: "audit_entries",
                column: "customer_account_id",
                principalTable: "customer_accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_audit_entries_event_deployments_deployment_id",
                table: "audit_entries",
                column: "deployment_id",
                principalTable: "event_deployments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_audit_entries_partner_accounts_partner_account_id",
                table: "audit_entries",
                column: "partner_account_id",
                principalTable: "partner_accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_commercial_attribution_entries_partner_accounts_partner_acc",
                table: "commercial_attribution_entries",
                column: "partner_account_id",
                principalTable: "partner_accounts",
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
                    IF EXISTS (SELECT 1 FROM audit_entries)
                       OR EXISTS (SELECT 1 FROM commercial_attribution_entries)
                    THEN
                        RAISE EXCEPTION 'Refusing downgrade because attributed operational evidence would be discarded.';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM partner_accounts
                        WHERE revision <> 1
                           OR capacity_maximum_active_customers <> 100
                           OR capacity_maximum_managed_instances_per_customer <> 20
                           OR capacity_maximum_active_operations <> 50
                           OR capacity_maximum_active_onboarding_per_customer <> 20
                           OR capacity_maximum_provider_profiles_per_customer <> 20
                           OR capacity_maximum_active_operations_per_deployment <> 1)
                       OR EXISTS (SELECT 1 FROM customer_accounts WHERE revision <> 1)
                    THEN
                        RAISE EXCEPTION 'Refusing downgrade because account revisions or capacity policy changes would be discarded.';
                    END IF;
                END $migration$;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_audit_entries_customer_accounts_customer_account_id",
                table: "audit_entries");

            migrationBuilder.DropForeignKey(
                name: "fk_audit_entries_event_deployments_deployment_id",
                table: "audit_entries");

            migrationBuilder.DropForeignKey(
                name: "fk_audit_entries_partner_accounts_partner_account_id",
                table: "audit_entries");

            migrationBuilder.DropForeignKey(
                name: "fk_commercial_attribution_entries_partner_accounts_partner_acc",
                table: "commercial_attribution_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_partner_accounts_revision",
                table: "partner_accounts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customer_accounts_revision",
                table: "customer_accounts");

            migrationBuilder.DropIndex(
                name: "ix_commercial_attribution_entries_partner_account_id_recorded_",
                table: "commercial_attribution_entries");

            migrationBuilder.DropIndex(
                name: "ix_audit_entries_customer_account_id_occurred_at",
                table: "audit_entries");

            migrationBuilder.DropIndex(
                name: "ix_audit_entries_deployment_id",
                table: "audit_entries");

            migrationBuilder.DropIndex(
                name: "ix_audit_entries_partner_account_id_occurred_at",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "capacity_maximum_active_customers",
                table: "partner_accounts");

            migrationBuilder.DropColumn(
                name: "capacity_maximum_active_onboarding_per_customer",
                table: "partner_accounts");

            migrationBuilder.DropColumn(
                name: "capacity_maximum_active_operations",
                table: "partner_accounts");

            migrationBuilder.DropColumn(
                name: "capacity_maximum_active_operations_per_deployment",
                table: "partner_accounts");

            migrationBuilder.DropColumn(
                name: "capacity_maximum_managed_instances_per_customer",
                table: "partner_accounts");

            migrationBuilder.DropColumn(
                name: "capacity_maximum_provider_profiles_per_customer",
                table: "partner_accounts");

            migrationBuilder.DropColumn(
                name: "revision",
                table: "partner_accounts");

            migrationBuilder.DropColumn(
                name: "revision",
                table: "customer_accounts");

            migrationBuilder.DropColumn(
                name: "partner_account_id",
                table: "commercial_attribution_entries");

            migrationBuilder.DropColumn(
                name: "customer_account_id",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "deployment_id",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "partner_account_id",
                table: "audit_entries");
        }
    }
}

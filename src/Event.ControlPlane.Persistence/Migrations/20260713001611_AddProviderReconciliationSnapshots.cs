// ABOUTME: Adds bounded immutable provider reconciliation snapshots for deployment-backed instances.
// ABOUTME: Refuses downgrade when desired-versus-observed provider evidence would be discarded.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProviderReconciliationSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "provider_reconciliation_snapshots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    managed_event_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    infrastructure_connection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    desired_revision = table.Column<long>(type: "bigint", nullable: false),
                    desired_specification_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    desired_preview_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    desired_state_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    observed_state_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    material_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    drift_codes = table.Column<string[]>(type: "text[]", nullable: false),
                    service_ownership = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    fresh_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    observation_bucket = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_provider_reconciliation_snapshots", x => x.id);
                    table.CheckConstraint("ck_provider_reconciliation_snapshot_drift_codes", "drift_codes <@ ARRAY['ProjectIdentity', 'EnvironmentIdentity', 'ServerIdentity', 'ServiceIdentity', 'ServiceName', 'ServicePlacement', 'ServiceCompose', 'ServiceEnvironment', 'ServiceEnvironmentIndeterminate', 'ServiceDomains', 'ServiceDomainsIndeterminate']::text[]");
                    table.CheckConstraint("ck_provider_reconciliation_snapshot_freshness", "fresh_until > observed_at AND fresh_until - observed_at <= INTERVAL '2 minutes'");
                    table.CheckConstraint("ck_provider_reconciliation_snapshot_revision", "desired_revision > 0 AND observation_bucket >= 0");
                    table.ForeignKey(
                        name: "fk_provider_reconciliation_snapshots_customer_accounts_custome",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_provider_reconciliation_snapshots_event_deployments_deploym",
                        column: x => x.deployment_id,
                        principalTable: "event_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_provider_reconciliation_snapshots_infrastructure_connection",
                        column: x => x.infrastructure_connection_id,
                        principalTable: "infrastructure_connections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_provider_reconciliation_snapshots_managed_event_instances_m",
                        column: x => x.managed_event_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_provider_reconciliation_snapshots_partner_accounts_partner_",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_provider_reconciliation_snapshots_customer_account_id",
                table: "provider_reconciliation_snapshots",
                column: "customer_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_provider_reconciliation_snapshots_deployment_id",
                table: "provider_reconciliation_snapshots",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_provider_reconciliation_snapshots_infrastructure_connection",
                table: "provider_reconciliation_snapshots",
                column: "infrastructure_connection_id");

            migrationBuilder.CreateIndex(
                name: "ix_provider_reconciliation_snapshots_managed_event_instance_id",
                table: "provider_reconciliation_snapshots",
                columns: new[] { "managed_event_instance_id", "observed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_provider_reconciliation_snapshots_partner_account_id",
                table: "provider_reconciliation_snapshots",
                column: "partner_account_id");

            migrationBuilder.CreateIndex(
                name: "ux_provider_reconciliation_snapshot_material_bucket",
                table: "provider_reconciliation_snapshots",
                columns: new[] { "managed_event_instance_id", "material_hash", "observation_bucket" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $migration$
                BEGIN
                    IF EXISTS (SELECT 1 FROM provider_reconciliation_snapshots LIMIT 1) THEN
                        RAISE EXCEPTION USING
                            ERRCODE = 'P0001',
                            MESSAGE = 'AddProviderReconciliationSnapshots downgrade refuses to discard provider reconciliation evidence.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropTable(
                name: "provider_reconciliation_snapshots");
        }
    }
}

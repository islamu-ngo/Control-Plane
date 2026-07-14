using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPartnerOnboardingApiFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_provisioning_operations_target",
                table: "provisioning_operations");

            migrationBuilder.AddColumn<Guid>(
                name: "client_onboarding_order_id",
                table: "provisioning_operations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "client_onboarding_order_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    state = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    actor_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    client_onboarding_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_onboarding_order_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_client_onboarding_order_events_client_onboarding_orders_cli",
                        column: x => x.client_onboarding_order_id,
                        principalTable: "client_onboarding_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_provisioning_operations_client_onboarding_order_id",
                table: "provisioning_operations",
                column: "client_onboarding_order_id",
                unique: true,
                filter: "client_onboarding_order_id IS NOT NULL AND status IN ('Pending', 'Running')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_provisioning_operations_onboarding_kind",
                table: "provisioning_operations",
                sql: "(kind = 'ClientOnboarding') = (client_onboarding_order_id IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_provisioning_operations_target",
                table: "provisioning_operations",
                sql: "num_nonnulls(deployment_id, managed_event_instance_id, client_onboarding_order_id) = 1");

            migrationBuilder.CreateIndex(
                name: "ix_client_onboarding_order_events_client_onboarding_order_id_o",
                table: "client_onboarding_order_events",
                columns: new[] { "client_onboarding_order_id", "occurred_at" });

            migrationBuilder.AddForeignKey(
                name: "fk_provisioning_operations_client_onboarding_orders_client_onb",
                table: "provisioning_operations",
                column: "client_onboarding_order_id",
                principalTable: "client_onboarding_orders",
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
                    IF EXISTS (SELECT 1 FROM client_onboarding_order_events)
                        OR EXISTS (
                            SELECT 1
                            FROM provisioning_operations
                            WHERE client_onboarding_order_id IS NOT NULL)
                    THEN
                        RAISE EXCEPTION 'Cannot remove the partner onboarding API foundation while onboarding evidence exists.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_provisioning_operations_client_onboarding_orders_client_onb",
                table: "provisioning_operations");

            migrationBuilder.DropTable(
                name: "client_onboarding_order_events");

            migrationBuilder.DropIndex(
                name: "ix_provisioning_operations_client_onboarding_order_id",
                table: "provisioning_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_provisioning_operations_onboarding_kind",
                table: "provisioning_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_provisioning_operations_target",
                table: "provisioning_operations");

            migrationBuilder.DropColumn(
                name: "client_onboarding_order_id",
                table: "provisioning_operations");

            migrationBuilder.AddCheckConstraint(
                name: "ck_provisioning_operations_target",
                table: "provisioning_operations",
                sql: "(deployment_id IS NOT NULL) <> (managed_event_instance_id IS NOT NULL)");
        }
    }
}

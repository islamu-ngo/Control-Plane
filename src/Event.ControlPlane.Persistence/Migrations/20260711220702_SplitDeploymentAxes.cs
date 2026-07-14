// ABOUTME: Splits legacy deployment topology into explicit Event mode and infrastructure placement columns.
// ABOUTME: Refuses to infer intent for any legacy deployment row and requires an operator-led data migration.

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    public partial class SplitDeploymentAxes : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM event_deployments LIMIT 1) THEN
                        RAISE EXCEPTION 'SplitDeploymentAxes cannot infer Event deployment mode from legacy topology. Classify and migrate every event_deployments row explicitly before retrying.';
                    END IF;
                END $$;
                """);

            migrationBuilder.RenameColumn(
                name: "desired_topology",
                table: "event_deployments",
                newName: "desired_infrastructure_placement");

            migrationBuilder.Sql(
                """
                ALTER TABLE event_deployments
                ADD COLUMN desired_event_deployment_mode character varying(20) NOT NULL;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM event_deployments LIMIT 1) THEN
                        RAISE EXCEPTION 'SplitDeploymentAxes cannot be reversed while event_deployments contains rows because Event deployment mode would be lost.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "desired_event_deployment_mode",
                table: "event_deployments");

            migrationBuilder.RenameColumn(
                name: "desired_infrastructure_placement",
                table: "event_deployments",
                newName: "desired_topology");
        }
    }
}

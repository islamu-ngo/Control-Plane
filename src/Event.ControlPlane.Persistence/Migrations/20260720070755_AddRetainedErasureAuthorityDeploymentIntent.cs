using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRetainedErasureAuthorityDeploymentIntent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "desired_location_privacy_erasure_durability_mode",
                table: "event_deployments",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true,
                defaultValue: "ApplicationDatabase");

            migrationBuilder.AddColumn<string>(
                name: "desired_location_privacy_authority_secret_ref",
                table: "event_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "desired_location_privacy_erasure_durability_mode",
                table: "event_deployments",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "ApplicationDatabase",
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30,
                oldNullable: true,
                oldDefaultValue: "ApplicationDatabase");

            migrationBuilder.AddCheckConstraint(
                name: "ck_event_deployments_erasure_durability",
                table: "event_deployments",
                sql: "(desired_location_privacy_erasure_durability_mode = 'ApplicationDatabase' AND desired_location_privacy_authority_secret_ref IS NULL) OR (desired_location_privacy_erasure_durability_mode = 'RetainedAuthority' AND desired_location_privacy_authority_secret_ref IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $migration$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM event_deployments
                        WHERE desired_location_privacy_erasure_durability_mode = 'RetainedAuthority'
                           OR desired_location_privacy_authority_secret_ref IS NOT NULL)
                    THEN
                        RAISE EXCEPTION 'Cannot downgrade retained erasure authority deployment intent.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_event_deployments_erasure_durability",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_location_privacy_authority_secret_ref",
                table: "event_deployments");

            migrationBuilder.DropColumn(
                name: "desired_location_privacy_erasure_durability_mode",
                table: "event_deployments");
        }
    }
}

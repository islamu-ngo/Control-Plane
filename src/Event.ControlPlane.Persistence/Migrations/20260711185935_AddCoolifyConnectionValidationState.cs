using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCoolifyConnectionValidationState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_infrastructure_connections_partner_account_id_team_reference",
                table: "infrastructure_connections");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_successful_validation_at",
                table: "infrastructure_connections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_connections_partner_account_id_endpoint_team",
                table: "infrastructure_connections",
                columns: new[] { "partner_account_id", "endpoint", "team_reference" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_infrastructure_connections_partner_account_id_endpoint_team",
                table: "infrastructure_connections");

            migrationBuilder.DropColumn(
                name: "last_successful_validation_at",
                table: "infrastructure_connections");

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_connections_partner_account_id_team_reference",
                table: "infrastructure_connections",
                columns: new[] { "partner_account_id", "team_reference" },
                unique: true);
        }
    }
}

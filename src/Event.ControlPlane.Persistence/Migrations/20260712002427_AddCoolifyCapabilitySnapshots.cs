// ABOUTME: Adds versioned Coolify capability and declared non-root token-permission evidence.
// ABOUTME: Backfills only proven legacy read access and refuses downgrade when new evidence would be lost.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCoolifyCapabilitySnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "capability_snapshot_observed_at",
                table: "infrastructure_connections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "capability_snapshot_version",
                table: "infrastructure_connections",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "declared_token_permissions",
                table: "infrastructure_connections",
                type: "text[]",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_version",
                table: "infrastructure_connections",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE infrastructure_connections
                SET declared_token_permissions =
                    CASE
                        WHEN last_successful_validation_at IS NOT NULL
                             AND capabilities @> ARRAY['coolify.team.read']::text[]
                        THEN ARRAY['Read']::text[]
                        ELSE ARRAY[]::text[]
                    END;
                """);

            migrationBuilder.AlterColumn<string[]>(
                name: "declared_token_permissions",
                table: "infrastructure_connections",
                type: "text[]",
                nullable: false,
                oldClrType: typeof(string[]),
                oldType: "text[]",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_infrastructure_connections_capability_snapshot",
                table: "infrastructure_connections",
                sql: "(provider_version IS NULL AND capability_snapshot_version IS NULL AND capability_snapshot_observed_at IS NULL) OR (provider_version IS NOT NULL AND capability_snapshot_version > 0 AND capability_snapshot_observed_at IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_infrastructure_connections_token_permissions",
                table: "infrastructure_connections",
                sql: "declared_token_permissions <@ ARRAY['Read', 'ReadSensitive', 'Write', 'Deploy']::text[] "
                    + "AND cardinality(array_positions(declared_token_permissions, 'Read')) <= 1 "
                    + "AND cardinality(array_positions(declared_token_permissions, 'ReadSensitive')) <= 1 "
                    + "AND cardinality(array_positions(declared_token_permissions, 'Write')) <= 1 "
                    + "AND cardinality(array_positions(declared_token_permissions, 'Deploy')) <= 1");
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
                        FROM infrastructure_connections
                        WHERE provider_version IS NOT NULL
                           OR capability_snapshot_version IS NOT NULL
                           OR capability_snapshot_observed_at IS NOT NULL
                           OR declared_token_permissions
                              && ARRAY['ReadSensitive', 'Write', 'Deploy']::text[]) THEN
                        RAISE EXCEPTION 'Cannot downgrade without discarding Coolify capability or token-permission evidence.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_infrastructure_connections_capability_snapshot",
                table: "infrastructure_connections");

            migrationBuilder.DropCheckConstraint(
                name: "ck_infrastructure_connections_token_permissions",
                table: "infrastructure_connections");

            migrationBuilder.DropColumn(
                name: "capability_snapshot_observed_at",
                table: "infrastructure_connections");

            migrationBuilder.DropColumn(
                name: "capability_snapshot_version",
                table: "infrastructure_connections");

            migrationBuilder.DropColumn(
                name: "declared_token_permissions",
                table: "infrastructure_connections");

            migrationBuilder.DropColumn(
                name: "provider_version",
                table: "infrastructure_connections");
        }
    }
}

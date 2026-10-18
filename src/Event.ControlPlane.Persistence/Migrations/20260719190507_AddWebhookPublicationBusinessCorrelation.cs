using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebhookPublicationBusinessCorrelation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "correlation_id",
                table: "outbound_webhook_publications",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "trace_parent",
                table: "outbound_webhook_publications",
                type: "character varying(55)",
                maxLength: 55,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE outbound_webhook_publications
                SET correlation_id = convert_from(canonical_payload, 'UTF8')::jsonb ->> 'correlationId';

                DO $migration$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM outbound_webhook_publications
                        WHERE correlation_id IS NULL
                           OR correlation_id <> btrim(correlation_id)
                           OR length(correlation_id) NOT BETWEEN 1 AND 200)
                    THEN
                        RAISE EXCEPTION 'Webhook publication correlation backfill is absent or oversized.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "correlation_id",
                table: "outbound_webhook_publications",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbound_webhook_publications_correlation",
                table: "outbound_webhook_publications",
                sql: "correlation_id = btrim(correlation_id) AND length(correlation_id) BETWEEN 1 AND 200");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbound_webhook_publications_trace_parent",
                table: "outbound_webhook_publications",
                sql: "trace_parent IS NULL OR trace_parent ~ '^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_outbound_webhook_publications_correlation",
                table: "outbound_webhook_publications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbound_webhook_publications_trace_parent",
                table: "outbound_webhook_publications");

            migrationBuilder.DropColumn(
                name: "correlation_id",
                table: "outbound_webhook_publications");

            migrationBuilder.DropColumn(
                name: "trace_parent",
                table: "outbound_webhook_publications");
        }
    }
}

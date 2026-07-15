// ABOUTME: Adds hash-only, subject-bound one-time bootstrap proof persistence.
// ABOUTME: Stores no deployment secret or plaintext proof and enforces hash and consumption constraints.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBootstrapProofs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bootstrap_proofs",
                columns: table => new
                {
                    proof_hash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    consumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bootstrap_proofs", x => x.proof_hash);
                    table.CheckConstraint("ck_bootstrap_proofs_consumption", "consumed_at IS NULL OR consumed_at < expires_at");
                    table.CheckConstraint("ck_bootstrap_proofs_hash_length", "octet_length(proof_hash) = 32");
                });

            migrationBuilder.CreateIndex(
                name: "ix_bootstrap_proofs_subject_expires_at",
                table: "bootstrap_proofs",
                columns: new[] { "subject", "expires_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bootstrap_proofs");
        }
    }
}

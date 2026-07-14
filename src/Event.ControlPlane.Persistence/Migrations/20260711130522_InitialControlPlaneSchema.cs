using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Event.ControlPlane.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialControlPlaneSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    actor_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    action = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    resource_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    resource_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    metadata = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_entries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "idempotency_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    route = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    actor_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    result_status_code = table.Column<int>(type: "integer", nullable: true),
                    result = table.Column<string>(type: "character varying(65536)", maxLength: 65536, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    request_hash = table.Column<byte[]>(type: "bytea", fixedLength: true, maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idempotency_records", x => x.id);
                    table.CheckConstraint("ck_idempotency_records_request_hash_length", "octet_length(request_hash) = 32");
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    aggregate_type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    aggregate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    payload = table.Column<string>(type: "jsonb", maxLength: 65536, nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    retry_count = table.Column<int>(type: "integer", nullable: false),
                    max_retries = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    next_retry_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dead_lettered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                    table.CheckConstraint("ck_outbox_messages_max_retries", "max_retries > 0 AND max_retries <= 20");
                    table.CheckConstraint("ck_outbox_messages_retry_bound", "retry_count <= max_retries");
                    table.CheckConstraint("ck_outbox_messages_retry_count", "retry_count >= 0");
                });

            migrationBuilder.CreateTable(
                name: "partner_accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner_accounts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "customer_accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    external_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    commercial_attribution_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_accounts", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_accounts_partner_accounts_partner_account_id",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "infrastructure_connections",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    team_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    credential_reference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    last_validated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_validation_succeeded = table.Column<bool>(type: "boolean", nullable: true),
                    last_validation_error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    capabilities = table.Column<string[]>(type: "text[]", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_infrastructure_connections", x => x.id);
                    table.ForeignKey(
                        name: "fk_infrastructure_connections_partner_accounts_partner_account",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "event_deployments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    infrastructure_connection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    desired_event_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    desired_base_domain = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                    desired_environment_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    desired_mode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    desired_state_version = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_event_deployments", x => x.id);
                    table.CheckConstraint("ck_event_deployments_desired_state_version", "desired_state_version > 0");
                    table.ForeignKey(
                        name: "fk_event_deployments_customer_accounts_customer_account_id",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_event_deployments_infrastructure_connections_infrastructure",
                        column: x => x.infrastructure_connection_id,
                        principalTable: "infrastructure_connections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "commercial_attribution_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    evidence_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    attribution_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    metadata = table.Column<string>(type: "jsonb", nullable: false),
                    effective_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_commercial_attribution_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_commercial_attribution_entries_customer_accounts_customer_a",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_commercial_attribution_entries_event_deployments_deployment",
                        column: x => x.deployment_id,
                        principalTable: "event_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "managed_event_instances",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    management_endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    event_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    registration_state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    trust_state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    compatibility_state = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    compatibility_checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_managed_event_instances", x => x.id);
                    table.ForeignKey(
                        name: "fk_managed_event_instances_event_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalTable: "event_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "provisioning_operations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    desired_state_version = table.Column<long>(type: "bigint", nullable: false),
                    observed_state_version = table.Column<long>(type: "bigint", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    lease_owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lease_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    terminal_error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_provisioning_operations", x => x.id);
                    table.CheckConstraint("ck_provisioning_operations_desired_state_version", "desired_state_version > 0");
                    table.ForeignKey(
                        name: "fk_provisioning_operations_event_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalTable: "event_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "backup_snapshots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    managed_event_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: true),
                    redacted_error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_backup_snapshots", x => x.id);
                    table.CheckConstraint("ck_backup_snapshots_chronology", "observed_at >= started_at");
                    table.CheckConstraint("ck_backup_snapshots_completion", "(status IN ('Succeeded', 'Failed')) = (completed_at IS NOT NULL)");
                    table.CheckConstraint("ck_backup_snapshots_error", "(status = 'Failed') = (redacted_error_code IS NOT NULL)");
                    table.CheckConstraint("ck_backup_snapshots_size", "size_bytes IS NULL OR size_bytes >= 0");
                    table.ForeignKey(
                        name: "fk_backup_snapshots_managed_event_instances_managed_event_inst",
                        column: x => x.managed_event_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "incidents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    managed_event_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incidents", x => x.id);
                    table.CheckConstraint("ck_incidents_resolution", "(status = 'Resolved') = (resolved_at IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_incidents_customer_accounts_customer_account_id",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_incidents_event_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalTable: "event_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_incidents_managed_event_instances_managed_event_instance_id",
                        column: x => x.managed_event_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "instance_snapshots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    managed_event_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    health_state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    compatibility_state = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    event_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    metadata = table.Column<string>(type: "jsonb", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_instance_snapshots", x => x.id);
                    table.CheckConstraint("ck_instance_snapshots_chronology", "received_at >= observed_at");
                    table.ForeignKey(
                        name: "fk_instance_snapshots_managed_event_instances_managed_event_in",
                        column: x => x.managed_event_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "machine_credential_metadata",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    managed_event_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    credential_reference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    fingerprint = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    scopes = table.Column<string[]>(type: "text[]", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_machine_credential_metadata", x => x.id);
                    table.CheckConstraint("ck_machine_credential_metadata_expiry", "expires_at > created_at");
                    table.CheckConstraint("ck_machine_credential_metadata_version", "version > 0");
                    table.ForeignKey(
                        name: "fk_machine_credential_metadata_managed_event_instances_managed",
                        column: x => x.managed_event_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "registration_challenges",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    managed_event_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    maximum_allowed_attempts = table.Column<int>(type: "integer", nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    consumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    challenge_hash = table.Column<byte[]>(type: "bytea", fixedLength: true, maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_registration_challenges", x => x.id);
                    table.CheckConstraint("ck_registration_challenges_attempts", "maximum_allowed_attempts > 0 AND maximum_allowed_attempts <= 10 AND attempt_count >= 0 AND attempt_count <= maximum_allowed_attempts");
                    table.CheckConstraint("ck_registration_challenges_consumption", "(status = 'Consumed') = (consumed_at IS NOT NULL)");
                    table.CheckConstraint("ck_registration_challenges_expiry", "expires_at > created_at");
                    table.CheckConstraint("ck_registration_challenges_hash_length", "octet_length(challenge_hash) = 32");
                    table.ForeignKey(
                        name: "fk_registration_challenges_event_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalTable: "event_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_registration_challenges_managed_event_instances_managed_eve",
                        column: x => x.managed_event_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "support_grants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    managed_event_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ticket_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    access_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_by_actor_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    revocation_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_support_grants", x => x.id);
                    table.CheckConstraint("ck_support_grants_expiry", "starts_at >= created_at AND expires_at > starts_at");
                    table.CheckConstraint("ck_support_grants_revocation", "(status = 'Revoked') = (revoked_at IS NOT NULL AND revoked_by_actor_id IS NOT NULL AND revocation_reason IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_support_grants_customer_accounts_customer_account_id",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_support_grants_managed_event_instances_managed_event_instan",
                        column: x => x.managed_event_instance_id,
                        principalTable: "managed_event_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_support_grants_partner_accounts_partner_account_id",
                        column: x => x.partner_account_id,
                        principalTable: "partner_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "operation_attempts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    step = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    lease_owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    redacted_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    external_correlation_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    provisioning_operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_operation_attempts", x => x.id);
                    table.CheckConstraint("ck_operation_attempts_number", "number > 0 AND number <= 10");
                    table.ForeignKey(
                        name: "fk_operation_attempts_provisioning_operations_provisioning_ope",
                        column: x => x.provisioning_operation_id,
                        principalTable: "provisioning_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "incident_timeline_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    actor_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    incident_id = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incident_timeline_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_incident_timeline_entries_incidents_incident_id",
                        column: x => x.incident_id,
                        principalTable: "incidents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_correlation_id",
                table: "audit_entries",
                column: "correlation_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_occurred_at",
                table: "audit_entries",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_resource_type_resource_id_occurred_at",
                table: "audit_entries",
                columns: new[] { "resource_type", "resource_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_backup_snapshots_managed_event_instance_id_observed_at",
                table: "backup_snapshots",
                columns: new[] { "managed_event_instance_id", "observed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_backup_snapshots_managed_event_instance_id_provider_referen",
                table: "backup_snapshots",
                columns: new[] { "managed_event_instance_id", "provider_reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_commercial_attribution_entries_correlation_id",
                table: "commercial_attribution_entries",
                column: "correlation_id");

            migrationBuilder.CreateIndex(
                name: "ix_commercial_attribution_entries_customer_account_id_recorded",
                table: "commercial_attribution_entries",
                columns: new[] { "customer_account_id", "recorded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_commercial_attribution_entries_deployment_id_evidence_type_",
                table: "commercial_attribution_entries",
                columns: new[] { "deployment_id", "evidence_type", "attribution_reference", "effective_at" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_accounts_partner_account_id_external_reference",
                table: "customer_accounts",
                columns: new[] { "partner_account_id", "external_reference" },
                unique: true,
                filter: "external_reference IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_customer_accounts_partner_account_id_status",
                table: "customer_accounts",
                columns: new[] { "partner_account_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_event_deployments_customer_account_id_display_name",
                table: "event_deployments",
                columns: new[] { "customer_account_id", "display_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_event_deployments_infrastructure_connection_id_status",
                table: "event_deployments",
                columns: new[] { "infrastructure_connection_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_idempotency_records_expires_at",
                table: "idempotency_records",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_idempotency_records_route_actor_id_key",
                table: "idempotency_records",
                columns: new[] { "route", "actor_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_incident_timeline_entries_incident_id_occurred_at",
                table: "incident_timeline_entries",
                columns: new[] { "incident_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_customer_account_id_status_updated_at",
                table: "incidents",
                columns: new[] { "customer_account_id", "status", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_deployment_id",
                table: "incidents",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_incidents_managed_event_instance_id_status",
                table: "incidents",
                columns: new[] { "managed_event_instance_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_connections_partner_account_id_team_reference",
                table: "infrastructure_connections",
                columns: new[] { "partner_account_id", "team_reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_connections_status_last_validated_at",
                table: "infrastructure_connections",
                columns: new[] { "status", "last_validated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_instance_snapshots_managed_event_instance_id_observed_at",
                table: "instance_snapshots",
                columns: new[] { "managed_event_instance_id", "observed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_machine_credential_metadata_managed_event_instance_id_direc",
                table: "machine_credential_metadata",
                columns: new[] { "managed_event_instance_id", "direction" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_machine_credential_metadata_status_expires_at",
                table: "machine_credential_metadata",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_managed_event_instances_deployment_id",
                table: "managed_event_instances",
                column: "deployment_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_managed_event_instances_registration_state_trust_state",
                table: "managed_event_instances",
                columns: new[] { "registration_state", "trust_state" });

            migrationBuilder.CreateIndex(
                name: "ix_operation_attempts_provisioning_operation_id_number",
                table: "operation_attempts",
                columns: new[] { "provisioning_operation_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_aggregate_type_aggregate_id",
                table: "outbox_messages",
                columns: new[] { "aggregate_type", "aggregate_id" });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_dedup",
                table: "outbox_messages",
                columns: new[] { "aggregate_type", "aggregate_id", "event_type", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_worker_poll",
                table: "outbox_messages",
                columns: new[] { "status", "next_retry_at", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_partner_accounts_status",
                table: "partner_accounts",
                column: "status",
                unique: true,
                filter: "status = 'Active'");

            migrationBuilder.CreateIndex(
                name: "ix_provisioning_operations_deployment_id_kind_desired_state_ve",
                table: "provisioning_operations",
                columns: new[] { "deployment_id", "kind", "desired_state_version" });

            migrationBuilder.CreateIndex(
                name: "ix_provisioning_operations_status_lease_expires_at_created_at",
                table: "provisioning_operations",
                columns: new[] { "status", "lease_expires_at", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_registration_challenges_deployment_id",
                table: "registration_challenges",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_registration_challenges_expires_at",
                table: "registration_challenges",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_registration_challenges_managed_event_instance_id",
                table: "registration_challenges",
                column: "managed_event_instance_id",
                unique: true,
                filter: "status = 'Active'");

            migrationBuilder.CreateIndex(
                name: "ix_support_grants_customer_account_id_status_expires_at",
                table: "support_grants",
                columns: new[] { "customer_account_id", "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_support_grants_managed_event_instance_id_status_expires_at",
                table: "support_grants",
                columns: new[] { "managed_event_instance_id", "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_support_grants_partner_account_id",
                table: "support_grants",
                column: "partner_account_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_entries");

            migrationBuilder.DropTable(
                name: "backup_snapshots");

            migrationBuilder.DropTable(
                name: "commercial_attribution_entries");

            migrationBuilder.DropTable(
                name: "idempotency_records");

            migrationBuilder.DropTable(
                name: "incident_timeline_entries");

            migrationBuilder.DropTable(
                name: "instance_snapshots");

            migrationBuilder.DropTable(
                name: "machine_credential_metadata");

            migrationBuilder.DropTable(
                name: "operation_attempts");

            migrationBuilder.DropTable(
                name: "outbox_messages");

            migrationBuilder.DropTable(
                name: "registration_challenges");

            migrationBuilder.DropTable(
                name: "support_grants");

            migrationBuilder.DropTable(
                name: "incidents");

            migrationBuilder.DropTable(
                name: "provisioning_operations");

            migrationBuilder.DropTable(
                name: "managed_event_instances");

            migrationBuilder.DropTable(
                name: "event_deployments");

            migrationBuilder.DropTable(
                name: "customer_accounts");

            migrationBuilder.DropTable(
                name: "infrastructure_connections");

            migrationBuilder.DropTable(
                name: "partner_accounts");
        }
    }
}

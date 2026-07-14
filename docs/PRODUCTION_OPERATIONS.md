<!-- ABOUTME: Defines production deployment, recovery, rotation, reconciliation, and upgrade procedures. -->
<!-- ABOUTME: Separates implemented operator steps from the destructive and live exercises reserved for R10. -->

# Production Operations

Last Updated: 2026-07-13 Europe/Brussels

## Scope and authority

This runbook operates the private Control Plane itself. Coolify executes container, proxy, TLS, deployment, and provider backup actions. Public ISLAMU Event owns its realm baseline, deployment mode, tenants, administrators, business state, and application consistency checks.

The Control Plane never imports or replaces the public Event realm. `docker/keycloak/provision-control-plane-client.sh` is an additive private extension applied to an already healthy realm. It owns only the named Control Plane clients, scopes, mappers, and operator role.

Commands below assume:

```bash
set -euo pipefail
export CONTROL_PLANE_REPO=/home/amir/ISLAMU/Github/Event-Control-Plane
export CONTROL_PLANE_ENV_FILE=/run/secrets/event-control-plane.env
export CONTROL_PLANE_API_PUBLIC_URL=https://control-plane-api.example
export CONTROL_PLANE_BLAZOR_PUBLIC_URL=https://control-plane.example
cd "$CONTROL_PLANE_REPO"
```

Create `CONTROL_PLANE_ENV_FILE` outside the repository with mode `0600`, using `.env.example` only as a key inventory. Never commit the populated file or pass secrets as Docker build arguments.

## Production artifacts

| Artifact | Responsibility |
|---|---|
| `compose.production.yaml` | PostgreSQL, additive Keycloak job, one-shot migrator, API/workers, Blazor, volumes, health, and dependency ordering |
| `src/Event.ControlPlane.API/Dockerfile` | API plus operation, callback, and registration-cleanup workers |
| `src/Event.ControlPlane.Blazor/Dockerfile` | Interactive Server BFF with opaque persisted sessions |
| `src/Event.ControlPlane.MigrationService/Dockerfile` | One-shot EF Core migrator with PostgreSQL advisory lock |
| `docker/keycloak/Dockerfile.provisioner` | One-shot private Keycloak realm extension |
| `docker/production-validation/Dockerfile` | Networkless fail-fast validation of production URLs, secrets, and partner binding |
| `docker/healthcheck.sh` | Container-local `/alive` or `/health` probe |

API and Blazor images use pinned .NET 10 SDK/runtime digests, locked restore, non-root `$APP_UID`, public application port `8080`, a read-only-compatible root filesystem, and explicit writable mounts. The API also binds internal management port `9090`; `/metrics` returns `404` on `8080`. The migration image is also non-root and read-only-compatible. PostgreSQL is the only bundled stateful infrastructure service.

The required startup graph is:

```text
production input validation -> existing core realm -> additive private provisioner --+
production input validation -> PostgreSQL healthy -> one-shot migrator ---------------+-> API ready -> Blazor ready
```

`/alive` is process liveness. `/health` is dependency readiness and returns `503` when PostgreSQL/schema, protected storage, required Coolify connectivity, worker heartbeat, or OIDC metadata is unavailable. API-hosted workers start with the API but do not claim durable work until their dependency readiness gate passes.

On `SIGTERM`, the host has a two-minute shutdown timeout and an in-flight provider attempt receives at most 115 seconds of drain time. Compose allows two minutes and thirty seconds before forced termination. This bounds shutdown and preserves the operation checkpoint for ambiguity-safe reconciliation; it does not guarantee that a remote provider call completes.

The one-shot migrator exits nonzero on failure, timeout, or cancellation. API startup therefore remains blocked unless schema migration and partner-account reconciliation finish successfully.

## Coolify bootstrap

1. Create a Coolify project and production environment dedicated to the Control Plane.
2. Add this repository as a Docker Compose application using `compose.production.yaml`.
3. Load every required variable from the deployment secret store. Do not paste values into the repository or image build configuration.
4. Configure two HTTPS routes:
   - `CONTROL_PLANE_API_HOST` -> `control-plane-api:8080`;
   - `CONTROL_PLANE_BLAZOR_HOST` -> `control-plane-blazor:8080`.
5. Set `CONTROL_PLANE_TRUSTED_PROXY_NETWORK` to the narrow Coolify proxy network actually forwarding requests. Do not use `0.0.0.0/0` or `::/0`.
6. Make the existing Keycloak Admin API reachable from the Compose network. Use a short-lived least-privilege service-account credential in `KEYCLOAK_ADMIN_CLIENT_ID` and `KEYCLOAK_ADMIN_CLIENT_SECRET`.
7. Attach the deployment-owned Prometheus or OpenTelemetry collector to the internal `event-control-plane_control-plane-monitoring` network and scrape `http://control-plane-api:9090/metrics`. Do not create a Coolify domain, port mapping, or proxy route for `9090`; the only public API upstream is `control-plane-api:8080`.
8. Verify the fully rendered Compose model before deployment:

```bash
set -euo pipefail
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml config --quiet
```

Use `--quiet`; rendered Compose output contains resolved environment values and must not be stored as an artifact.

9. Build and start the graph:

```bash
set -euo pipefail
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml build --pull
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml up --detach --wait
```

10. Confirm the one-shot services exited `0`, then confirm both public readiness endpoints return `200` through Coolify HTTPS:

```bash
set -euo pipefail
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml ps --all
curl --fail --silent --show-error "$CONTROL_PLANE_API_PUBLIC_URL/health"
curl --fail --silent --show-error "$CONTROL_PLANE_BLAZOR_PUBLIC_URL/health"
test "$(curl --silent --output /dev/null --write-out '%{http_code}' \
  "$CONTROL_PLANE_API_PUBLIC_URL/metrics")" = "404"
```

The Compose deployment does not include a Keycloak server, Docker engine, Event stack, telemetry database, backup engine, or reverse proxy. Those remain external systems owned by the operator/Coolify.

## Persistent state inventory

| State | Compose volume | Restore coupling |
|---|---|---|
| Control Plane PostgreSQL | `control-plane-postgres` | Authoritative database; restore before application state |
| API Data Protection keys | `control-plane-data-protection-keys` | Must match protected credential files |
| Connector, machine, callback, registration ciphertext | `control-plane-credentials` | Must match API keys and database references |
| BFF Data Protection keys | `control-plane-bff-data-protection-keys` | Must match any restored BFF sessions |
| Opaque BFF sessions | `control-plane-bff-sessions` | May be discarded intentionally to force reauthentication |

Back up the API key and credential volumes at the same recovery point as PostgreSQL. Back up BFF keys and sessions together. Encrypt backups outside the container host and preserve numeric ownership/mode metadata.

## Coordinated recovery-set backup and restore

### Backup procedure

The database, API Data Protection keys, protected credentials, BFF key ring, and BFF sessions form one recovery set. Stop Blazor and the API-hosted workers before the database dump and keep them stopped through every archive and checksum. If any command fails, `set -e` leaves them stopped for operator investigation.

```bash
set -euo pipefail
umask 077
compose=(docker compose --env-file "$CONTROL_PLANE_ENV_FILE" --file compose.production.yaml)
backup_dir="/secure-backups/control-plane-$(date -u +%Y%m%dT%H%M%SZ)"
mkdir "$backup_dir"

"${compose[@]}" stop control-plane-blazor control-plane-api
running="$("${compose[@]}" ps --status running --services)"
if printf '%s\n' "$running" | grep -Eq '^(control-plane-api|control-plane-blazor)$'; then
  printf 'API or Blazor is still running; backup aborted.\n' >&2
  exit 1
fi

"${compose[@]}" exec --no-TTY postgres \
  sh -ec 'pg_dump --format=custom --no-owner --no-acl --username="$POSTGRES_USER" "$POSTGRES_DB"' \
  > "$backup_dir/control-plane.dump"
"${compose[@]}" images > "$backup_dir/images.txt"
"${compose[@]}" exec --no-TTY postgres sh -ec \
  'psql --tuples-only --no-align --username="$POSTGRES_USER" --dbname="$POSTGRES_DB" --command="SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\";"' \
  > "$backup_dir/migrations.txt"

while IFS=: read -r volume archive; do
  docker run --rm --read-only \
    --volume "$volume:/source:ro" \
    --volume "$backup_dir:/backup" \
    busybox:1.37.0 tar -C /source -czpf "/backup/$archive" .
done <<'VOLUMES'
event-control-plane_control-plane-data-protection-keys:api-data-protection-keys.tgz
event-control-plane_control-plane-credentials:api-credentials.tgz
event-control-plane_control-plane-bff-data-protection-keys:bff-data-protection-keys.tgz
event-control-plane_control-plane-bff-sessions:bff-sessions.tgz
VOLUMES

(cd "$backup_dir" && sha256sum ./* > SHA256SUMS)
"${compose[@]}" up --detach --wait --no-deps control-plane-api
"${compose[@]}" up --detach --wait --no-deps control-plane-blazor
```

Do not restart early. `images.txt`, `migrations.txt`, the dump, all four archives, and `SHA256SUMS` must exist before API and Blazor restart.

### Restore procedure

Set `CONTROL_PLANE_RECOVERY_SET` to the selected directory. The procedure verifies the complete set before changing live state, creates a quarantine dump/archive of current state, removes and recreates each application volume, asserts every replacement is empty, restores the paired artifacts, then applies forward migrations. API and Blazor remain stopped on any failure.

```bash
set -euo pipefail
umask 077
: "${CONTROL_PLANE_RECOVERY_SET:?set CONTROL_PLANE_RECOVERY_SET to a recovery-set directory}"
compose=(docker compose --env-file "$CONTROL_PLANE_ENV_FILE" --file compose.production.yaml)
backup_dir="$CONTROL_PLANE_RECOVERY_SET"
quarantine_dir="/secure-backups/control-plane-quarantine-$(date -u +%Y%m%dT%H%M%SZ)"

(cd "$backup_dir" && sha256sum --check SHA256SUMS)
mkdir "$quarantine_dir"
"${compose[@]}" stop control-plane-blazor control-plane-api
running="$("${compose[@]}" ps --status running --services)"
if printf '%s\n' "$running" | grep -Eq '^(control-plane-api|control-plane-blazor)$'; then
  printf 'API or Blazor is still running; restore aborted.\n' >&2
  exit 1
fi

"${compose[@]}" exec --no-TTY postgres \
  sh -ec 'pg_dump --format=custom --no-owner --no-acl --username="$POSTGRES_USER" "$POSTGRES_DB"' \
  > "$quarantine_dir/pre-restore-control-plane.dump"
while IFS=: read -r logical volume archive; do
  docker run --rm --read-only \
    --volume "$volume:/source:ro" \
    --volume "$quarantine_dir:/backup" \
    busybox:1.37.0 tar -C /source -czpf "/backup/$archive" .
done <<'VOLUMES'
control-plane-data-protection-keys:event-control-plane_control-plane-data-protection-keys:api-data-protection-keys.tgz
control-plane-credentials:event-control-plane_control-plane-credentials:api-credentials.tgz
control-plane-bff-data-protection-keys:event-control-plane_control-plane-bff-data-protection-keys:bff-data-protection-keys.tgz
control-plane-bff-sessions:event-control-plane_control-plane-bff-sessions:bff-sessions.tgz
VOLUMES
(cd "$quarantine_dir" && sha256sum ./* > SHA256SUMS)

"${compose[@]}" rm --force --stop control-plane-blazor control-plane-api
while IFS=: read -r logical volume archive; do
  docker volume rm "$volume"
  docker volume create \
    --label com.docker.compose.project=event-control-plane \
    --label "com.docker.compose.volume=$logical" \
    "$volume" >/dev/null
  docker run --rm --read-only --volume "$volume:/target" \
    busybox:1.37.0 sh -ec '[ -z "$(ls -A /target)" ]'
  docker run --rm --read-only \
    --volume "$volume:/target" \
    --volume "$backup_dir:/backup:ro" \
    busybox:1.37.0 tar -C /target -xzpf "/backup/$archive"
done <<'VOLUMES'
control-plane-data-protection-keys:event-control-plane_control-plane-data-protection-keys:api-data-protection-keys.tgz
control-plane-credentials:event-control-plane_control-plane-credentials:api-credentials.tgz
control-plane-bff-data-protection-keys:event-control-plane_control-plane-bff-data-protection-keys:bff-data-protection-keys.tgz
control-plane-bff-sessions:event-control-plane_control-plane-bff-sessions:bff-sessions.tgz
VOLUMES

"${compose[@]}" exec --no-TTY postgres sh -ec \
  'dropdb --if-exists --force --username="$POSTGRES_USER" "$POSTGRES_DB" && createdb --username="$POSTGRES_USER" "$POSTGRES_DB"'
cat "$backup_dir/control-plane.dump" | \
  "${compose[@]}" exec --no-TTY postgres sh -ec \
    'pg_restore --exit-on-error --no-owner --no-acl --username="$POSTGRES_USER" --dbname="$POSTGRES_DB"'
"${compose[@]}" run --rm control-plane-migrationservice
"${compose[@]}" up --detach --wait --no-deps control-plane-api
"${compose[@]}" up --detach --wait --no-deps control-plane-blazor
```

Do not restore into a live API, extract over a non-empty volume, bypass migration refusal guards, or delete the quarantine set until post-restore validation succeeds.

## Data Protection, credentials, and BFF session recovery

Use only the coordinated procedure above. Restore API keys, API credentials, and PostgreSQL from the same recovery point. Restore BFF keys and sessions together, or intentionally restore neither BFF archive and require every operator to sign in again. Never restore session ciphertext without its key ring, copy credential files between Control Plane installations, extract into a non-empty volume, or rotate Data Protection application names.

After restore, confirm files remain owned and writable only by the container application UID. A missing API key ring makes connector, machine, callback, and registration ciphertext unrecoverable; do not delete the referenced database metadata or invent replacement plaintext.

## Keycloak outage and additive provisioner recovery

During a Keycloak outage, readiness becomes unhealthy and new authentication fails. Do not add a local bypass login, weaken JWT validation, import the development realm, or reimport the public realm.

1. Stop new deployments and high-risk operations.
2. Restore the Keycloak service/database through the identity-provider runbook.
3. Verify the existing public Event realm and its core clients before applying private resources.
4. Rerun only the additive private provisioner:

```bash
set -euo pipefail
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml run --rm keycloak-control-plane-provisioner
```

5. Confirm the job exits `0`, API `/health` returns `200`, operator login works, and a partner client-credentials token has only its expected scopes.

The provisioner is convergent. It removes every inherited default/optional scope association from the partner machine client before attaching exactly the four private onboarding/customer scopes; it does not alter human/public clients. It must never create/delete a realm, import `realm-export.json`, assign users, grant the operator role automatically, or expose bootstrap credentials to API/Blazor.

## Coolify token rotation, revocation, and IP allowlist

Use a team-scoped token with the smallest declared permissions. Ordinary inventory needs `read`; lifecycle dispatch needs `deploy`; provisioning reconciliation needs `read:sensitive`; use `write` only for approved create/configure steps. `root` is unsupported.

Rotation order:

1. Create a replacement token for the same Coolify team.
2. Restrict its API allowlist to the actual API container/host egress addresses.
3. In the Control Plane connection screen, follow the HAL `rotate-credential` action and submit the replacement plus its exact permission declaration. The handler validates before swapping references and preserves the known-good credential on validation failure.
4. Run connection validation and one read-only discovery action.
5. Revoke the old token in Coolify only after the new token is active.
6. Inspect provider errors and operation incidents for unexpected authorization failures.

For emergency compromise, revoke the token in Coolify first, then follow the Control Plane connection `revoke` action. Revocation deletes the local ciphertext and is terminal for that connection. Do not put a Coolify token into Compose variables, logs, support artifacts, browser storage, or direct database updates.

## Registration and directional credential recovery

For a pending instance with an expired or exhausted registration challenge, allow `RegistrationChallengeCleanupWorker` to finish ciphertext cleanup, then follow `issue-registration-challenge` when HAL advertises it. Inject the returned values only into the selected Event service and allow Event to complete the retry-safe registration callback.

For an already registered instance, current v1 has no coordinated private endpoint that atomically rotates both directional credentials and their metadata. The public Event endpoint `/api/management/credentials/rotate` changes only Event's inbound Control-Plane-to-Event hash. Calling it alone would split trust and is not a recovery procedure.

If registered credential material is lost or corrupted:

1. disable lifecycle/onboarding execution and retain the incident/audit evidence;
2. restore PostgreSQL plus the matching API Data Protection key and credential volumes from one recovery point;
3. verify status refresh before resuming workers;
4. if no consistent backup exists, keep the instance fail-closed and schedule a release with a coordinated re-registration/rotation workflow.

Event's `DELETE /api/management/credentials` is containment, not repair. It revokes managed trust; do not use it unless operations must be stopped and a supported re-registration path is available.

## Failed or ambiguous provisioning

Provider mutations are checkpointed before dispatch and are never blindly replayed after an unknown response.

1. Read the onboarding order, event timeline, current operation, attempts, `CurrentStep`, `ReconciliationStatus`, and terminal error through their API/HAL resources.
2. Use the stored safe Coolify deep link to inspect exact project/environment/service UUIDs and current provider state.
3. If the operation reports an ambiguous provider effect, do not press retry, repeat the Coolify action, attach a name-matched resource, or delete anything.
4. Compare only exact stored provider references and ownership provenance. Pre-existing resources are never compensation targets.
5. Resume only through an advertised HAL action after state is reconciled. If no action exists, leave the operation `Drifted`/failed, preserve its incident, and escalate with the correlation and operation IDs.
6. For a prepared registration challenge whose parent order terminated, wait for cleanup completion before attempting a new onboarding order.

Never repair operation, outbox, callback, registration, provider-binding, or incident rows with direct SQL.

## Corrective migrations and downgrade refusal

Before every schema change:

1. take PostgreSQL and matching protected-state backups;
2. generate and review idempotent SQL from the exact release;
3. read every migration guard in release order;
4. run the one-shot migration image before API/Blazor.

For offline review from the repository:

```bash
set -euo pipefail
: "${CONTROL_PLANE_DB_CONNECTION_STRING:?set a review-only database connection string}"
dotnet tool restore
dotnet tool run dotnet-ef migrations script --idempotent \
  --project src/Event.ControlPlane.Persistence/Event.ControlPlane.Persistence.csproj \
  --startup-project src/Event.ControlPlane.API/Event.ControlPlane.API.csproj \
  --output /secure-review/control-plane-idempotent.sql
```

A refusal is an operator decision point, not an error to bypass. Classify/reconcile legacy rows explicitly or deploy a new corrective migration. Never edit an applied migration, remove a guard, or guess hashes/ownership.

Downgrade guards protect evidence that an older model cannot represent. Prefer rolling application images forward over schema downgrade. If the previous application is incompatible with the migrated schema, restore the complete pre-upgrade PostgreSQL and protected-state recovery set; do not force migration `Down`.

## Version compatibility, upgrade, and rollback

### Control Plane upgrade

1. Verify the release supports the deployed PostgreSQL, Keycloak, Coolify, and Event management API versions.
2. Record current API/Blazor/migrator/provisioner image digests and migration list.
3. Back up PostgreSQL and protected volumes.
4. Build/pull the new images without changing mutable `latest` references in the deployment record.
5. Run the additive Keycloak provisioner.
6. Run the one-shot migrator and stop on any guard refusal.
7. Start API and wait for `/health`; then start Blazor and verify login/status.
8. The operation, callback, and cleanup workers start with API but their claim gates remain closed until required readiness checks pass; there is no manual enable step.

For a Compose-managed upgrade, make that order explicit instead of relying on an already-exited one-shot container:

```bash
set -euo pipefail
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml stop control-plane-blazor control-plane-api
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml build --pull
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml up --detach --wait postgres
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml run --rm keycloak-control-plane-provisioner
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml run --rm control-plane-migrationservice
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml up --detach --wait --no-deps control-plane-api
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml up --detach --wait --no-deps control-plane-blazor
```

Application rollback is permitted only when the prior binaries support the current schema. Otherwise restore the entire pre-upgrade recovery set. Never roll back only the database or only the Data Protection/credential volumes.

### Managed Event upgrade

The Control Plane currently reads Event preflight/postflight compatibility evidence but does not execute an Event upgrade. Use public Event administration and Coolify for the actual change. Stop if preflight reports incompatible management API, deployment-mode drift, expired credentials, incomplete bootstrap, or unhealthy readiness. After Coolify/Event completes, refresh managed-instance status and require fresh healthy postflight evidence before resolving the incident.

## Telemetry dashboards and alerts

Send OTLP to the deployment-owned collector through `OTEL_EXPORTER_OTLP_ENDPOINT`. Attach that collector to `event-control-plane_control-plane-monitoring` in Coolify and use this Prometheus target:

```yaml
scrape_configs:
  - job_name: event-control-plane-api
    metrics_path: /metrics
    static_configs:
      - targets:
          - control-plane-api:9090
```

Port `9090` is an internal management listener and has no Coolify public route or host port. `/metrics` on public API port `8080` returns `404`; the bootstrap check above asserts that property. Logs remain structured console output for Coolify/collector routing. The Control Plane does not bundle a telemetry database.

Create one operations dashboard and route alerts using this catalog:

| Area | Signal | Alert condition | First response |
|---|---|---|---|
| API/Blazor | `/alive`, HTTP rate/error/duration | liveness fails or sustained 5xx/latency | inspect container exit/restart and correlated logs |
| OIDC | `/health`, OIDC health-check logs, outbound spans | readiness fails on discovery/JWKS | follow Keycloak outage procedure; no bypass login |
| PostgreSQL/schema | `/health`, Npgsql spans/errors | connection or pending migration makes readiness fail | stop workers; inspect PostgreSQL and migrator exit |
| Migration | one-shot container exit/log | non-zero exit or timeout | keep API/Blazor stopped; review guard and corrective migration |
| Operation worker | structured iteration errors, operation age/state | repeated iteration error, oldest due operation beyond SLO, terminal failure surge | inspect exact operation/attempt and provider state; never replay ambiguity |
| Callback worker | delivery status and dead-letter HAL | dead-letter count/age above zero or repeated endpoint rejection | inspect subscription/delivery and contact partner with event ID only |
| Registration cleanup | cleanup incidents/backlog/age | pending/failed cleanup past challenge lifetime | keep affected order blocked; restore credential store if inaccessible |
| Provider | outbound Coolify spans/status/latency | 401/403, rate limit, timeout, latency SLO breach | validate token/capability/IP allowlist; do not retry mutations blindly |
| Event management | outbound Event spans and snapshots | stale/unhealthy/incompatible observation | use Event admin/deep link; do not mutate Event database |
| Incidents | managed-instance incident list/timeline | new unresolved critical or increasing unresolved age | follow incident code to provider/Event/callback/cleanup runbook |
| Credential storage | startup/read/write failures | API cannot open key or credential directory | stop API; restore paired key/credential backup |

Use low-cardinality service, route, status, operation-kind, step, provider-action, and outcome dimensions. Never label metrics with customer names, UUIDs, URLs, correlation IDs, exception text, or secrets. Use correlation/operation IDs only in logs and traces.

## R10 exercise ledger

The procedures above are implemented documentation, not evidence that destructive/live drills ran. R10 must record dates, environment, image digests, backup hashes, commands, expected/actual outcomes, cleanup, and operator sign-off for:

- Compose/Coolify build, startup ordering, readiness, `SIGTERM` drain, and read-only filesystem operation;
- PostgreSQL backup/restore and migration from a restored older snapshot;
- paired API Data Protection/credential restore and BFF key/session restore or intentional session invalidation;
- Keycloak outage, database restore, additive provisioner convergence, human login, and partner token denial matrix;
- Coolify token rotation, IP allowlist, old-token revocation, and emergency connection revocation;
- registration challenge expiry/cleanup and a coordinated directional-credential recovery release when implemented;
- provider timeout/crash ambiguity at every representative dedicated-provisioning step with no duplicate resources;
- corrective migration refusal and full recovery-set rollback;
- compatible Event preflight/upgrade/postflight and incompatible rollback refusal;
- dashboard/alert firing for API, OIDC, DB, migration, workers, backlog age/failures, provider latency, incidents, callback dead letters, and cleanup backlog;
- secret canary absence from images, Compose output, browser, PostgreSQL, protected volumes, logs, traces, metrics, health, OpenAPI, and support artifacts.

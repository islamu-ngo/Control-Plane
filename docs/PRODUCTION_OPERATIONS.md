<!-- ABOUTME: Defines production deployment, recovery, rotation, reconciliation, and upgrade procedures. -->
<!-- ABOUTME: Separates implemented operator steps from the destructive and live exercises reserved for R10. -->

# Production Operations

Last Updated: 2026-10-18 Europe/Brussels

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

Create `CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE` outside the repository with numeric owner `1654`, group `65532`, and mode `0440`. These are the pinned API owner and networkless-validator group; another unprivileged UID/GID cannot read the file. This numeric contract assumes native rootful Linux Docker without user-namespace remapping; rootless Docker, `userns-remap`, and ownership-translating desktop transports are not production-compatible with this Compose contract. Compose file secrets are bind mounts, so their long-syntax `uid`, `gid`, and `mode` fields are not portable and are intentionally absent. It is the only supported source for `secret://` values used by the Event stack manifest builder; any payload value supplied through environment, command-line, or another configuration provider blocks startup instead of merging with the file. The file must be at most 256 KiB, contain only one `DeploymentSecrets` object, use safe ASCII object keys, and have string leaves. A reference such as `secret://database/primary` resolves this bounded object:

```json
{
  "DeploymentSecrets": {
    "database": {
      "primary": {
        "runtimeUsername": "event_runtime",
        "runtimePassword": "independent-runtime-secret",
        "migratorUsername": "event_migrator",
        "migratorPassword": "independent-migrator-secret",
        "database": "managed-secret-value"
      }
    }
  }
}
```

This is a breaking development payload contract: the old `username`/`password` pair is insufficient. Runtime and migrator names and passwords must differ. Values must not contain NUL or surrounding whitespace: Event trims them, while PostgreSQL initialization uses literal values. Reject mismatched inputs rather than silently rewriting credentials. The managed manifest explicitly selects Event's `Environment` secret provider; only the API receives `Database:Runtime` credentials, only the migration job receives `Database:Migrator` credentials, and the UI receives no database configuration. Plaintext exists only in the transient protected provider submission, never Compose or diagnostics.

**Managed bootstrap remains unproven and provision/redeploy remain disabled** by the [compatibility gate](VERSION_COMPATIBILITY.md). The current PostgreSQL graph initializes the migrator as its bootstrap administrator; it does not provision or grant the separate runtime login. Do not work around this with a shared login or broad grants: a reviewed Event-owned role/bootstrap contract and disposable startup/least-privilege proof are still required. `TlsMode=Prefer` matches the bundled internal PostgreSQL transport; it is not a claim of encrypted external database transport. Erasure authority, provider selection and registration also require their separately tracked acceptance evidence.

Prepare a newly written source before Compose can observe it, then atomically replace the active file. The protected parent and candidate creation require host privilege; the candidate begins as mode `0600` and is never group/world readable before its final ownership and `0440` mode are applied:

```bash
set -euo pipefail
: "${CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE:?set an absolute deployment-secret path}"
deployment_secret_parent="$(dirname -- "$CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE")"
test ! -L "$deployment_secret_parent"
canonical_parent="$(realpath -e -- "$deployment_secret_parent")"
test "$canonical_parent" = "$deployment_secret_parent"
parent_metadata="$(stat -c '%u:%a' "$deployment_secret_parent" 2>/dev/null)"
printf '%s\n' "$parent_metadata" | awk -F: '
  $1 != 0 { exit 1 }
  $2 !~ /^[0-7][0-7][0-7]$/ { exit 1 }
  {
    group = substr($2, 2, 1)
    other = substr($2, 3, 1)
    if (group == 2 || group == 3 || group == 6 || group == 7 ||
        other == 2 || other == 3 || other == 6 || other == 7) exit 1
  }
' || { printf 'Deployment secret requires a protected root-owned directory.\n' >&2; exit 1; }
test ! -L "$CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE"
if [ -e "$CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE" ]; then
  test -f "$CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE"
fi
deployment_secret_candidate="${CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE}.new"
sudo sh -c 'umask 077; set -C; : > "$1"' sh "$deployment_secret_candidate"
test ! -L "$deployment_secret_candidate"

# Write into the private candidate through the deployment secret manager, never through command arguments.
sudo chown 1654:65532 "$deployment_secret_candidate"
sudo chmod 0440 "$deployment_secret_candidate"
test "$(stat -c '%u:%g:%a' "$deployment_secret_candidate")" = '1654:65532:440'
sudo mv -fT "$deployment_secret_candidate" "$CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE"
test "$(stat -c '%u:%g:%a' "$CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE")" = '1654:65532:440'

compose=(
  docker compose
  --env-file "$CONTROL_PLANE_ENV_FILE"
  --file compose.production.yaml
)
"${compose[@]}" run --rm --no-deps production-environment-validation
"${compose[@]}" up --detach --wait --force-recreate control-plane-api
```

Compose mounts the file read-only into the networkless validator and API. The API reads it once at startup and never prints its path or values. Atomic replacement creates a new host inode, so `docker compose restart` is insufficient: an existing container can retain a bind mount to the old inode. The procedure above validates the replacement through a new networkless container, then force-recreates the API and waits for readiness. Malformed, missing, oversized, duplicate, non-string, unexpectedly shaped, or unreadable content blocks the replacement before the API is recreated.

## Production artifacts

| Artifact | Responsibility |
|---|---|
| `compose.production.yaml` | PostgreSQL, additive Keycloak job, immutable Cerbos validation/PDP, one-shot migrator, API/workers, Blazor, volumes, health, and dependency ordering |
| `deploy/coolify/control-plane-topologies.json` | Managed/external provider ownership blueprint bound to the single `mandatory-v1` runtime contract |
| `src/Event.ControlPlane.API/Dockerfile` | API plus operation, callback, and registration-cleanup workers |
| `src/Event.ControlPlane.Blazor/Dockerfile` | Interactive Server BFF with opaque persisted sessions |
| `src/Event.ControlPlane.MigrationService/Dockerfile` | One-shot EF Core migrator with PostgreSQL advisory lock |
| `src/Event.ControlPlane.Maintenance/Event.ControlPlane.Maintenance.csproj` | Offline-only audited final-Owner recovery executable |
| `docker/keycloak/Dockerfile.provisioner` | One-shot private Keycloak realm extension |
| `policies/cerbos/` and `docker/cerbos/cerbos.yaml` | Versioned private policy bundle and immutable disk-store configuration |
| `docker/production-validation/Dockerfile` | Networkless fail-fast validation of production URLs, secrets, and partner binding |
| `docker/healthcheck.sh` | Container-local `/alive` or `/health` probe |

API and Blazor images use pinned .NET 10 SDK/runtime digests, locked restore, non-root `$APP_UID`, public application port `8080`, a read-only-compatible root filesystem, and explicit writable mounts. The API also binds internal management port `9090`; `/metrics` returns `404` on `8080`. The migration image is also non-root and read-only-compatible. Cerbos is stateless, digest-pinned, and reads the release policy directory/configuration from read-only mounts. PostgreSQL is the only bundled stateful infrastructure service.

The required startup graph is:

```text
production input validation -> existing core realm -> additive private provisioner ----+
production input validation -> policy compile/tests -> Cerbos exact bundle healthy -----+-> API ready -> Blazor ready
production input validation -> PostgreSQL healthy -> one-shot migrator -----------------+
```

`/alive` is process liveness. `/health` is dependency readiness and returns `503` when PostgreSQL/schema, protected storage, worker heartbeat, OIDC metadata, or the exact Cerbos bundle is unavailable. A missing external Coolify connection and a Svix outage are `200 Degraded`: core reads remain available while provider-specific durable work is not claimed. An enabled invalid Coolify connection is unhealthy. Healthy output correlates `expectedPolicyBundleVersion` and `loadedPolicyBundleVersion`; a mismatch or deny from the expected-allow sentinel is unhealthy. API-hosted workers start with the API but claim only when every worker-specific dependency is individually healthy: operations require Coolify, webhook publications require Svix, and cleanup requires database plus protected storage.

On `SIGTERM`, the host has a two-minute shutdown timeout and an in-flight provider attempt receives at most 115 seconds of drain time. Compose allows two minutes and thirty seconds before forced termination. This bounds shutdown and preserves the operation checkpoint for ambiguity-safe reconciliation; it does not guarantee that a remote provider call completes.

The one-shot migrator exits nonzero on failure, timeout, cancellation, or Svix application mismatch/unavailability. It applies schema and partner-account reconciliation first, releases the PostgreSQL migration lock, then converges the stable partner Svix application through the protected credential path and persists only the opaque application reference. API startup therefore remains blocked unless all three steps finish successfully. Rerunning the job reuses the same partner UUID, Svix UID, idempotency key, and stored reference; never delete/reimport the Keycloak realm, edit mounted Cerbos policy, or replace a mismatched Svix mapping in place.

### Reproducible five-image release proof

Run this from the repository root with the production environment file described above and reachable production-equivalent PostgreSQL, Keycloak, Cerbos, and Svix dependencies. The unique project, tags, and volumes make cleanup exact; do not replace them with a global image or volume prune.

```bash
set -euo pipefail

run_id="$(date -u +%Y%m%d%H%M%S)-$$"
release_tag="task2-$run_id"
project="event-control-plane-task2-$run_id"
migration_keys="event-control-plane-task2-migration-keys-$run_id"
migration_credentials="event-control-plane-task2-migration-credentials-$run_id"
bff_keys="event-control-plane-task2-bff-keys-$run_id"
bff_sessions="event-control-plane-task2-bff-sessions-$run_id"
export CONTROL_PLANE_IMAGE_TAG="$release_tag"

api_image="event-control-plane-api:$release_tag"
blazor_image="event-control-plane-blazor:$release_tag"
migration_image="event-control-plane-migrationservice:$release_tag"
provisioner_image="event-control-plane-keycloak-provisioner:$release_tag"
validation_image="event-control-plane-production-validation:$release_tag"
images=(
  "$api_image"
  "$blazor_image"
  "$migration_image"
  "$provisioner_image"
  "$validation_image"
)
compose=(
  docker compose
  --project-name "$project"
  --env-file "$CONTROL_PLANE_ENV_FILE"
  --file compose.production.yaml
)

cleanup_release_proof() (
  set +e
  "${compose[@]}" down --volumes --remove-orphans
  docker volume rm \
    "$migration_keys" "$migration_credentials" "$bff_keys" "$bff_sessions"
  docker image rm "${images[@]}"
)

cleanup_complete=0

cleanup_once() {
  if (( cleanup_complete )); then
    return 0
  fi

  cleanup_complete=1
  cleanup_release_proof || true
}

handle_signal() {
  local status="$1"
  trap - EXIT INT TERM
  cleanup_once
  exit "$status"
}

trap cleanup_once EXIT
trap 'handle_signal 130' INT
trap 'handle_signal 143' TERM

docker build --pull --no-cache \
  --file src/Event.ControlPlane.API/Dockerfile \
  --tag "$api_image" .
docker build --pull --no-cache \
  --file src/Event.ControlPlane.Blazor/Dockerfile \
  --tag "$blazor_image" .
docker build --pull --no-cache \
  --file src/Event.ControlPlane.MigrationService/Dockerfile \
  --tag "$migration_image" .
docker build --pull --no-cache \
  --file docker/keycloak/Dockerfile.provisioner \
  --tag "$provisioner_image" .
docker build --pull --no-cache \
  --file docker/production-validation/Dockerfile \
  --tag "$validation_image" .

assert_image_contract() {
  local image="$1"
  local expected_health="$2"
  local user health
  user="$(docker image inspect --format '{{.Config.User}}' "$image")"
  case "${user%%:*}" in
    ""|0|root)
      printf 'Image has a root or unspecified final user: %s\n' "$image" >&2
      return 1
      ;;
  esac
  health="$(docker image inspect \
    --format '{{if .Config.Healthcheck}}yes{{else}}no{{end}}' "$image")"
  test "$health" = "$expected_health"
}

assert_image_contract "$api_image" yes
assert_image_contract "$blazor_image" yes
assert_image_contract "$migration_image" no
assert_image_contract "$provisioner_image" no
assert_image_contract "$validation_image" no

docker volume create "$migration_keys"
docker volume create "$migration_credentials"
docker volume create "$bff_keys"
docker volume create "$bff_sessions"

docker run --rm --read-only \
  --tmpfs /tmp:rw,noexec,nosuid,size=64m \
  --volume "$migration_keys:/var/lib/event-control-plane/data-protection-keys" \
  --volume "$migration_credentials:/var/lib/event-control-plane/credentials" \
  --entrypoint /bin/sh "$migration_image" -ec '
    test "$(id -u)" -ne 0
    touch /var/lib/event-control-plane/data-protection-keys/.write-probe
    touch /var/lib/event-control-plane/credentials/.write-probe
    rm /var/lib/event-control-plane/data-protection-keys/.write-probe
    rm /var/lib/event-control-plane/credentials/.write-probe
  '
docker run --rm --read-only \
  --tmpfs /tmp:rw,noexec,nosuid,size=64m \
  --volume "$bff_keys:/var/lib/event-control-plane/bff-data-protection-keys" \
  --volume "$bff_sessions:/var/lib/event-control-plane/bff-sessions" \
  --entrypoint /bin/sh "$blazor_image" -ec '
    test "$(id -u)" -ne 0
    touch /var/lib/event-control-plane/bff-data-protection-keys/.write-probe
    touch /var/lib/event-control-plane/bff-sessions/.write-probe
    rm /var/lib/event-control-plane/bff-data-protection-keys/.write-probe
    rm /var/lib/event-control-plane/bff-sessions/.write-probe
  '
for image in "$api_image" "$provisioner_image" "$validation_image"; do
  docker run --rm --read-only \
    --tmpfs /tmp:rw,noexec,nosuid,size=64m \
    --entrypoint /bin/sh "$image" -ec 'test "$(id -u)" -ne 0'
done

"${compose[@]}" config --quiet
"${compose[@]}" up --detach --no-build --wait --wait-timeout 300

for service in \
  production-environment-validation \
  keycloak-control-plane-provisioner \
  control-plane-migrationservice; do
  container_id="$("${compose[@]}" ps --all --quiet "$service")"
  test -n "$container_id"
  test "$(docker inspect --format '{{.State.ExitCode}}' "$container_id")" = 0
done
for service in control-plane-api control-plane-blazor; do
  container_id="$("${compose[@]}" ps --all --quiet "$service")"
  test -n "$container_id"
  test "$(docker inspect --format '{{.State.Health.Status}}' "$container_id")" = healthy
done
```

The migration probe must be the first writer to its uniquely named volumes. The full Compose run then creates another fresh, project-scoped state set and executes the real one-shot entrypoints before API and Blazor health can become `healthy`. The exit trap removes only this proof's project, volumes, and five tagged images.

## Coolify bootstrap

1. Create a Coolify project and production environment dedicated to the Control Plane.
2. Add this repository as a Docker Compose application using `compose.production.yaml`.
3. Load every required variable from the deployment secret store, including the absolute `CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE` path. Do not paste values into the repository or image build configuration.
4. Configure two HTTPS routes:
   - `CONTROL_PLANE_API_HOST` -> `control-plane-api:8080`;
   - `CONTROL_PLANE_BLAZOR_HOST` -> `control-plane-blazor:8080`.
5. Set `CONTROL_PLANE_TRUSTED_PROXY_NETWORK` to the narrow Coolify proxy network actually forwarding requests. IPv4 prefixes must be `/16` or narrower and remain inside loopback or RFC1918 space; IPv6 prefixes must be `/64` or narrower and remain loopback or ULA. Wildcard/public/malformed networks, duplicate runtime entries, wildcard hosts, and public-URL/host mismatches fail before network access.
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

### Managed and external provider ownership

Review `deploy/coolify/control-plane-topologies.json` before creating the Coolify resources. The `managed` definition permits the deployment owner to operate PostgreSQL, Keycloak, Cerbos, and Svix beside the Control Plane. The `external` definition connects those dependencies from separately operated infrastructure. Coolify remains external in both definitions.

Both definitions use runtime contract `mandatory-v1`. Do not alter API/Blazor configuration keys, fixed Keycloak clients/scopes, Cerbos bundle `20260715_1`, Svix application/event identity, migration ordering, or worker semantics to express ownership. There is no provider-mode environment variable or alternate implementation. A topology change updates endpoints, credentials, routing, TLS, backup, and recovery ownership, then reruns the same validation and readiness gates.

Expose only API `8080` and Blazor `8080` through Coolify. Keep API management `9090`, PostgreSQL `5432`, Keycloak `8080`, Cerbos `3592/3593`, and Svix `8071` private. Managed services must retain non-root execution where supported, read-only roots, dropped capabilities, and `no-new-privileges`; external services must provide equivalent isolation. Never add a public management route to make an external dependency easier to reach.

### Managed Event retained-erasure authority

This is optional infrastructure in a managed Event deployment, not a Control Plane service. `ApplicationDatabase` remains the default and keeps erasure transactional, but an application backup taken before an erasure can restore the removed location PII. `RetainedAuthority` is valid only with an Event release that ships the complete mode, migration, startup-replay, and health contract.

For a retained deployment:

1. Select a compatible Event release and provision the opaque authority secret reference in the Control Plane deployment-secret source. Never store the resolved connection string in governance state.
2. Require the generated Event graph to contain a separate `location-privacy-authority-postgres` service and `location-privacy-authority-postgres-data` volume. Only Event migration and API may receive `LocationPrivacy__ErasureDurability__Mode=RetainedAuthority` and `ConnectionStrings__LocationPrivacyAuthority`; Event UI must receive neither.
3. Give the authority database an independently managed retention and restore set. A separate database on the same restored volume or backup set does not establish replay protection.
4. Run the selected Event release's authority migration and ordered replay before API/UI traffic. Do not claim protection until migration, restore, and pre-traffic replay have succeeded.

To downgrade, first run retained mode until the authority, application mirror, and checkpoint agree; back up both Event databases; then select `ApplicationDatabase` and restart. Keep the authority database and its backups after downgrade. No Control Plane workflow deletes retained facts, falls back on outage, or promises independent replay for later erasures after the switch.

The managed authority database and its backup artifacts are deliberately excluded from the Control Plane recovery set, topology manifest, and dependency-version manifest. Preserve them under the managed Event recovery procedure; never add them to the backup commands in this runbook.

## Persistent state inventory

| State | Compose volume | Restore coupling |
|---|---|---|
| Control Plane PostgreSQL | `control-plane-postgres` | Authoritative database; restore before application state |
| API Data Protection keys | `control-plane-data-protection-keys` | Must match protected credential files |
| Initialization, connector, machine, callback, registration ciphertext | `control-plane-credentials` | Must match API keys and database references |
| BFF Data Protection keys | `control-plane-bff-data-protection-keys` | Must match any restored BFF sessions |
| Opaque BFF sessions | `control-plane-bff-sessions` | May be discarded intentionally to force reauthentication |

Back up the API key and credential volumes at the same recovery point as PostgreSQL. Back up BFF keys and sessions together. Encrypt backups outside the container host and preserve numeric ownership/mode metadata.

## First-owner initialization ceremony

This ceremony runs once for a new Control Plane. It requires normal Keycloak authentication and creates no local identity.

1. In the deployment secret manager, set a distinct `CONTROL_PLANE_INITIALIZATION_SECRET` of at least 16 characters. Keep it out of shell history, images, logs, tickets, and committed files. Production validation rejects empty, sampled, or reused database/identity values before network access.
2. Provision the dedicated Keycloak contract, assign the intended first operator only the coarse `control-plane-operator` realm role, and enforce the deployment's required MFA policy in Keycloak. The provisioner never assigns users or MFA.
3. Start the validated Compose graph. Require the Keycloak provisioner and migrator to exit `0`, then require API and Blazor `/health` to return `200`. Do not continue while OIDC discovery, PostgreSQL/schema, Data Protection, or credential storage is unhealthy.
4. Sign in through the normal Blazor `/auth/login` Keycloak challenge. First observation creates a subject-bound Pending private operator. Confirm `GET /api/operators/me` reports Pending and `GET /api/initialization` reports open with `issue-bootstrap-proof`, `claim-first-owner`, and `rotate-bootstrap-secret` relations.
5. Use the authenticated Control Plane bootstrap workflow. Its antiforgery-protected BFF posts the deployment secret to `/auth/bootstrap/proof`, stores the returned ten-minute subject-bound proof only in the encrypted server ticket, and posts `/auth/bootstrap/owner` without exposing the proof to the browser.
6. Confirm the operator is Active with Owner, initialization reports closed with only `self`, and repeated same-Owner claim reports already claimed. All proof/rotation actions must be absent after closure.
7. Retain the protected API key and credential volumes in the coordinated recovery set. Remove the initialization secret from operator work notes; it is no longer a runtime authority and cannot reopen initialization.

While initialization remains open, a Pending operator may rotate the deployment secret through `POST /api/initialization/secret` using the current and replacement values. After `204`, update `CONTROL_PLANE_INITIALIZATION_SECRET` in the deployment secret manager to the replacement. The encrypted store is authoritative across ordinary restarts; the deployment input is used only to initialize an absent protected file. Rotation after closure returns `bootstrap_closed` and must not be worked around.

## Coordinated recovery-set backup and restore

### Backup procedure

The database, API Data Protection keys, protected credentials, BFF key ring, and BFF sessions form one recovery set. Stop Blazor and the API-hosted workers before the database dump and keep them stopped through every archive and checksum. If any command fails, `set -e` leaves them stopped for operator investigation.

```bash
set -euo pipefail
umask 077
compose=(docker compose --env-file "$CONTROL_PLANE_ENV_FILE" --file compose.production.yaml)
backup_dir="/secure-backups/control-plane-$(date -u +%Y%m%dT%H%M%SZ)"
mkdir "$backup_dir"
: "${CONTROL_PLANE_PROVIDER_RECOVERY_EVIDENCE:?set a secret-free provider recovery evidence file}"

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
cp deploy/backup/control-plane-recovery-set.json "$backup_dir/recovery-contract.json"
cp deploy/coolify/control-plane-topologies.json "$backup_dir/topology-contract.json"
cp policies/cerbos/BUNDLE_VERSION "$backup_dir/cerbos-bundle-version.txt"
tar -C policies/cerbos -czpf "$backup_dir/cerbos-policy-bundle.tgz" .
cp "$CONTROL_PLANE_PROVIDER_RECOVERY_EVIDENCE" "$backup_dir/provider-recovery-evidence.txt"

while IFS=: read -r volume archive; do
  docker run --rm --read-only \
    --volume "$volume:/source:ro" \
    --volume "$backup_dir:/backup" \
    busybox:1.37.0@sha256:9532d8c39891ca2ecde4d30d7710e01fb739c87a8b9299685c63704296b16028 tar -C /source -czpf "/backup/$archive" .
done <<'VOLUMES'
event-control-plane_control-plane-data-protection-keys:api-data-protection-keys.tgz
event-control-plane_control-plane-credentials:api-credentials.tgz
event-control-plane_control-plane-bff-data-protection-keys:bff-data-protection-keys.tgz
event-control-plane_control-plane-bff-sessions:bff-sessions.tgz
VOLUMES

(cd "$backup_dir" && rm -f SHA256SUMS && sha256sum -- * > SHA256SUMS)
CONTROL_PLANE_RECOVERY_SET="$backup_dir" dotnet test --project tests/Event.ControlPlane.Operations.Tests/Event.ControlPlane.Operations.Tests.csproj --configuration Release --treenode-filter '/*/*/RecoverySetTests/SuppliedRecoverySet_IsIntegrityCheckedBeforeRestore'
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

CONTROL_PLANE_RECOVERY_SET="$backup_dir" dotnet test --project tests/Event.ControlPlane.Operations.Tests/Event.ControlPlane.Operations.Tests.csproj --configuration Release --treenode-filter '/*/*/RecoverySetTests/SuppliedRecoverySet_IsIntegrityCheckedBeforeRestore'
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
    busybox:1.37.0@sha256:9532d8c39891ca2ecde4d30d7710e01fb739c87a8b9299685c63704296b16028 tar -C /source -czpf "/backup/$archive" .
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
  busybox:1.37.0@sha256:9532d8c39891ca2ecde4d30d7710e01fb739c87a8b9299685c63704296b16028 sh -ec '[ -z "$(ls -A /target)" ]'
  docker run --rm --read-only \
    --volume "$volume:/target" \
    --volume "$backup_dir:/backup:ro" \
  busybox:1.37.0@sha256:9532d8c39891ca2ecde4d30d7710e01fb739c87a8b9299685c63704296b16028 tar -C /target -xzpf "/backup/$archive"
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

Restore the supplied set onto an isolated host using the matching release before accepting recovery. Record real Keycloak login/bootstrap, exact Cerbos decisions, durable Svix publication/idempotency/reconciliation, migrations, API/Blazor health, and provider outage recovery from that restored host. The C# recovery-set test only verifies completeness, checksums, release binding, and a safe exact Cerbos archive: it does not establish usable SQL/protected archives, image/migration inventories, or provider evidence, and no automated full restore drill is implemented. Fresh provider fixtures are not proof that this backup restores. See [`TESTING.md`](TESTING.md#recovery-set-validation-is-not-a-restore-drill). Keep production services stopped if any assertion fails.

`provider-recovery-evidence.txt` contains only secret-free provider backup identifiers, timestamps, ownership topology, and verification outcomes. Managed Keycloak or Svix databases follow their provider backup procedures; externally owned provider databases and logs are not copied into this Control Plane recovery set. Never add plaintext secrets, provider logs, or external provider database dumps to the set.

## Data Protection, credentials, and BFF session recovery

Use only the coordinated procedure above. Restore API keys, API credentials, and PostgreSQL from the same recovery point. Restore BFF keys and sessions together, or intentionally restore neither BFF archive and require every operator to sign in again. Never restore session ciphertext without its key ring, copy credential files between Control Plane installations, extract into a non-empty volume, or rotate Data Protection application names.

After restore, confirm files remain owned and writable only by the container application UID. A missing API key ring makes connector, machine, callback, and registration ciphertext unrecoverable; do not delete the referenced database metadata or invent replacement plaintext.

## Offline final-Owner recovery

Offline final-Owner recovery is not first-owner setup. It is a post-closure emergency repair for an existing operator and cannot create identity, consume the deployment secret, or reopen initialization.

Use this only when no active private Owner remains. It restores Owner to one existing operator; it does not create an identity, change Keycloak, reopen initialization, or bypass the normal operator lifecycle through HTTP.

1. Record the target operator UUIDv7 and current private aggregate revision from approved evidence. Do not use a Keycloak subject as command input.
2. Stop every Control Plane API replica and keep it stopped. Stop Blazor as part of the same maintenance window so no operator workflow is presented while the API is offline.
3. Run the maintenance executable from the same trusted release with the normal Control Plane database connection supplied through `ConnectionStrings__ControlPlaneDb`:

```bash
dotnet Event.ControlPlane.Maintenance.dll recover-last-owner \
  --operator-id "$CONTROL_PLANE_RECOVERY_OPERATOR_ID" \
  --expected-revision "$CONTROL_PLANE_RECOVERY_EXPECTED_REVISION"
```

Exit `0` means recovery committed. Exit `2` means invalid command input, `3` means an API runtime lease is still held, `4` means the closed-state/last-Owner/operator/revision precondition denied recovery, and `1` means an unexpected failure. Do not retry with guessed revisions or edit operator rows directly.

4. Confirm the output reports `Recovered`, the target UUID, resulting revision, and correlation ID. Correlate that ID with the immutable `operator.last-owner-recovery` audit entry; neither output nor evidence contains the Keycloak subject or credentials.
5. Restart API replicas and require readiness before restarting Blazor. Verify normal Keycloak login and use the private operator administration surface for every later role or lifecycle change.

The executable first obtains an exclusive PostgreSQL advisory lease, then locks the closed initialization singleton and commits the operator mutation and audit entry atomically. A running API replica holds the corresponding shared lease, so an incomplete shutdown refuses recovery before the transaction starts. Any transaction failure preserves the previous Owner set and closed initialization state.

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

The provisioner is convergent. It normalizes the confidential BFF to exactly the five human scopes and the partner service account to exactly the four private onboarding/customer scopes. The three client IDs are fixed protocol constants, direct grants remain disabled, and API/Blazor reject identity mismatch before discovery. The provisioner must never create/delete a realm, import the AppHost development fixture, assign users, grant the operator role automatically, or expose bootstrap credentials to API/Blazor.

## Identity and bootstrap troubleshooting

| Symptom | Check | Supported action |
|---|---|---|
| API or Blazor readiness is `503` before login | OIDC discovery/JWKS, exact realm/client configuration, PostgreSQL/schema, Data Protection and credential volumes | Restore the failing dependency and rerun the additive provisioner if its exact resources drifted; never enable a local or password fallback |
| Keycloak login succeeds but `/api/operators/me` is Pending | Private account lifecycle, not Keycloak roles | Ask an active Owner to activate the operator and assign fixed application roles; do not add Keycloak roles to simulate product authority |
| Initialization proof is rejected | Initialization must be open, caller must be the exact Pending subject, and the current deployment secret must match | Use the current secret from the deployment secret manager; rotate only through the advertised open-state action |
| Proof expires or is consumed | Proofs are subject-bound, one-time, and valid for ten minutes | Reissue through the authenticated BFF while initialization is open; never copy a proof between users or expose it to browser storage |
| Initialization reports closed | Closure is permanent and setup HAL actions are intentionally absent | Use normal Owner administration; if no active Owner remains, schedule the offline maintenance procedure rather than attempting setup again |
| Operator loses MFA device or Keycloak credential | Identity and MFA are provider-owned | Recover or revoke the account in Keycloak, then retain/disable the matching private operator as policy requires; the deployment secret cannot recover identity |
| Keycloak topology changes | Managed and external deployments share the exact dedicated realm/client contract | Update routing/TLS and rerun the additive provisioner; do not change client IDs, scopes, subject mapper, or private operator semantics |

## Cerbos authorization troubleshooting

| Symptom | Check | Supported action |
|---|---|---|
| Policy validation container exits non-zero | `CerbosPolicyTests` via [`TESTING.md`](TESTING.md), catalog/policy action coverage, bundle version consistency, positive and negative decisions | Fix the repository source and create a new bundle version; do not start the PDP or bypass the validation job |
| `/health` is `503` with unequal or empty bundle versions | `expectedPolicyBundleVersion`, `loadedPolicyBundleVersion`, PDP health, read-only mounts, configured image digest | Restore the exact approved policy/config/image/API release set; never edit the mounted directory or change only the API expectation |
| API returns `503 authorization_service_unavailable` and mutation links are absent | PDP reachability, exact bundle readiness, bounded client timeout, validation/PDP container logs | Restore the PDP and retry through the same API process; there is no cached allow, local decision, or Keycloak-role fallback |
| Existing resource returns `403` after a policy release | Catalog resource/action, typed persisted facts, principal role/status/grant/scope, matching policy decision | Reproduce with policy tests and correct the catalog/fact/policy release together; do not grant a broader Keycloak role |
| Resource returns `404` for one owner but exists for another | Typed owner-scoped repository lookup and actor partner/customer binding | Correct the private ownership data through supported product workflows; policy cannot reveal or authorize a wrong-owner resource |
| PDP recovered but readiness remains unhealthy | Expected-allow sentinel against the exact configured bundle version | Verify the approved version is loaded, then retry; no API process restart is required for ordinary PDP recovery |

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

`deploy/versions/mandatory-dependencies.json` is the release pin inventory and [`VERSION_COMPATIBILITY.md`](VERSION_COMPATIBILITY.md) owns review cadence, pre-rollout evidence, one-component-at-a-time upgrades, and rollback boundaries. Run the locked restore, Release build, and full test gate in [`TESTING.md`](TESTING.md) before the steps below. A release is not eligible when its package, provider image, OpenAPI tool/schema, Cerbos SDK, or policy-bundle pins disagree.

### Cerbos policy bundle activation and rollback

`policies/cerbos/BUNDLE_VERSION`, every resource-policy `version`, `docker/cerbos/cerbos.yaml`, AppHost, Compose, and API `Cerbos:PolicyBundleVersion` form one release contract. The current bundle is `20260715_1`, and the Cerbos image is pinned to digest `sha256:c3fe64202e3793b7e9c41c5cbfcf390a51fb28ebce0a7d70754155e70db839c4`. Do not override either value at runtime.

Before activation, run `CerbosPolicyTests` using [`TESTING.md`](TESTING.md). Compose and AppHost repeat the same compile/tests in a networkless one-shot container; Cerbos cannot start unless it exits `0`. The running PDP mounts the approved directory and configuration read-only, disables disk watching and the Admin API, and the API selects the expected version on every decision. Managed or externally operated Cerbos must package the exact same release directory, configuration, digest, and version rather than translating policies into another store.

After activation, require `/health` to return `200` with identical non-empty `expectedPolicyBundleVersion` and `loadedPolicyBundleVersion`. Rollback means selecting a previously approved repository release that preserves its complete policy directory, `BUNDLE_VERSION`, Cerbos configuration/digest, and compatible API binaries; rerun compile/tests, then deploy that set together. Never edit a mounted policy, switch only the API expectation, retain a newer PDP bundle with older binaries, or use the Admin API as a rollback mechanism.

### Control Plane upgrade

1. Verify the release supports the deployed PostgreSQL, Keycloak, Coolify, and Event management API versions.
2. Record current API/Blazor/migrator/provisioner/Cerbos image digests, `BUNDLE_VERSION`, and migration list.
3. Back up PostgreSQL and protected volumes.
4. Build/pull the new images without changing mutable `latest` references in the deployment record.
5. Run the additive Keycloak provisioner.
6. Run the one-shot migrator and stop on any guard refusal.
7. Compile the release policy bundle, start Cerbos, and require its exact expected/loaded version before starting API.
8. Start API and wait for `/health`; then start Blazor and verify login/status.
9. The operation, webhook-publication, and cleanup workers start with API but their claim gates remain closed until every worker-specific dependency check is healthy; there is no manual enable step.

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
  --file compose.production.yaml run --rm cerbos-policy-validation
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml up --detach --wait --no-deps cerbos-authorization
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml up --detach --wait --no-deps control-plane-api
docker compose --env-file "$CONTROL_PLANE_ENV_FILE" \
  --file compose.production.yaml up --detach --wait --no-deps control-plane-blazor
```

Application rollback is permitted only when the prior binaries support the current schema. Otherwise restore the entire pre-upgrade recovery set. Never roll back only the database or only the Data Protection/credential volumes.

### Managed Event upgrade

The Control Plane currently reads Event preflight/postflight compatibility evidence but does not execute an Event upgrade. Use public Event administration and Coolify for the actual change. Stop if preflight reports incompatible management API, deployment-mode drift, expired credentials, incomplete bootstrap, unhealthy readiness, or an Event release that does not ship the selected erasure-durability contract. After Coolify/Event completes, refresh managed-instance status and require fresh healthy postflight evidence before resolving the incident.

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
| Cerbos authorization | `/health`, validation/PDP container status, bounded outbound decision spans | exact bundle mismatch, unreachable PDP, or repeated authorization `503` | restore the approved bundle/PDP release set; never enable local or Keycloak-role fallback |
| Svix publication | `/health`, publication-worker heartbeat, due/Ambiguous/DeadLettered counts, bounded provider outcomes | stale worker, growing due backlog, any dead letter, or sustained provider unavailability | follow `SVIX_WEBHOOK_OPERATIONS.md`; preserve event identity and never start an alternate sender |
| PostgreSQL/schema | `/health`, Npgsql spans/errors | connection or pending migration makes readiness fail | stop workers; inspect PostgreSQL and migrator exit |
| Migration | one-shot container exit/log | non-zero exit or timeout | keep API/Blazor stopped; review guard and corrective migration |
| Operation worker | structured iteration errors, operation age/state | repeated iteration error, oldest due operation beyond SLO, terminal failure surge | inspect exact operation/attempt and provider state; never replay ambiguity |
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

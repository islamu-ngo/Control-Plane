<!-- ABOUTME: Defines operational checks for private Control Plane governance and provenance work. -->
<!-- ABOUTME: Gives reproducible commands for manifest validation, boundary checks, and cleanup evidence. -->

# Operations

Last Updated: 2026-07-13 Europe/Brussels

Production deployment, backup/restore, identity/provider credential recovery, ambiguous-operation reconciliation, migration, upgrade/rollback, telemetry alerting, and the deferred R10 exercise ledger are canonical in [`PRODUCTION_OPERATIONS.md`](PRODUCTION_OPERATIONS.md).

## Keycloak realm extension

Run the private provisioner after the core Keycloak realm is healthy and before starting the Control Plane API or Blazor host. Use the pinned Keycloak `26.5.2` image so `/opt/keycloak/bin/kcadm.sh` matches the server contract.

Required deployment values:

| Key | Purpose |
|---|---|
| `KEYCLOAK_INTERNAL_URL` | Keycloak Admin API base URL. HTTPS is required unless `KEYCLOAK_ALLOW_INSECURE_HTTP=true` is explicitly set for a trusted local/container network. |
| `KEYCLOAK_REALM` | Existing target realm. Defaults to `ISLAMU`; the provisioner never creates it. |
| `KEYCLOAK_CONTROL_PLANE_PUBLIC_URL` | Exact public Control Plane origin used to derive `/signin-oidc` and `/signout-callback-oidc`. |
| `KEYCLOAK_CONTROL_PLANE_ALLOW_INSECURE_HTTP` | Local-development-only override for an HTTP public origin. Production remains HTTPS by default. |
| `KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET` | Deployment-owned confidential BFF secret and the gate that enables the job. |
| `KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID` | Confidential service-account client ID for one partner website/ERP; defaults to `event-control-plane-partner-automation`. |
| `KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET` | Deployment-owned client-credentials secret, distinct from the human BFF secret. |
| `KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID` | UUIDv7 partner account bound into this machine client's access tokens. |
| `CONTROL_PLANE_PARTNER_DISPLAY_NAME` | Exact active partner display name reconciled by the migration job for the same Keycloak-bound UUID. |
| `KEYCLOAK_ADMIN_CLIENT_ID` + `KEYCLOAK_ADMIN_CLIENT_SECRET` | Preferred short-lived service-account credential with the target-realm permissions needed to manage clients, scopes, mappers, and the operator role. |
| `KEYCLOAK_ADMIN` + `KEYCLOAK_ADMIN_PASSWORD` | Bootstrap-admin alternative for disposable/local provisioning only. |

Build the pinned one-shot image from the private repository and run it as a Coolify pre-deploy job or equivalent Docker task:

```bash
set -euo pipefail
docker build --file docker/keycloak/Dockerfile.provisioner --tag event-control-plane-keycloak-provisioner .
docker run --rm event-control-plane-keycloak-provisioner
```

Inject the tabled values through the deployment secret manager; do not place them in the image, command line, or committed environment files. The API must use `ApiJwt__Audience=event-control-plane-api`, allow only the human BFF client through `ApiJwt__AuthorizedParties`, and configure the partner client separately through the matching `PartnerMachineJwt__Authority`, `PartnerMachineJwt__Audience`, and `PartnerMachineJwt__AuthorizedParties` values. Blazor must use the same human client ID and `KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET` value through `BlazorOidc__ClientId` and `BlazorOidc__ClientSecret`.

Partner integrations obtain tokens from the realm token endpoint with `grant_type=client_credentials`. The provisioned client receives only `control-plane.onboarding.create`, `control-plane.onboarding.read`, `control-plane.onboarding.cancel`, and `control-plane.customers.create`; each API endpoint still requires its exact scope. Store the secret in the partner application's secret manager and never send it to a browser.

An unset `KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET` produces a redacted no-op only when optional standalone provisioning is used. Production Compose sets `KEYCLOAK_CONTROL_PLANE_PROVISIONING_REQUIRED=true`, so empty or known sample credentials fail before Keycloak access. The separate partner automation secret and UUIDv7 partner account binding are required. On every run, the job detaches all inherited default/optional scopes from that machine client and attaches only the four private onboarding/customer scopes; human/public clients are untouched. It synchronizes both secrets without printing them and exits non-zero on missing realm, invalid binding, missing base scopes, invalid origin, permission denial, or Admin API failure. It never assigns users; grant `control-plane-operator` through the deployment's normal identity-governance process.

Rerun the same command after configuration changes. It is convergent and does not duplicate resources. Rotate the human and partner-machine secrets independently, rerun the job, and restart only their consumers. Back up the Keycloak database before changing realm configuration. On failure, leave API/Blazor stopped, correct the credential/permission/input problem, and rerun; do not delete or reimport the realm.

The one-shot migrator reconciles `PartnerBootstrap__PartnerAccountId` and `PartnerBootstrap__DisplayName` after schema migration. It creates, reactivates, or renames only the exact configured partner, refuses a different active partner, and exits non-zero on failure or cancellation. Compose binds its UUID from `KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID`, so the database owner and Keycloak machine claim cannot drift silently.

## BFF session and circuit recovery

All Blazor replicas must mount the same `BffSession:KeyDirectory` and `BffSession:SessionDirectory`. Session refresh lease files are stored beside their protected ticket, so splitting or replica-localizing this volume defeats cross-replica serialization. Back up or restore BFF Data Protection keys and sessions together; if either side is unavailable or inconsistent, discard both and require operators to sign in again. Never inspect, copy, or repair ticket files manually.

Access-token refresh is automatic before expiry and uses bounded provider calls. An invalid grant or malformed refresh response intentionally deletes the local session. Provider outage leaves the ticket stored but forwards no bearer token until a later request can refresh it. Logout always removes local ticket and lease state; refresh-token revocation and Keycloak end-session are best effort, so identity-provider audit may show a session until its own expiry when the provider was unavailable.

When the reconnect dialog appears, do not repeat a command: the provider or API may already have accepted it. The client never auto-replays a mutation. After reconnection failure or rejection, reload manually, open the affected deployment/instance/connection, refresh its typed status or operation timeline, and only retry when current HAL links still advertise the action. Use the displayed correlation reference for a root component failure; the UI and logs intentionally contain no exception text, provider body, or token.

## Contract generation

Run `bash scripts/generate-control-plane-contracts.sh` after private API or checked Coolify schema changes. Run `bash scripts/check-generated-contracts.sh` as the release gate; it fails on a stale OpenAPI/client artifact or any byte difference between two consecutive generations. The checked outputs are the private API schema, Blazor API client, and Infrastructure Coolify client. Never hand-edit a generated client.

## API readiness and drain

The public application listener remains `8080`. Prometheus `/metrics` returns `404` on that listener and is served anonymously only on the dedicated internal container port `9090`; expose `9090` solely to the monitoring network and never create a public Coolify route for it.

Readiness covers current PostgreSQL schema/connectivity, OIDC/JWT metadata, persisted Data Protection and credential storage, bounded enabled Coolify connection metadata/credential access, managed-instance observation freshness, worker heartbeats, and bounded durable backlogs. Operation claims require database, protected storage, and Coolify readiness. Callback and registration-cleanup claims require database and protected storage readiness. An unhealthy required dependency stops new claims without abandoning durable state.

On `SIGTERM`, the API stops new operation claims and awaits the tracked in-flight step. The application host allows two minutes, the operation drain token allows 115 seconds after shutdown begins, and Compose allows two minutes thirty seconds. If provider dispatch has started, forced drain does not release the operation for immediate redispatch; its running attempt/lease remains durable for persisted readback or expiry-based ambiguity reconciliation.

Migration `GovernSupportAccess` intentionally refuses upgrade when any legacy support grant exists because exact instance/action authority cannot be inferred. Its downgrade also refuses while governed grant evidence exists. Resolve or export legacy support data through an explicit approved corrective migration; do not replace the guards with sentinel scope or guessed actions.

## Signed callback delivery

`CallbackDeliveryWorker` runs inside the private API and defaults to a five-second poll interval with batches of twenty. Optional configuration is bounded to `250 ms..1 minute` for `PollInterval` and `1..100` for `BatchSize`; set `Enabled=false` only during a controlled maintenance window. Each API replica uses a distinct claim owner, and expired one-minute claims are recoverable after crashes.

The worker sends HTTP outside database transactions. It makes at most five attempts with exponential delays starting at five seconds and capped at five minutes. Delivered and dead-lettered rows remain durable; inspect them through `GET /api/client-onboarding/{orderId}/callback-deliveries`, filter `?status=DeadLettered`, and follow the order's `dead-letters` HAL link when present. Do not repair rows with direct SQL or delete dead letters before the partner has reconciled the stable event ID.

Persist both `CredentialProtection:KeyDirectory` and `CredentialProtection:CredentialDirectory` on private deployment storage with restrictive permissions and backups. Losing either can make callback signing references unusable. Rotate through `POST /api/callback-subscriptions/{id}/rotate`, deliver the returned secret directly into the partner secret manager, verify receipt, and then rely on the new key ID/version. Revocation stops new callback enqueueing and causes already-queued work to become visibly dead-lettered rather than using a revoked key.

Set `EventStack__ControlPlanePublicUrl` to the externally reachable Control Plane origin before dedicated onboarding. Local Aspire supplies `http://localhost:7101/`; production must use its managed HTTPS origin. Persist the same credential-protection directories because the short-lived registration bootstrap token uses a separate Data Protection purpose within that store. Do not copy credential files between Control Plane installations.

`BindDedicatedOnboardingExecution` is intentionally fail-closed. Upgrade aborts when legacy dedicated orders or client-onboarding operations exist because their exact profile/specification/preview/capability hashes cannot be inferred. Resolve those records through an explicit operator migration before retrying. Downgrade aborts while any R6 receipt, hash binding, prepared instance, challenge, or child operation remains. Generate and review the idempotent SQL before deployment; do not remove the guards or replace them with guessed backfills.

The callback transport disables proxies, redirects, and cookies, resolves only public addresses at creation and connection time, uses a ten-second timeout, limits response headers to 16 KiB, and drains at most 4 KiB. Treat repeated `callback_endpoint_not_allowed`, `callback_response_too_large`, or `callback_http_rejected` codes as partner endpoint configuration incidents. See [`PARTNER_AUTOMATION.md`](PARTNER_AUTOMATION.md) for the external protocol and verification example.

## Managed-instance reconciliation and incidents

Restart and redeploy operations have separate provider-dispatch and Event-reconciliation attempts. After Coolify accepts a mutation, the runner never repeats it. It polls only the authenticated Event status contract, and the operation remains pending until Event returns a fresh exact healthy observation. Inspect `CurrentStep`, `ReconciliationStatus`, `TerminalErrorCode`, and attempts through the operation resource; `state.reconcile` means the provider request was dispatched but application health is not yet proven.

Use the managed-instance dashboard warnings, incidents, and recent events as the bounded operational view. Provider ambiguity/outage, Event health unavailability/staleness/degradation, compatibility drift, callback dead letters, and registration cleanup backlog create deduplicated scoped incidents. Do not resolve them with direct SQL. Refresh Event status or complete the corresponding cleanup/provider recovery; the reconciler resolves only from fresh typed evidence and retains the timeline and audit entry.

For deployment-backed instances, follow the `reconcile-provider` HAL relation to perform a read-only Coolify desired-versus-observed refresh. The command checks the current deployment revision and every persisted provider reference/binding before network access; a mismatch opens provider-drift evidence for manual investigation and never adopts, renames, deletes, or reassigns a provider resource. Provider read failures open a provider-outage incident. Successful typed readback resolves the outage and reconciles provider drift from the closed drift-code set without clearing unrelated provider-effect ambiguity.

Read snapshot history through `GET /api/managed-event-instances/{id}/provider-reconciliations`; `maximumCount` is bounded to `1..100`. Identical material observations within one two-minute bucket reuse the existing immutable row, materially changed observations append a row, and retention is capped at the newest 100 rows per instance. Evidence stores no environment values or credentials. Use the safe provider-origin link only for manual inspection and treat the hashes, drift codes, incident timeline, and audit entry as the Control Plane evidence.

Use `GET /api/fleet` for the installation-wide bounded health/provider/incident projection and `GET /api/customers/{id}/summary` for one customer's retained operational history. Archived customers intentionally remain visible; restore them through the advertised HAL relation before scheduling new work. Change finite ceilings only through `POST /api/partners/capacity-policy`; lowering below live usage or an active dedicated reservation returns a conflict and direct SQL edits are unsupported. A dedicated root onboarding operation reserves one instance slot until its pending instance is materialized, and its linked internal deployment operation does not consume a second logical-operation slot.

Export attributed operational evidence through `GET /api/evidence/export` with explicit `from` and `to` timestamps. Keep ranges narrow and use customer/deployment filters when possible. The NDJSON response is deterministic but deliberately capped at 1,000 records and 1 MiB; inspect the `X-Evidence-*` count, byte, ceiling, and truncation headers, and split a larger investigation into adjacent time ranges rather than bypassing the export boundary.

`ActivateOperationalIncidents` refuses activation when legacy incidents exist because partner scope and stable codes cannot be inferred. Reconcile or export those rows before applying it. Its downgrade refuses while any scoped incident exists.

Database inspection, backup, managed-service logs, and Coolify webhook ingestion are currently capability-unavailable. In the checked Coolify schema, database and backup responses are untyped placeholders and the logs route targets applications rather than the managed Compose service. The dashboard may follow the safe Coolify origin, but operators must not treat that link as Control Plane execution evidence. There is no unsigned webhook endpoint, local backup engine, generic log store, terminal, SSH path, or server patcher. Automated upgrade execution is also absent; use Event administration and its application-owned consistency checks.

## Phase 0 verification commands

Run from `/home/amir/ISLAMU/Github/Event-Control-Plane` unless noted.

### Verify public source identity

```bash
git -C /home/amir/ISLAMU/Github/Event remote get-url origin
git -C /home/amir/ISLAMU/Github/Event branch --show-current
git -C /home/amir/ISLAMU/Github/Event rev-parse HEAD
```

Expected recorded values for this provenance snapshot:

- Remote: `https://github.com/islamu-ngo/Event.git`
- Branch: `develop`
- Commit: `14b03d485d06fd2296f44223565fa3ee0858da92`

### Verify manifests

Use a script that reads each CSV row, recomputes SHA-256 from `/home/amir/ISLAMU/Github/Event`, and fails if any tracked file is missing, hash-mismatched, or classification sample is unavailable.

### Verify private scope

```bash
git diff --check
git status --short
git -C /home/amir/ISLAMU/Github/Event status --short
```

Allowed changed paths for Phase 0 governance are limited to:

- `AGENTS.md`
- `README.md`
- `NOTICE*` or `LICENSE*` notice artifacts
- `docs/**`
- `.omo/start-work/artifacts/phase-0-governance/**`

## Cleanup receipt

Phase 0 governance work starts no long-lived processes, containers, services, or temp directories. Record that in `.omo/start-work/artifacts/phase-0-governance/cleanup.txt` after verification.

<!-- ABOUTME: Defines operational checks for private Control Plane governance and provenance work. -->
<!-- ABOUTME: Gives reproducible commands for manifest validation, boundary checks, and cleanup evidence. -->

# Operations

Last Updated: 2026-07-20 Europe/Brussels

Production deployment, backup/restore, identity/provider credential recovery, ambiguous-operation reconciliation, migration, upgrade/rollback, telemetry alerting, and the deferred R10 exercise ledger are canonical in [`PRODUCTION_OPERATIONS.md`](PRODUCTION_OPERATIONS.md).

## Keycloak realm extension

Run the private provisioner after the core Keycloak realm is healthy and before starting the Control Plane API or Blazor host. Use the pinned Keycloak `26.5.2` image so `/opt/keycloak/bin/kcadm.sh` matches the server contract.

Required deployment values:

| Key | Purpose |
|---|---|
| `KEYCLOAK_INTERNAL_URL` | Keycloak Admin API base URL. HTTPS is required unless `KEYCLOAK_ALLOW_INSECURE_HTTP=true` is explicitly set for a trusted local/container network. |
| `KEYCLOAK_REALM` | Existing target realm. Defaults to `ISLAMU-Control-Plane-Admin`; the provisioner never creates it. |
| `KEYCLOAK_CONTROL_PLANE_PUBLIC_URL` | Exact public Control Plane origin used to derive `/signin-oidc` and `/signout-callback-oidc`. |
| `KEYCLOAK_CONTROL_PLANE_ALLOW_INSECURE_HTTP` | Local-development-only override for an HTTP public origin. Production remains HTTPS by default. |
| `KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET` | Deployment-owned confidential BFF secret and the gate that enables the job. |
| `KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET` | Deployment-owned client-credentials secret, distinct from the human BFF secret. |
| `CONTROL_PLANE_INITIALIZATION_SECRET` | Distinct first-owner ceremony secret, encrypted into the API credential volume on first use and rotatable only while initialization is open. |
| `CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE` | Absolute path to the bounded read-only JSON source for server-resolved `secret://` Event deployment values. |
| `SVIX_ENDPOINT` | Deployment-owned Svix HTTPS API endpoint. Managed and external topologies provide the same runtime contract. |
| `SVIX_AUTH_TOKEN` | Distinct server-side Svix token, encrypted into the API credential volume on first use and never exposed to browsers. |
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

Inject the tabled values through the deployment secret manager; do not place them in the image, command line, or committed environment files. Client IDs are fixed protocol constants: API audience `event-control-plane-api`, human BFF `islamu-event-control-plane`, and partner service account `event-control-plane-partner-automation`. The API and Blazor reject missing, noncanonical, or mixed-realm values before discovery. Blazor receives `KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET` through `BlazorOidc__ClientSecret`; the partner secret remains separate.

Partner integrations obtain tokens from the realm token endpoint with `grant_type=client_credentials`. The provisioned client receives only `control-plane.onboarding.create`, `control-plane.onboarding.read`, `control-plane.onboarding.cancel`, and `control-plane.customers.create`; each API endpoint still requires its exact scope. Store the secret in the partner application's secret manager and never send it to a browser.

An unset `KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET` produces a redacted no-op only when optional standalone provisioning is used. Production Compose sets `KEYCLOAK_CONTROL_PLANE_PROVISIONING_REQUIRED=true`, so empty or known sample credentials fail before Keycloak access. The separate partner automation secret and UUIDv7 partner account binding are required. On every run, the job detaches inherited default/optional scopes from both confidential clients, then attaches the exact five human scopes or four partner scopes. It synchronizes both secrets without printing them and exits non-zero on missing realm, invalid binding, missing base scopes, invalid origin, permission denial, or Admin API failure. It never assigns users; grant `control-plane-operator` through the deployment's normal identity-governance process.

Rerun the same command after configuration changes. It is convergent and does not duplicate resources. Rotate the human and partner-machine secrets independently, rerun the job, and restart only their consumers. Back up the Keycloak database before changing realm configuration. On failure, leave API/Blazor stopped, correct the credential/permission/input problem, and rerun; do not delete or reimport the realm.

The one-shot migrator reconciles `PartnerBootstrap__PartnerAccountId` and `PartnerBootstrap__DisplayName` after schema migration. It creates, reactivates, or renames only the exact configured partner, refuses a different active partner, and exits non-zero on failure or cancellation. Compose binds its UUID from `KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID`, so the database owner and Keycloak machine claim cannot drift silently.

## Human identity and initialization ownership

MFA policy is owned by Keycloak. Realm administrators enroll credentials, enforce MFA/challenge policy, recover accounts, revoke provider sessions, and grant only the coarse `control-plane-operator` admission role. The Control Plane never stores a human password and never treats the initialization deployment secret as authentication.

Every admitted human is observed as a private Pending operator before receiving product authority. An active Owner assigns the fixed application roles and lifecycle status through the Control Plane; Keycloak roles do not activate operators. Managed and external Keycloak deployments must use the same dedicated realm, fixed clients, exact scopes/mappers, redirect contract, and private operator model.

## Production topology ownership

`deploy/coolify/control-plane-topologies.json` defines managed and external ownership against one `mandatory-v1` runtime contract. PostgreSQL, Keycloak, Cerbos, and Svix may be operated beside the Control Plane or supplied externally, but API/Blazor configuration keys, identity semantics, policy bundle, webhook identity, migrations, and workers do not change. Coolify is external connectivity in both cases and is never provisioned or faked by the Control Plane. No runtime provider selector or fallback is supported.

Only API `8080` and Blazor `8080` are public proxy upstreams. Keep API management `9090` and every provider/database port private. Apply non-root execution where supported, read-only roots, dropped capabilities, and `no-new-privileges` to managed workloads; require equivalent controls from externally operated dependencies.

Set `CONTROL_PLANE_INITIALIZATION_SECRET` to a distinct secret of at least 16 characters before the first deployment. Compose maps it only into the API as `ControlPlaneInitialization__DeploymentSecret`; the API encrypts it into `CredentialProtection:CredentialDirectory` on first use. After an open-state API rotation succeeds, update the deployment secret manager to the replacement before recreating or restoring an empty credential volume. See the first-owner and final-Owner procedures in [`PRODUCTION_OPERATIONS.md`](PRODUCTION_OPERATIONS.md).

## Managed Event erasure durability

Managed Event deployment intent accepts only `ApplicationDatabase` and `RetainedAuthority`; `ApplicationDatabase` is the default and still performs transactional erasure. Secret presence never selects retained mode. There is no automatic fallback, automatic downgrade, or hot switch: changing mode is an explicit deployment change followed by restart and the selected Event release's migration/startup gates.

The default shares the erasure ledger's restore domain with application data, so a pre-erasure application backup can reintroduce location PII. Retained mode is higher assurance only when its separate authority database has an independently retained/restored backup set and replay completes before Event traffic. Before enabling it, follow the compatibility gate in [`VERSION_COMPATIBILITY.md`](VERSION_COMPATIBILITY.md) and the managed Event procedure in [`PRODUCTION_OPERATIONS.md`](PRODUCTION_OPERATIONS.md).

When returning to `ApplicationDatabase`, first reconcile and back up both Event databases, then keep the authority database and its backups. The downgrade loses independent replay protection for future erasures and restores; it never deletes retained facts or selects a fallback automatically.

## Real identity-provider verification

Run `dotnet test --project tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/Event.ControlPlane.PlatformDependencies.IntegrationTests.csproj --configuration Release --verbosity quiet` to exercise both serialized isolated Aspire graphs. The provider-only graph uses the imported development realm, a real browser-code exchange with S256 PKCE, production OIDC/JWT handlers, real refresh and revocation endpoints, private operator persistence, the exact Cerbos bundle, and real Svix behavior. The normal graph additionally proves the complete migration-before-API dependency chain, dynamic Keycloak/Cerbos/Svix endpoint discovery, API/Blazor liveness, exact-bundle readiness, and Svix outage isolation. Readiness is intentionally `Degraded` when no external Coolify connector is configured; AppHost must never provision a fake Coolify resource. Set `CONTROL_PLANE_COOLIFY_TEST_ENDPOINT`, `CONTROL_PLANE_COOLIFY_TEST_TOKEN`, and `CONTROL_PLANE_COOLIFY_TEST_TEAM` to run the opt-in real external probe through the production encrypted credential path. These tests must not be replaced with test authentication, fabricated provider decisions, or local provider substitutes. Aspire testing owns and removes the provider containers; after interruption, use `aspire ps` to confirm that no test AppHost remains before rerunning.

## BFF session and circuit recovery

All Blazor replicas must mount the same `BffSession:KeyDirectory` and `BffSession:SessionDirectory`. Session refresh lease files are stored beside their protected ticket, so splitting or replica-localizing this volume defeats cross-replica serialization. Back up or restore BFF Data Protection keys and sessions together; if either side is unavailable or inconsistent, discard both and require operators to sign in again. Never inspect, copy, or repair ticket files manually.

Access-token refresh is automatic before expiry and uses bounded provider calls. An invalid grant or malformed refresh response intentionally deletes the local session. Provider outage leaves the ticket stored but forwards no bearer token until a later request can refresh it. Logout always removes local ticket and lease state; refresh-token revocation and Keycloak end-session are best effort, so identity-provider audit may show a session until its own expiry when the provider was unavailable.

When the reconnect dialog appears, do not repeat a command: the provider or API may already have accepted it. The client never auto-replays a mutation. After reconnection failure or rejection, reload manually, open the affected deployment/instance/connection, refresh its typed status or operation timeline, and only retry when current HAL links still advertise the action. Use the displayed correlation reference for a root component failure; the UI and logs intentionally contain no exception text, provider body, or token.

## Contract generation

Run `dotnet msbuild build/Contracts.proj` after private API or checked Coolify schema changes. `GeneratedContractTests` is the release gate; it fails on a stale OpenAPI/client artifact or any byte difference between two isolated generations without rewriting checked files. The checked outputs are the private API schema, Blazor API client, and Infrastructure Coolify client. Never hand-edit a generated client. Commands and prerequisites are in [`TESTING.md`](TESTING.md).

## API readiness and drain

The public application listener remains `8080`. Prometheus `/metrics` returns `404` on that listener and is served anonymously only on the dedicated internal container port `9090`; expose `9090` solely to the monitoring network and never create a public Coolify route for it.

Readiness covers current PostgreSQL schema/connectivity, OIDC/JWT metadata, Cerbos decision reachability and bundle version, Svix reachability, persisted Data Protection and credential storage, bounded enabled Coolify connection metadata/credential access, managed-instance observation freshness, worker heartbeats, and bounded durable backlogs. The Cerbos probe uses fixed non-sensitive expected-allow values and explicitly selects `Cerbos:PolicyBundleVersion`; only allow verifies that exact bundle is loaded. Deny, unavailable, or faulted decisions are unhealthy. Svix unavailability is degraded because canonical publications remain durably queued. No enabled Coolify connection is also degraded because Coolify is deployment-owned; an enabled invalid connection is unhealthy. `/health` exposes only `expectedPolicyBundleVersion`, `loadedPolicyBundleVersion`, and aggregate status, never endpoint, request, policy body, or exception details.

Worker admission is stricter than aggregate readiness. Operation claims require individually healthy database, protected storage, and Coolify checks. Webhook publication claims require individually healthy database, protected storage, and Svix checks. Registration-cleanup claims require healthy database and protected storage. A degraded or unhealthy worker-specific dependency stops new claims without abandoning durable state; recovery resumes in the same process.

On `SIGTERM`, the API stops new operation claims and awaits the tracked in-flight step. The application host allows two minutes, the operation drain token allows 115 seconds after shutdown begins, and Compose allows two minutes thirty seconds. If provider dispatch has started, forced drain does not release the operation for immediate redispatch; its running attempt/lease remains durable for persisted readback or expiry-based ambiguity reconciliation.

Migration `GovernSupportAccess` intentionally refuses upgrade when any legacy support grant exists because exact instance/action authority cannot be inferred. Its downgrade also refuses while governed grant evidence exists. Resolve or export legacy support data through an explicit approved corrective migration; do not replace the guards with sentinel scope or guessed actions.

## Svix webhook publication

`OutboundWebhookPublicationWorker` runs inside the private API with fresh scopes and bounded batches. Each replica has a distinct claim owner; expired one-minute claims recover after crashes. Claim and evidence transactions are short, and every Svix call occurs outside a database transaction. A provider outage never rolls back the business transaction.

Persist both `CredentialProtection:KeyDirectory` and `CredentialProtection:CredentialDirectory` on private deployment storage with restrictive permissions and backups. The Svix API token is initialized once into purpose-isolated ciphertext in that store and is never returned to a browser. Partners manage endpoint URLs and endpoint signing secrets only through a 15-minute, owner-scoped, `no-store` App Portal URL from `POST /api/webhooks/portal-access`. There is no Control Plane endpoint/signing-secret lifecycle API.

Publication keeps the same UUIDv7 event identity, exact canonical bytes, and idempotency key through retry and ambiguous-acceptance reconciliation. Published, retry, ambiguous, and dead-letter evidence remains durable. Do not repair rows with direct SQL, change the event identity, or publish before an absent provider lookup. Follow [`SVIX_RECONCILIATION.md`](SVIX_RECONCILIATION.md) for the bounded recovery workflow.

Set `EventStack__ControlPlanePublicUrl` to the externally reachable Control Plane origin before dedicated onboarding. Local Aspire supplies `http://localhost:7101/`; production must use its managed HTTPS origin. Persist the same credential-protection directories because the short-lived registration bootstrap token uses a separate Data Protection purpose within that store. Do not copy credential files between Control Plane installations.

`BindDedicatedOnboardingExecution` is intentionally fail-closed. Upgrade aborts when legacy dedicated orders or client-onboarding operations exist because their exact profile/specification/preview/capability hashes cannot be inferred. Resolve those records through an explicit operator migration before retrying. Downgrade aborts while any R6 receipt, hash binding, prepared instance, challenge, or child operation remains. Generate and review the idempotent SQL before deployment; do not remove the guards or replace them with guessed backfills.

The Svix adapter disables proxies, redirects, and cookies, uses bounded timeouts and response sizes, ignores provider error bodies, and records only opaque application/message references. Treat repeated unavailable or permanent publication outcomes as provider/configuration incidents. See [`PARTNER_AUTOMATION.md`](PARTNER_AUTOMATION.md) for portal and recipient guidance.

The real-provider gate runs a digest-pinned Svix 1.96.1 server with a dedicated PostgreSQL database through the provider-only AppHost test graph. It verifies application and portal creation, exact raw-payload idempotency, lookup by event identity, protected-token opacity, outage ambiguity, and same-client recovery after restart. Svix `payloadRetentionPeriod` is configured in whole days; the publication worker currently requests 30 days. Run `dotnet test --project tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/Event.ControlPlane.PlatformDependencies.IntegrationTests.csproj --configuration Release --verbosity quiet` before callback cutover or provider upgrades, and confirm Aspire leaves no isolated AppHost resources afterward.

## Mandatory dependency failure matrix

`deploy/operations/mandatory-failure-matrix.json` is the executable outage contract for PostgreSQL, Keycloak, Cerbos, Svix, Coolify, and protected credentials. Run the full `dotnet test` release gate in [`TESTING.md`](TESTING.md) before release. It combines API failure semantics and worker gates, Infrastructure transport and credential failures, and the serialized real-provider graphs. The real gate proves Keycloak login/refresh failure, stale and unavailable Cerbos denial, Svix lost-response ambiguity and queued recovery, and provider restart without process replacement. Coolify degradation closes operation claims until typed reconciliation evidence exists. No scenario permits a local provider, cached authorization allow, changed event identity, blind provider redispatch, or secret-bearing diagnostic.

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

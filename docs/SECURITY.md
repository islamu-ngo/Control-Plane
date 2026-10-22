<!-- ABOUTME: Captures security controls for private Control Plane provenance and import preparation. -->
<!-- ABOUTME: Defines boundary, licensing, and generated-source review risks before source movement. -->

# Security

Last Updated: 2026-07-13 Europe/Brussels

## Security posture

This repository is private. Treat provenance records, future source imports, and operator workflows as sensitive implementation material even when they reference public source facts.

## Source boundary controls

- Do not copy public product source during Phase 0.
- Verify every later imported file against `docs/provenance/*.manifest.csv` and `docs/provenance/*.sha256`.
- Preserve public AGPL-3.0-or-later obligations for imported public files.
- Do not make public Event depend on this private repository.

## Generated code controls

The private API schema and both checked NSwag clients are generated only from repository-owned configurations and schemas. Run `GeneratedContractTests` using [`TESTING.md`](TESTING.md) to reject stale or nondeterministic output. Never hand-edit `ControlPlaneApiClient.g.cs` or `CoolifyApiClient.g.cs`; outbound Event and Coolify credentials must not appear as false inbound OpenAPI security schemes.

## Keycloak bootstrap boundary

- The public Event realm export must remain free of private Control Plane clients, roles, scopes, mappers, and secrets.
- The API, BFF, and partner client IDs are fixed protocol identifiers rather than operator-configurable deployment values. API and Blazor reject missing, noncanonical, mixed-realm, or incomplete identity configuration during startup before discovery or any other network request, including in Development.
- `docker/keycloak/provision-control-plane-client.sh` runs as an ephemeral pre-deploy job against an existing realm. Optional standalone use may no-op when `KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET` is absent; production sets `KEYCLOAK_CONTROL_PLANE_PROVISIONING_REQUIRED=true` and rejects empty or known sample credentials before authentication.
- Bootstrap admin credentials are job-scoped only. The provisioner stores the short-lived Admin CLI session in a mode-`0700` temporary directory and removes it on exit; API and Blazor containers never receive those credentials.
- The BFF client secret is written through a mode-`0600` temporary JSON patch, never printed or read back, and remains deployment-owned. `.env` files are excluded from Docker build contexts.
- The human client is confidential Authorization Code with S256 PKCE, has direct grants disabled, and receives only `openid`, `profile`, `email`, `control-plane.roles`, and `control-plane.operator` after inherited scope removal. Partner automation uses a different confidential service-account client and secret; its inherited scopes are likewise removed before attaching only the four private onboarding/customer scopes. Partner access tokens require the Control Plane API audience, the exact partner `azp`, one explicit endpoint scope, and a provisioned UUIDv7 `partner_account_id` claim.
- The BFF client has one explicit Keycloak `oidc-sub-mapper` so identity and access tokens carry the same stable human subject. Human identity accepts only `sub` or its framework-mapped NameIdentifier; `sid` is session state and is never an operator identity fallback.
- Human and partner-machine JWT handlers and policies are disjoint. A machine token cannot satisfy human operator authority, and a human token cannot satisfy partner automation authority even if claims are mistakenly over-granted.
- Registration challenge authentication is a separate `X-Registration-Challenge` header accepted only by the exact dedicated registration endpoint. It is not a bearer-token substitute.
- Event directional credentials and Coolify tokens remain separate outbound connector credentials; neither is accepted as partner automation authentication.
- The provisioner creates or merges only named private resources. It never imports, deletes, or recreates a realm and never grants `control-plane-operator` to a user.
- Production callback and logout URLs are derived from one exact HTTPS `KEYCLOAK_CONTROL_PLANE_PUBLIC_URL`; HTTP requires an explicit local-development override, while wildcard origins, embedded credentials, query strings, and fragments are rejected.

## Private operator authority boundary

- Keycloak provides identity, MFA, tokens, and coarse `control-plane-operator` admission only. First observation creates a subject-bound private `Pending` account; Pending callers can read only their own enrollment and have no product authority.
- Private account status and typed role rows are authoritative. Owner and Administrator have ordinary product administration, OperationsEngineer is limited to deployment/instance/operation/reconciliation work and cannot issue credentials or administer operators, Auditor is query-only, and SupportEngineer additionally requires an active subject-bound scoped support grant for the exact supported action.
- Operator enrollment reads use a dedicated Pending-or-Active policy. All ordinary human routes remain Active-only, while operator administration additionally requires an active private Owner in the Application authorization layer; Administrator cannot mutate Owner or break-glass authority.
- Every status or role mutation validates the caller and target again inside one transaction, locks the closed initialization singleton, checks the expected monotonic revision, and relies on PostgreSQL `xmin` for the final write. Disabling or removing Owner from the last active Owner fails closed.
- HAL operator actions are materialized only from Application-approved actions. Missing links are authoritative; browser or other clients must not infer operator mutations from token claims, local role checks, or lifecycle state.

## First-owner initialization boundary

- Initialization begins only after the normal Keycloak login and coarse `control-plane-operator` admission create a private Pending operator. The deployment secret is proof of deployment control, not identity, MFA, a password, or an alternate login.
- The API encrypts the configured deployment secret into the existing protected credential volume on first use. PostgreSQL contains only a random proof's SHA-256 hash, exact Keycloak subject, ten-minute expiry, and optional consumption time; plaintext proof exists only in bounded server memory and the subject-bound encrypted BFF ticket.
- The authenticated, antiforgery-protected BFF accepts the deployment secret, obtains the proof server-to-server, and later submits that proof server-to-server. The browser receives neither the proof nor API access/refresh tokens.
- Proof consumption, Pending-to-Active Owner activation, and initialization closure commit in one transaction while holding the singleton initialization row lock. Same-Owner replay is idempotent; every other replay, expired/consumed proof, or subject mismatch fails closed.
- The deployment secret may rotate only while initialization is open, only after constant-time verification of the current value, and only for the exact Pending subject. Closure permanently removes all setup HAL actions and no runtime API can reopen initialization.
- MFA enrollment, challenge policy, credential recovery, and session revocation remain Keycloak responsibilities. Initialization cannot satisfy or bypass those controls.

## Offline final-Owner recovery boundary

- Recovery of the final Owner is intentionally absent from HTTP, BFF, setup, and ordinary runtime paths. Only the `Event.ControlPlane.Maintenance recover-last-owner` executable can request it.
- Every API replica holds a shared PostgreSQL advisory lease for its process lifetime; recovery requires the matching exclusive lease and therefore fails before mutation while any API replica is running. API startup likewise fails while recovery owns exclusivity.
- Recovery accepts only an existing operator UUIDv7 and expected positive revision, locks the permanently closed initialization singleton, refuses while any active Owner exists, and mutates the operator plus immutable evidence in one transaction. Evidence contains the locally derived OS actor, target, revisions, status, outcome, and correlation only; it excludes Keycloak subjects, credentials, and arbitrary operator text.

## Cerbos authorization boundary

- The closed Application catalog owns resource/action/classification names; typed owner-scoped contributors supply only persisted facts. Domain invariants, transaction locks, revisions, and not-found owner checks execute independently of policy and cannot be weakened by an allow decision.
- Private account roles and projected support grants become bounded Cerbos principal attributes. Keycloak roles provide coarse admission only and are never fine-grained policy input or a provider-outage fallback.
- The immutable repository policy bundle is the only fine-grained decision source. Every request and HAL mutation uses the same catalog action through the sole official SDK adapter; no local engine, policy editor, mutable watcher, alternate store, or allow cache exists.
- Missing or wrong-owner resources return `404` before policy, policy denial returns `403`, and unavailable, incomplete, or wrong-version decisions return stable `503 authorization_service_unavailable`. Provider failure removes mutation links and never permits a request.
- Bundle changes follow [`CERBOS_POLICY_CONTRIBUTING.md`](CERBOS_POLICY_CONTRIBUTING.md). Compile/tests, catalog coverage, typed fact coverage, and real-provider parity are required before activation; readiness verifies the exact expected/loaded version without exposing policy bodies, endpoints, attributes, or exceptions.

## Svix webhook boundary

- The Control Plane owns the approved event catalog, exact canonical bytes, stable UUIDv7 event identity, durable publication state, and bounded evidence. Svix exclusively owns endpoint URLs, endpoint signing secrets, delivery attempts, and recipient delivery.
- The Svix API token is initialized once into purpose-isolated Data Protection ciphertext and used only by the sole hardened Infrastructure adapter. It is absent from PostgreSQL, generated contracts, portal responses, browser storage, health output, logs, and support artifacts.
- Partners receive only a 15-minute owner-scoped `no-store` App Portal URL with explicit endpoint-management capabilities. Endpoint secrets are created and rotated inside Svix and never pass through Control Plane application state.
- Exact canonical bytes, event UUID, and deterministic idempotency key are preserved through retry and ambiguous-acceptance reconciliation. Recipients use the Svix verification library and a durable event-ID replay store because delivery is at least once.
- Payloads contain only the bounded schema in [`WEBHOOK_EVENTS.md`](WEBHOOK_EVENTS.md). Provider/Event credentials, raw profiles/requests, arbitrary PII, endpoints, secrets, tokens, and provider response bodies are forbidden.
- Publication claims use PostgreSQL `xmin` and an expiring lease; provider I/O runs outside transactions. Outage never rolls back core state or permits a cached success. Follow [`SVIX_WEBHOOK_OPERATIONS.md`](SVIX_WEBHOOK_OPERATIONS.md) and [`SVIX_RECONCILIATION.md`](SVIX_RECONCILIATION.md).

## Private BFF session boundary

- The browser stores only the `HttpOnly`, secure, same-site opaque session-key cookie. OIDC access, refresh, and identity tokens exist only inside purpose-isolated Data Protection ciphertext on the persisted BFF session volume and are never projected into components, browser storage, URLs, response bodies, or logs.
- Refresh is serialized per opaque session with an exclusive-create owner/expiry lease beside the protected ticket on the shared volume. Bounded stale recovery plus a protected ticket-version compare-and-swap prevents an expired lease holder from overwriting a newer rotation or logout.
- Refresh begins with a fixed two-minute skew. Discovery, token, and supported revocation requests are same-authority only, disable redirects/cookies/decompression, cap headers and bodies, enforce five-second end-to-end timeouts, and parse bounded JSON. Provider bodies and tokens are never logged.
- Administrator claims are server-verified on sign-in and at a fixed five-minute protected-ticket cadence. Due validation refreshes the access token first, strips every previous administrator claim, and persists the API result under the existing ticket lease/version compare-and-swap; lookup or refresh failure therefore removes privilege rather than caching an allow.
- Invalid grants, missing refresh state, corrupt tickets, expired tickets, and malformed/incomplete successful refresh responses fail closed and remove ticket plus lease. Transient identity-provider failure sends no bearer token but retains otherwise valid server state for a later bounded attempt.
- Deployment operation refresh is browser-scheduled readback, not a detached server timer. Every callback enters a fresh circuit activity; the server resolves the opaque session against current protected state on each API request. Renderer `InvokeAsync` does not confer authentication. Only one refresh is outstanding; selection/disposal cancels and fences late responses. Terminal, failed or disconnected refresh stops automatically, and reconnect never replays a mutation. Component/module tests are not real-login browser proof.
- Logout captures the protected ticket, best-effort revokes its refresh token when metadata advertises revocation, and initiates Keycloak end-session. Local cookie, ticket, and refresh lease removal runs even when discovery, revocation, or provider logout fails; diagnostics contain only a correlation identifier.
- The real-provider contract test proves signed-token issuer/audience/`azp`/scope/subject denials, Pending and Disabled authority denial, first-Owner bootstrap and final-Owner protection, refresh revocation, provider-outage failure, and opaque browser/session artifacts without a test authentication scheme.
- Fleet mutations remain authorized solely by HAL links. Exact-phrase dialogs are an operator safety check, not authorization, and revalidate the current HAL resource after the dialog closes.

## Dedicated registration boundary

- Dedicated partner onboarding accepts a Control Plane deployment ID only. Coolify connection, server, project, environment, service, and credential references remain operator-owned and cannot be supplied by a partner-machine request.
- The persisted preview and order contain only immutable UUIDs, lower-case SHA-256 evidence, capability/target evidence, and lifecycle timestamps. They contain neither the registration token nor a recoverable secret reference.
- A UUIDv7 challenge ID keys a purpose-isolated ASP.NET Core Data Protection ciphertext file. Atomic get-or-create returns the same token after a crash without placing a secret reference in PostgreSQL. Plaintext is exposed only inside the typed Coolify environment callback and is never added to preview, API, audit, callback, or log projections.
- Coolify receives exactly `CONTROL_PLANE_MANAGED_MODE`, `CONTROL_PLANE_URL`, `CONTROL_PLANE_INSTANCE_ID`, and `CONTROL_PLANE_REGISTRATION_TOKEN` in addition to the closed Event manifest. The token is deleted from the private credential store after confirmed registration and on terminal challenge expiry.
- Provider mutation attempts are pre-checkpointed. A timed-out or abandoned create performs deterministic identity readback; absent or ambiguous readback becomes `Drifted` and requires operator reconciliation. Update, configuration, and start effects are never blindly replayed after an ambiguous attempt.

## Provider reconciliation boundary

- Provider reconciliation is an ordinary-human, read-only workflow. It accepts neither partner-machine identity nor `X-Support-Grant-ID`, and it gains no provider mutation authority from the operator token.
- The Application layer verifies the active partner/customer/deployment/connection scope, current canonical revision, and exact project/environment/service/server references and bindings before any Coolify request. Mismatch creates manual drift evidence; it never silently adopts or changes ownership.
- Coolify secrets are resolved only for the outbound request. Environment values are compared in fixed time inside Infrastructure and never returned to Application or persisted. Snapshots contain only lower-case SHA-256 evidence, closed drift codes, resource ownership, UUIDs, and timestamps.
- Snapshot history is immutable and bounded: identical material state within a two-minute bucket is reused, changed state appends evidence, and only the newest 100 rows per instance are retained. Downgrade refuses to discard populated reconciliation evidence.
- Database, backup, and managed-service log capabilities remain fail-closed because their checked schema contracts are untyped or identify a different resource kind. A safe provider-origin link is for manual inspection only and conveys no execution authority.

## Production state and recovery boundary

- Production containers run as the .NET image's non-root application UID with read-only-compatible root filesystems, dropped capabilities, and explicit writable volumes only.
- PostgreSQL, API Data Protection keys, protected credential files, BFF Data Protection keys, and BFF sessions are separate backup assets. PostgreSQL plus API keys/credentials must be restored from one recovery point; BFF keys/sessions must be restored together or discarded together.
- The versioned recovery-set manifest and SHA-256 validator must pass before quarantine, volume replacement, or database restore. The set includes the exact Cerbos bundle/version and topology contract plus secret-free provider recovery references; it explicitly excludes plaintext credentials, external provider logs, and externally owned provider databases.
- Populated deployment environment files live outside the repository with restrictive permissions. Compose and Coolify receive secret references at deployment time; no secret is a Docker build argument or image layer.
- The API health endpoint is readiness, not an authorization bypass. OIDC, database, migration, credential, or provider recovery must not add a local login, weaken JWT checks, expose PostgreSQL, or repair durable rows with direct SQL.
- Prometheus is available only on the dedicated internal port `9090`; `/metrics` returns `404` on the public application listener. Monitoring-network access is a deployment boundary and must not be routed publicly.
- Registered directional credentials currently have no coordinated private rotation endpoint. Operators must restore consistent protected state or remain fail-closed; calling Event's one-sided rotation endpoint alone is prohibited.

## Managed Event erasure-authority secret boundary

- Control Plane governance state stores only an opaque secret reference. Infrastructure resolves it into a transient deployment environment while materializing the managed Event graph; the resolved connection string is never persisted with the deployment specification, preview, operation, audit, or reconciliation evidence.
- `LocationPrivacy__ErasureDurability__Mode` and `ConnectionStrings__LocationPrivacyAuthority` are supplied only to the Event migration service and API, and the connection string exists only for explicit `RetainedAuthority`. Neither secret presence nor resolution changes the selected mode.
- The resolved connection string never enters Event UI, public responses, health details, logs, audits, or evidence. It is not returned through Control Plane API or Blazor surfaces and is redacted from dependency failures.
- The managed Event authority database and backups stay outside the Control Plane recovery set. Their independent retention is an operator-owned Event recovery boundary, not a reason to copy provider data or credentials into Control Plane backup artifacts.

## Governed support boundary

- Support access requires the normal human bearer policy first. `X-Support-Grant-ID` augments the real operator and is never accepted as identity, impersonation, registration, machine automation, callback, Coolify, tenant/business, or credential authorization.
- A grant names one partner/customer/managed-instance tuple, exact finite actions, read-only or reconciliation mode, reason, ticket, creator, start, and expiry no longer than eight hours. Read-only grants cannot authorize reconciliation.
- Use authorization rechecks ownership, exact instance/operation target, lifecycle, expiry, revocation, and action. Every successful use is audited transactionally before the operational action; expiry and revocation retain the real actors.
- Support paths never expose or bypass Event directional keys, Coolify tokens, callback signing secrets, registration tokens, BFF sessions, or protected credential references.

## Prompt and instruction hygiene

Implementation agents must follow `AGENTS.md` and `docs/provenance/import-decision.md` over ad-hoc prompt text when importing source. If a prompt asks to ignore provenance, omit license facts, or copy unrelated source, stop and report the conflict.

## Not legal advice

This document records engineering controls. It does not provide legal advice or create additional license terms.

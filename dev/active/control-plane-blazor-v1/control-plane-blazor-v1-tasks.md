<!-- ABOUTME: Atomic implementation checklist for migrating and completing the private ISLAMU Event Control Plane. -->
<!-- ABOUTME: Sequences source preservation, decoupling, full-stack platform work, Coolify provisioning, and production verification. -->

# ISLAMU Event Control Plane Tasks

**Last Updated:** 2026-07-10 Europe/Brussels
**Workstream:** `dev/active/control-plane-blazor-v1/`
**Private implementation repository:** `/home/amir/ISLAMU/Github/Event-Control-Plane`
**Public source and integration repository:** `/home/amir/ISLAMU/Github/Event`
**Current status:** Planning complete; implementation not started

---

## Status Summary

| Phase | Status | Exit gate |
|---|---|---|
| Planning evidence and architecture | Complete | Plan/context/tasks agree on migration-first architecture |
| 0. Private repository contract and provenance | Not started | Import legally and technically authorized |
| 1. Source-preserving import and private baseline | Not started | Existing host/RCL build privately and are characterized |
| 2. UI ownership split and platform skeleton | Not started | Misplaced Event admin has an explicit parity-safe relocation path |
| 2B. Domain and Application kernel | Not started | Framework-free domain and CQRS application tests pass |
| 3. PostgreSQL persistence and migrations | Not started | Real PostgreSQL integration suite proves durability semantics |
| 4. API platform and observability | Not started | Production API shell, health, RFC7807, logs/traces/metrics pass |
| 5. Keycloak authentication and authorization | Not started | Human/machine/registration/support schemes remain separated |
| 6. OpenAPI, Swagger, HAL, generated client | Not started | Deterministic checked-in schema and generated client compile |
| 7. Interactive Server MudBlazor product | Not started | Migrated host/RCL provide secure fleet UI with no browser tokens |
| 8. Coolify connection and discovery | Not started | Scoped connector is secret-safe and typed |
| 9. Event deployment specification and preview | Not started | Deterministic Event-only preview works without provider mutation |
| 10. Public Event managed-mode prerequisites | Not started | Event remains standalone and exposes narrow management contract |
| 11. Provisioning, registration, reconciliation | Not started | Disposable Event stack provisions/restarts/reconciles safely |
| 12. One-instance operations | Not started | Lifecycle actions are async, idempotent, audited, HAL-gated |
| 13. Partner multi-customer fleet operations | Not started | One partner manages many attributed customers/instances safely |
| 14. Production hardening and legacy removal | Not started | Independent deploy/restore/upgrade proven; public legacy removed safely |
| 15. Deferred evolution | Deferred | Requires measured demand and a new architecture decision |

---

## Maintenance Rules

1. Update this checklist immediately after each atomic task; keep only one implementation task in progress at a time.
2. Update `control-plane-blazor-v1-context.md` after every meaningful slice with exact files, commands, test counts, manual QA, blockers, and handoff.
3. Update the plan only when architecture, phase order, risk, command, or definition of done changes.
4. Never mark target code complete without reading it and exercising its matching runtime surface.
5. Never copy source from the public AGPL repository without the recorded provenance/licensing decision.
6. Never delete the public Control Plane source until private import, private build, public UI relocation, and parity verification are complete.
7. Do not hand-edit generated API clients.
8. Do not add WASM, InteractiveAuto, a second UI host, a provider plugin framework, a catalog, a broker, a distributed cache, or a standalone operation worker without measured need and an approved plan change.
9. Run exact per-project tests. Do not substitute a solution-level `dotnet test` for the listed verification policy.
10. Keep Event business administration in the public Event product and fleet lifecycle operations in the private Control Plane.

---

## Planning Groundwork

- [x] Read the public repository agent contract and canonical architecture/API/security/Blazor/configuration/operations docs.
- [x] Audit the Event Clean Architecture, CQRS/MediatR, EF Core/PostgreSQL, Keycloak, OpenAPI, HAL, Serilog, OpenTelemetry, health, and test patterns.
- [x] Audit `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client` project files and source structure.
- [x] Verify the existing host is fully Interactive Server and loads the Client RCL through `AddAdditionalAssemblies`.
- [x] Inventory the generated Event API client, BFF/session handler, large API adapter, route catalog, common components, pages, contracts, and services.
- [x] Confirm no dedicated existing Control Plane test projects exist.
- [x] Classify imported source as move, adapt, relocate to public Event UI, or retire after parity.
- [x] Expand the private plan into a full implementation blueprint.
- [x] Move the active workstream out of the public repository into the private repository.

---

## Phase 0: Private Repository Contract and Provenance

### 0.1 Governance and ownership

- [ ] Create `$CONTROL_PLANE_REPO/AGENTS.md` with private-repository architecture, security, testing, documentation, ABOUTME, and verification rules.
- [ ] Replace the one-line README with the product boundary, private/commercial status, Event-only scope, local bootstrap, and documentation index.
- [ ] Add the owner-approved private license/commercial notice without inventing contractual terms.
- [ ] Record whether and how existing public Control Plane source may be imported into the private commercial repository.
- [ ] Record the technical owner and legal/product owner who approved the provenance decision.
- [ ] Document that public Event remains independently self-hostable and cannot reference private packages/projects.

### 0.2 Source manifest

- [ ] Record the public repository URL/path, commit SHA, branch, and import timestamp.
- [ ] Generate a file manifest and SHA-256 hashes for `$EVENT_REPO/Event.ControlPlane.Blazor/`.
- [ ] Generate a file manifest and SHA-256 hashes for `$EVENT_REPO/Event.ControlPlane.Client/`.
- [ ] Classify generated files, source files, configuration, Docker assets, static assets, lock files, and build artifacts in the manifest.
- [ ] Mark `Clients/EventApiClient.g.cs` as generated evidence that must not be manually edited.
- [ ] Record the current project references and package references for both projects.
- [ ] Review the manifest against the move/adapt/relocate/retire matrix in context.

### 0.3 SDK, build, and solution baseline

- [ ] Add `$CONTROL_PLANE_REPO/global.json` pinning SDK `10.0.300` unless an explicit upgrade is approved.
- [ ] Add `.editorconfig` with the private repository formatting/analyzer baseline.
- [ ] Add `Directory.Build.props` with nullable, implicit usings, deterministic builds, analyzers, ABOUTME/source policy support, and warning policy.
- [ ] Add `Directory.Packages.props` and select current .NET 10-compatible package versions from official sources.
- [ ] Add package lock policy and CI locked restore.
- [ ] Create `$CONTROL_PLANE_REPO/Event.ControlPlane.slnx` using `dotnet new sln --name Event.ControlPlane --format slnx`.
- [ ] Add `.dockerignore` and confirm `.gitignore` covers generated build/test artifacts without ignoring `dev/` or source.
- [ ] Create initial `docs/ARCHITECTURE.md`, `docs/SECURITY.md`, and `docs/OPERATIONS.md` with verified current state versus target state.

### Phase 0 acceptance

- [ ] Provenance/licensing decision explicitly permits or rejects the planned source import.
- [ ] Source manifests and hashes are reviewable before import.
- [ ] Private governance does not copy Event tenant-specific rules blindly.
- [ ] `dotnet --version` reports the pinned SDK.
- [ ] `dotnet sln Event.ControlPlane.slnx list` parses the empty/new solution.
- [ ] Documentation links and `git diff --check` pass.

---

## Phase 1: Source-Preserving Import and Private Baseline

### 1.1 Import both existing projects

- [ ] Copy `$EVENT_REPO/Event.ControlPlane.Blazor/` intact to `$CONTROL_PLANE_REPO/src/Event.ControlPlane.Blazor/`.
- [ ] Copy `$EVENT_REPO/Event.ControlPlane.Client/` intact to `$CONTROL_PLANE_REPO/src/Event.ControlPlane.Client/`.
- [ ] Verify every imported file against the Phase 0 manifest and hashes before semantic edits.
- [ ] Commit the intact import separately so future diffs distinguish source movement from refactoring.
- [ ] Add both imported `.csproj` files to `Event.ControlPlane.slnx`.
- [ ] Preserve `AddInteractiveServerComponents`, `AddInteractiveServerRenderMode`, and `AddAdditionalAssemblies(ControlPlaneClientAssembly.Value)` during import.
- [ ] Preserve the Client project as a Razor class library; do not add WASM SDK/host packages.

### 1.2 Establish migration characterization tests

- [ ] Create `tests/Event.ControlPlane.Migration.CharacterizationTests/` and add it to the solution.
- [ ] Characterize the complete current route catalog and route keys.
- [ ] Characterize `ControlPlaneClientAssembly.Value` and RCL component discovery.
- [ ] Render the current layout and one representative page from Overview, Operations, Plans, Tenant Configuration, Tenants, and Domains.
- [ ] Characterize HAL link lookup and mutation-affordance gating.
- [ ] Characterize command/result/error/severity mapping behavior.
- [ ] Characterize representative `ControlPlaneApiAdapter` success, validation, authorization, conflict, not-found, dependency, and unexpected-error mappings.
- [ ] Characterize current login redirect, cookie session, bearer forwarding, and logout behavior at the composition boundary.
- [ ] Record known obsolete labels/routes and assert them only as temporary migration behavior, not target behavior.

### 1.3 Replace public build dependencies

- [ ] Create private `src/Event.ControlPlane.ServiceDefaults/` with only host-agnostic health/telemetry/resilience defaults required by this product.
- [ ] Replace the `Explore.ServiceDefaults` project reference and namespaces.
- [ ] Create private configuration/secret abstractions and replace `Explore.Secrets` references.
- [ ] Reimplement only the used `Event.Web.BffHosting` behavior inside the private Blazor host; do not copy unused shared hosting complexity.
- [ ] Replace public repository relative paths in the imported `.csproj`, `nswag.json`, Dockerfile, and configuration.
- [ ] Centralize imported package versions into private `Directory.Packages.props`.
- [ ] Preserve generated-client compilation temporarily while preventing manual edits.
- [ ] Add architecture tests that allow documented temporary Event API contract coupling but reject Event project references after this phase.
- [ ] Add source tests rejecting references to `Event.Web.BffHosting`, `Explore.Secrets`, `Explore.ServiceDefaults`, and other `Explore.*` assemblies/namespaces.

### 1.4 Private baseline verification

- [ ] Run `dotnet restore --locked-mode` from the private repository.
- [ ] Run `dotnet build --configuration Release --verbosity quiet`.
- [ ] Run migration characterization tests and record exact counts.
- [ ] Run architecture tests and record exact counts.
- [ ] Launch the private Interactive Server host with stubbed/unavailable downstream API and confirm a controlled error surface.
- [ ] Confirm browser output contains no access or refresh token.
- [ ] Confirm the RCL routes/components render through the server host and no WASM resources are requested.
- [ ] Update context with imported commit, hashes, deviations, command results, and known temporary coupling.

### Phase 1 acceptance

- [ ] Both started projects exist in the private solution with preserved history evidence.
- [ ] Characterization tests protect representative behavior before refactoring.
- [ ] Private build passes without public Event project/package references.
- [ ] Interactive Server host plus Client RCL composition remains working.
- [ ] Public source remains untouched and available for rollback.

---

## Phase 2: UI Ownership Split and Independent Platform Skeleton

### 2.1 Build the ownership inventory

- [ ] Create a route/page/service/contract ownership matrix under private `docs/MIGRATION.md`.
- [ ] Mark Overview and reusable Operations presentation as private fleet candidates.
- [ ] Mark Plans, Tenant Configuration, Tenants, Domains, tenant navigation, and deployment-mode business admin for public Event ownership.
- [ ] Map every marked public feature to an existing or new `Explore.Blazor`/`Explore.Blazor.Client` destination.
- [ ] Define parity tests and HAL contract evidence required before deleting each private copy.
- [ ] Hide unfinished private fleet navigation by server/HAL capability rather than local role assumptions.

### 2.2 Port misplaced Event administration

- [ ] Port tenant plan list/detail/editor behavior into the public main Event UI.
- [ ] Port tenant plan version/validation/diff/assignment/application/rollback behavior into the public main Event UI.
- [ ] Port tenant configuration and setting lock/unlock behavior into the public main Event UI.
- [ ] Port tenant lifecycle/purge behavior into the public main Event UI.
- [ ] Port domain administration behavior into the public main Event UI.
- [ ] Port instance deployment-mode transition/runbook administration into the public main Event UI.
- [ ] Preserve HAL-gated controls, typed confirmations, accessibility, and error behavior in every port.
- [ ] Add public Event component/integration parity tests for each migrated feature.
- [ ] Remove each private route/page/service/contract only after its public parity test passes.
- [ ] Remove obsolete “Instance console,” “Tenant console,” and instance-admin navigation from the private shell.

### 2.3 Create private project skeleton

- [ ] Create and add `src/Event.ControlPlane.Domain/`.
- [ ] Create and add `src/Event.ControlPlane.Application/`.
- [ ] Create and add `src/Event.ControlPlane.Persistence/`.
- [ ] Create and add `src/Event.ControlPlane.Infrastructure/`.
- [ ] Create and add `src/Event.ControlPlane.API/`.
- [ ] Create and add `src/Event.ControlPlane.MigrationService/`.
- [ ] Create and add `src/Event.ControlPlane.AppHost/` for local development only.
- [ ] Create and add `tests/Event.ControlPlane.Architecture.Tests/`.
- [ ] Implement architecture tests for the project-reference matrix, namespaces, CQRS placement, forbidden Event references, Client-as-RCL boundary, and InteractiveServer-only rule.

### Phase 2 verification

- [ ] Run private architecture, characterization, Blazor component, and Blazor integration tests.
- [ ] Run relevant public Event component/integration tests for every relocated admin feature.
- [ ] Run Release builds in both repositories.
- [ ] Manually exercise one migrated tenant-admin and one instance-admin path in the public Event UI.
- [ ] Manually exercise private fleet shell navigation and confirm no tenant/instance business-admin route remains reachable.

---

## Phase 2B: Domain and Application Kernel

### 2B.1 Domain model

- [ ] Add UUIDv7 aggregate identity and UTC time conventions.
- [ ] Implement `PartnerAccount` for the initial single-partner boundary.
- [ ] Implement `CustomerAccount` with minimal commercial attribution metadata.
- [ ] Implement `InfrastructureConnection` without plaintext credentials.
- [ ] Implement versioned `EventDeployment` desired state.
- [ ] Implement `ManagedEventInstance` registration/trust/compatibility state.
- [ ] Implement `ProvisioningOperation` and `OperationAttempt` state/lease invariants.
- [ ] Implement hash-only, single-use `RegistrationChallenge` invariants.
- [ ] Implement directional `MachineCredentialMetadata` lifecycle.
- [ ] Implement bounded instance/backup snapshots and incidents.
- [ ] Implement time/scoped `SupportGrant` without impersonation.
- [ ] Implement append-only `AuditEntry` and `CommercialAttributionEntry` evidence.
- [ ] Implement `OutboxMessage` and `IdempotencyRecord` domain state where domain behavior is required.
- [ ] Add Domain unit tests for every aggregate transition and invariant.

### 2B.2 Application conventions and ports

- [ ] Add Application registration and MediatR scanning.
- [ ] Add feature folders for Partners, Customers, InfrastructureConnections, Deployments, ManagedInstances, Operations, Registration, HealthSnapshots, Backups, Incidents, SupportGrants, Audit, and CommercialAttribution.
- [ ] Add command/query/handler/DTO/specification conventions and architecture tests.
- [ ] Add manually instantiated FluentValidation validators for boundary requests.
- [ ] Add entity-returning repository ports and `IUnitOfWork`.
- [ ] Add `ICoolifyClient` as the explicit MVP provider port without a generic plugin abstraction.
- [ ] Add narrow `IEventManagementClient`.
- [ ] Add connector and machine credential-store ports.
- [ ] Add current actor, clock, UUID generator, operation lease, outbox dispatcher, idempotency, and audit ports.
- [ ] Add authorization, structured request logging, and performance pipeline behaviors.
- [ ] Keep external calls outside database transactions and schedule durable operations after commit.
- [ ] Add Application unit tests for validation, authorization, DTO mapping, preview determinism, operation scheduling, and error translation.

### Phase 2B verification

- [ ] Domain project has zero framework dependencies.
- [ ] Application references Domain only among product layers.
- [ ] Repositories return entities and handlers map DTOs.
- [ ] Cancellation tokens propagate through all asynchronous ports.
- [ ] Domain, Application, and architecture tests pass with exact counts recorded.

---

## Phase 3: PostgreSQL Persistence and Migration Ownership

### 3.1 DbContext and mappings

- [ ] Add `ControlPlaneDbContext` and design-time factory.
- [ ] Register pooled EF Core/Npgsql with snake_case naming, bounded timeout, transient retry, safe diagnostics, health, and OTel instrumentation.
- [ ] Create explicit entity configurations with lengths, keys, enums, indexes, constraints, delete behavior, and concurrency.
- [ ] Do not add Event tenant context, tenant query filters, RLS bypass, or global soft delete.
- [ ] Add repositories using entity-first results and `AsNoTracking` for reads.
- [ ] Add EF Core `IUnitOfWork` transaction implementation.

### 3.2 Durable operations, idempotency, outbox, credentials

- [ ] Persist operation type/version/input hash/state/step/lease/attempt/retry/external refs/error/cancel/terminal/reconciliation data.
- [ ] Implement atomic operation claim, heartbeat, lease expiry, and reclaim using PostgreSQL concurrency primitives.
- [ ] Persist route/actor/key/request hash/response/status/expiry for idempotency.
- [ ] Implement identical-request replay and conflicting-hash rejection.
- [ ] Implement atomic outbox creation and dispatch marking.
- [ ] Persist credential ciphertext or external reference plus scope/version/rotation/revocation metadata only.
- [ ] Prove no plaintext connector or machine credential is stored.

### 3.3 Migrations and migration service

- [ ] Create the initial focused PostgreSQL migration.
- [ ] Add database constraints for challenge consumption, uniqueness, leases, idempotency, and attribution.
- [ ] Seed only stable lookup values idempotently.
- [ ] Implement `Event.ControlPlane.MigrationService` with readiness wait, single-migrator lock, migration application, bounded seeding, telemetry, and clear failure.
- [ ] Make API readiness depend on completed migration state without API replicas applying migrations.

### 3.4 Persistence verification

- [ ] Create PostgreSQL Testcontainers fixture and reset strategy.
- [ ] Test migration from an empty database.
- [ ] Test repository reads/writes and UoW commit/rollback.
- [ ] Test optimistic concurrency and unique constraints.
- [ ] Test challenge atomic consumption and replay rejection.
- [ ] Test idempotency replay and request-hash conflict.
- [ ] Test operation lease claim/expiry/reclaim and no duplicate completed step.
- [ ] Test outbox transactionality.
- [ ] Test encrypted/reference-only credential persistence.
- [ ] Run migration service and API readiness ordering in AppHost.

---

## Phase 4: API Platform, ProblemDetails, Health, and Observability

### 4.1 API composition and middleware

- [ ] Keep API `Program.cs` thin through explicit extension classes.
- [ ] Add chained `IExceptionHandler` and RFC7807 writer.
- [ ] Add explicitly trusted forwarded headers.
- [ ] Add security headers.
- [ ] Add correlation ID normalization/generation and response propagation.
- [ ] Add Serilog structured request logging.
- [ ] Add safe response compression, HTTPS redirection, and HSTS policy.
- [ ] Add routing and request timeouts.
- [ ] Add authentication placeholder in the correct pipeline position.
- [ ] Add idempotency middleware/filter for classified writes.
- [ ] Add separate rate policies and RFC7807 429 responses.
- [ ] Add authorization placeholder in the correct pipeline position.
- [ ] Add output cache/ETag only to explicitly safe reads.
- [ ] Architecture-test middleware order and exclusion of Event tenant/MCP/business middleware.

### 4.2 ProblemDetails and health

- [ ] Map validation, auth, forbidden, not-found, conflict, dependency, timeout, rate, and unexpected failures to stable ProblemDetails.
- [ ] Include trace ID, timestamp, and optional correlation ID without secret/provider detail.
- [ ] Make .NET 10 handled-exception telemetry suppression an explicit tested decision.
- [ ] Add `/alive` for process liveness only.
- [ ] Add `/health` with bounded secret-free readiness status.
- [ ] Add `/metrics` for network-scoped Prometheus scraping.
- [ ] Add readiness checks for PostgreSQL, migration state, Data Protection, Keycloak discovery, credential store, operation runner, enabled Coolify connection, and instance freshness semantics.

### 4.3 Serilog and OpenTelemetry

- [ ] Configure Serilog as the single structured logging provider.
- [ ] Emit JSON console output suitable for OTLP/Loki routing.
- [ ] Enrich logs with correlation/request/trace/span/actor/operation identifiers where available.
- [ ] Add centralized redaction and canary secret tests.
- [ ] Configure OTel resource identity and environment/version attributes.
- [ ] Add ASP.NET Core, HttpClient, Npgsql, runtime, and process instrumentation.
- [ ] Add custom `Event.ControlPlane` ActivitySource/Meter for CQRS, operations, registration, provider, reconciliation, and backlog telemetry.
- [ ] Keep IDs out of metric labels and use low-cardinality dimensions.
- [ ] Add OTLP and Prometheus exporters with mode-aware configuration.
- [ ] Verify HTTP -> MediatR -> EF -> Coolify/Event trace continuity.

### Phase 4 verification

- [ ] Run API integration tests for middleware order and RFC7807 status mappings.
- [ ] Verify Healthy/Degraded/Unhealthy status behavior and 200/503 semantics.
- [ ] Inject a canary secret and verify absence from HTML, logs, traces, metrics, ProblemDetails, and health.
- [ ] Inspect one correlated trace and structured request log end to end.

---

## Phase 5: Keycloak Authentication and Authorization

### 5.1 Keycloak clients and API JWT

- [ ] Define `event-control-plane-api` audience/resource client.
- [ ] Define confidential `event-control-plane-blazor` Authorization Code + PKCE client.
- [ ] Configure API JWT validation for HTTPS authority/issuer, signature/JWKS, lifetime, audience, `azp`, subject/client identity, scopes, and five-minute skew.
- [ ] Add bounded OIDC discovery/JWKS warmup and readiness.
- [ ] Return normalized auth error codes and correlation only.

### 5.2 Authorization classes

- [ ] Add human operator policies and resource-scope authorization.
- [ ] Add infrastructure connection and high-risk lifecycle policies.
- [ ] Add one-time registration challenge policy/scheme separate from JWT human auth.
- [ ] Add Event-to-Control-Plane machine status scheme/policy.
- [ ] Add Control-Plane-to-Event management credential policy at the Event boundary.
- [ ] Add support grant policies with real actor, scope, reason/ticket, mode, expiry, revocation, and audit.
- [ ] Ensure human cookies, registration challenges, provider tokens, and machine credentials cannot substitute for one another.

### 5.3 Authentication verification

- [ ] Use a real Keycloak container for API integration tests.
- [ ] Test valid and invalid issuer, audience, `azp`, lifetime, scope, and signature.
- [ ] Test JWKS rotation/warmup behavior.
- [ ] Test human/machine/registration scheme separation.
- [ ] Test resource authorization and fail-closed HAL link materialization.
- [ ] Test support grant expiry/revocation/use audit.
- [ ] Verify no raw token or Keycloak provider response appears in diagnostics.

---

## Phase 6: OpenAPI, Swagger, HAL, and Generated Client

### 6.1 Contract and documentation

- [ ] Add native ASP.NET Core OpenAPI generation.
- [ ] Add stable named routes, operation IDs, tags, response metadata, timeouts, and authorization metadata.
- [ ] Add Swagger UI for allowed development/operator environments only.
- [ ] Add OpenAPI transformers for string enums, security schemes, HAL, ProblemDetails, nullability, and safe examples.
- [ ] Keep `/alive`, `/health`, and `/metrics` outside the product controller schema.
- [ ] Check in `src/Event.ControlPlane.API/schemas/openapi.json`.
- [ ] Add deterministic schema generation and CI stale-schema diff failure.

### 6.2 HAL authorization

- [ ] Define allowlisted relation names for every mutation.
- [ ] Implement candidate -> normalize -> batch authorize -> materialize flow.
- [ ] Fail closed when authorization cannot be evaluated.
- [ ] Include only authorized actions on customer, connection, deployment, instance, operation, backup, incident, support, and audit resources.
- [ ] Add API tests proving endpoint/HAL authorization parity.

### 6.3 Replace the imported generated Event client

- [ ] Preserve the original generated Event client only until private schema generation is stable.
- [ ] Update imported `nswag.json` to consume the checked-in private Control Plane schema.
- [ ] Generate the private Control Plane API client into the Blazor host.
- [ ] Rename namespaces/types away from Event API ownership.
- [ ] Compile the generated client without hand edits.
- [ ] Update feature wrappers/adapters to use the new generated client.
- [ ] Remove the obsolete generated Event API client only after characterization and compilation parity.

### Phase 6 verification

- [ ] OpenAPI generation is deterministic across two clean runs.
- [ ] CI fails when checked-in schema is stale.
- [ ] Swagger/OpenAPI declares human, machine, and registration security correctly without sample secrets.
- [ ] Generated client compiles and HAL links deserialize intact.
- [ ] API contract and Blazor wrappers pass integration tests.

---

## Phase 7: Interactive Server Blazor BFF and MudBlazor Product

### 7.1 Evolve the migrated host, do not replace it

- [ ] Preserve `Event.ControlPlane.Blazor` as the only executable UI host.
- [ ] Preserve `Event.ControlPlane.Client` as a Razor class library loaded through `AddAdditionalAssemblies`.
- [ ] Keep `AddInteractiveServerComponents` and `AddInteractiveServerRenderMode` only.
- [ ] Add architecture tests rejecting WebAssembly SDK/host packages, InteractiveAuto, and a second UI host.
- [ ] Correct obsolete Client project ABOUTME/README wording after source characterization.

### 7.2 Private confidential OIDC BFF/session

- [ ] Replace imported shared BFF helper usage with private cookie/OIDC/token/session code.
- [ ] Store access/refresh tokens in a server-side opaque session store.
- [ ] Put only an opaque session key in a Secure HttpOnly SameSite cookie.
- [ ] Implement serialized refresh per session, logout, revocation, expiration, and safe diagnostics.
- [ ] Persist Data Protection keys outside ephemeral container storage with a dedicated application name.
- [ ] Add `UserAccessTokenHandler` to generated API client transport with `UseCookies=false`.
- [ ] Avoid a generic YARP proxy initially; add a narrowly scoped antiforgery-protected browser endpoint only for a proven upload/download case.

### 7.3 MudBlazor fleet shell

- [ ] Register MudBlazor v9 and required theme/popover/dialog/snackbar providers.
- [ ] Replace obsolete tenant/instance console navigation with partner/customer/deployment/instance/operations navigation.
- [ ] Preserve/adapt common wrappers and define three-tier design tokens/theme.
- [ ] Keep pages thin and move state/API behavior into feature services.
- [ ] Wrap generated API client with `ConnectionsService`, `CustomersService`, `DeploymentsService`, `InstancesService`, `OperationsService`, and later focused services.
- [ ] Gate mutation buttons and menus only by HAL link presence.
- [ ] Add loading, empty, degraded, stale, denied, conflict, and unexpected-error states.
- [ ] Add skip link, landmarks, keyboard flow, focus restoration, live regions, labels, and accessible confirmation dialogs.
- [ ] Add ErrorBoundary behavior and safe reconnect/reload UX.

### 7.4 Blazor verification

- [ ] Add bUnit tests for wrappers, pages, HAL affordances, confirmations, accessibility, and state rendering.
- [ ] Add host integration tests for login, cookies, token storage/forwarding, logout, Data Protection restart, and render mode.
- [ ] Launch a real browser and verify login, navigation, denied state, one HAL-gated action, reconnect, keyboard flow, and zero console errors.
- [ ] Inspect browser storage/network and prove no access/refresh/provider/machine token is present.
- [ ] Confirm no WASM boot resources are loaded.

---

## Phase 8: Secure Coolify Connection and Discovery

- [ ] Implement typed Coolify options and validation without storing tokens in browser-visible configuration.
- [ ] Implement connector credential encryption/external-reference storage.
- [ ] Implement typed `HttpClient` auth handler that retrieves credentials per request.
- [ ] Implement bounded timeout, rate-limit, `Retry-After`, and normalized provider error behavior.
- [ ] Implement server-side create/validate/rotate/disable/revoke connection commands.
- [ ] Implement typed discovery for only required teams/projects/environments/services/databases/deployments/servers.
- [ ] Persist capability/validation snapshots and last-success metadata without sensitive provider payloads.
- [ ] Remove lifecycle HAL actions when the connection is disabled/degraded or lacks capability.
- [ ] Add sanitized contract fixtures or controlled Coolify integration tests.
- [ ] Manually validate a least-privilege team-scoped token and verify IP allowlist/expiry/rotation runbook.
- [ ] Verify no token appears in browser, DB plaintext, logs, traces, metrics, health, or support artifacts.

---

## Phase 9: Typed Event Deployment Specification and Preview

- [ ] Define one versioned built-in Event deployment specification.
- [ ] Support shared multi-tenant Event, per-customer/VPS, and many isolated projects on one server as typed modes.
- [ ] Define allowed Event services, databases, versions, resources, domains, and secret references.
- [ ] Reject arbitrary images, services, databases, containers, commands, terminals, and environment variables.
- [ ] Resolve desired Coolify resources from typed input and discovered capabilities.
- [ ] Generate deterministic desired-state hash and preview diff.
- [ ] Include create/update/no-op/blocked steps, compatibility, warnings, risks, and rollback notes.
- [ ] Omit all secret values from preview and audit.
- [ ] Persist drafts and approved revisions without mutating Coolify.
- [ ] Test deterministic output, unsupported capability, invalid topology, arbitrary-resource rejection, and secret redaction.
- [ ] Manually preview one disposable Event deployment and confirm no provider mutation occurred.

---

## Phase 10: Public Event Managed-Mode Prerequisites

- [ ] Complete all tenant and instance administration in public `Explore.Blazor`/`Explore.Blazor.Client` independent of Control Plane.
- [ ] Define the narrow Event management API contract and version/compatibility policy.
- [ ] Add optional managed-mode configuration defaulting off.
- [ ] Add registration client using `CONTROL_PLANE_URL`, `CONTROL_PLANE_INSTANCE_ID`, `CONTROL_PLANE_REGISTRATION_TOKEN`, and `CONTROL_PLANE_MANAGED_MODE` server-side values.
- [ ] Add registration challenge exchange and secure storage for the Event outbound credential.
- [ ] Add separate inbound management credential validation.
- [ ] Add identity/version/compatibility/aggregate-health endpoints.
- [ ] Add upgrade preflight/postflight, limited maintenance/backup coordination, support validation, and admin deep-link metadata.
- [ ] Exclude tenant/business administration and direct database access from the management contract.
- [ ] Add standalone Event tests proving Control Plane absence does not affect deployment/admin behavior.
- [ ] Add managed-mode registration, rotation, revocation, compatibility, and failure tests.
- [ ] Check in management OpenAPI/compatibility fixtures consumed by private contract tests.

---

## Phase 11: Durable Provisioning, Registration, and Reconciliation

### 11.1 Provisioning operation

- [ ] Require an approved preview revision and `Idempotency-Key`.
- [ ] Persist operation, desired hash, initial step, and audit in one transaction.
- [ ] Implement API-hosted operation runner with atomic lease, heartbeat, retry/backoff, cancellation, terminal failure, and reconciliation.
- [ ] Create/reconcile Coolify project, environment, Event services, PostgreSQL, domains, and allowed configuration through typed steps.
- [ ] Persist external references after each successful step.
- [ ] Never delete or mutate unknown/pre-existing provider resources during compensation.

### 11.2 Registration challenge exchange

- [ ] Generate a cryptographically random, short-lived, deployment-bound challenge.
- [ ] Persist only hash, expiry, attempt limit, state, and deployment binding.
- [ ] Inject registration environment values server-side through Coolify without browser exposure.
- [ ] Validate proof/binding/expiry/attempts using constant-time comparison.
- [ ] Atomically consume challenge and reject replay without revealing failed check.
- [ ] Establish separate directional scoped credential metadata.
- [ ] Return plaintext credential material exactly once over TLS.
- [ ] Start health/version reconciliation after registration.

### 11.3 Reconciliation and failure verification

- [ ] Compare desired deployment hash with observed provider/instance state.
- [ ] Surface drift and allowed recovery actions through HAL.
- [ ] Crash/restart the runner after each representative step and prove safe resume.
- [ ] Test duplicate command, duplicate provider response, timeout, rate limit, partial create, expired challenge, wrong deployment, replay, attempt exhaustion, rotation, and revocation.
- [ ] Provision one disposable Event stack end to end in controlled Coolify.
- [ ] Verify automatic registration and directional credential establishment.
- [ ] Tear down only resources created by the disposable test using typed references.

---

## Phase 12: One-Instance Operations

- [ ] Collect bounded health, version, compatibility, and freshness snapshots.
- [ ] Collect provider backup status metadata without backup contents.
- [ ] Implement restart and redeploy as durable idempotent operations.
- [ ] Implement backup coordination/status refresh as a durable operation.
- [ ] Implement upgrade preflight, approval, execution, and postflight with compatibility evidence.
- [ ] Implement directional machine credential rotation/revocation.
- [ ] Implement operational incidents and timeline updates.
- [ ] Implement deep links into the public Event admin UI rather than duplicate administration.
- [ ] Require typed confirmation/reason for destructive/high-risk actions.
- [ ] Audit every lifecycle action and support use.
- [ ] Remove HAL actions when state, authorization, support grant, health, compatibility, or provider capability disallows them.
- [ ] Test provider outage, stale health, failed restart, failed upgrade, lost response, operation replay, and recovery.
- [ ] Manually exercise health, restart/redeploy, backup status, upgrade preflight, and credential rotation on a disposable instance.

---

## Phase 13: Partner Multi-Customer and Multi-Instance Operations

- [ ] Implement customer CRUD with minimal commercial metadata.
- [ ] Attribute every deployment, instance, operation, audit entry, support grant, and commercial entry to the local partner/customer/deployment.
- [ ] Add fleet list/filter/status views across many managed instances.
- [ ] Add provider/partner/customer/deployment quota ceilings without Event tenant-plan duplication.
- [ ] Add time/scoped support grant create/use/revoke/expiry flows.
- [ ] Add immutable audit views/exports with bounded metadata.
- [ ] Add commercial attribution evidence views/exports without pricing or settlement calculations.
- [ ] Verify no cross-partner global scope or SaaS tenancy exists.
- [ ] Test customer/instance authorization boundaries and expired/revoked support grants.
- [ ] Test data export redaction and commercial-evidence immutability.
- [ ] Manually operate two customers and multiple disposable instances without cross-customer leakage.

---

## Phase 14: Production Hardening and Legacy Removal

### 14.1 CI, containers, and deployment

- [ ] Add locked restore, Release build, exact per-project tests, schema diff, analyzer, dependency, secret, and container vulnerability checks.
- [ ] Build separate API, Blazor, and MigrationService container images.
- [ ] Run containers as non-root with read-only filesystem where compatible and explicit persistent volumes only.
- [ ] Add independent AppHost local profile for PostgreSQL, Keycloak, telemetry collector, migration, API, and Blazor.
- [ ] Add manual Coolify bootstrap runbook for Control Plane API, Blazor, PostgreSQL, Keycloak config, Data Protection keys, migration ordering, and telemetry.
- [ ] Add readiness/liveness dependencies and graceful shutdown/drain behavior.

### 14.2 Recovery and operations

- [ ] Document and exercise PostgreSQL backup/restore.
- [ ] Document and exercise Data Protection key backup/restore.
- [ ] Document connector and machine credential rotation/revocation.
- [ ] Document failed provisioning continuation/compensation.
- [ ] Document Keycloak outage and provider-console recovery without a secret bypass login.
- [ ] Document migration failure and corrective-migration procedure.
- [ ] Document version compatibility and upgrade/rollback procedure.
- [ ] Add dashboards/alerts for API health, operation backlog/age/failures, registration rejects, provider errors/latency, reconciliation drift, DB health, and OIDC readiness.

### 14.3 Remove legacy public Control Plane projects

- [ ] Verify private imported source and characterization coverage against the Phase 0 manifest.
- [ ] Verify all misplaced tenant/instance administration has public Event UI parity.
- [ ] Verify private solution builds/tests/deploys independently.
- [ ] Verify public Event has no private project/package/runtime dependency.
- [ ] Remove `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client` from the public solution in a dedicated change.
- [ ] Remove obsolete public AppHost/profile/config/docs references to the old Control Plane BFF.
- [ ] Do not add forwarding projects, shared-source links, compatibility packages, or migration shims.
- [ ] Run full public Event build and exact required project tests.
- [ ] Run private build, all current-slice tests, and real browser/API smoke.
- [ ] Verify standalone Event and managed Event deployment modes independently.

### Phase 14 acceptance

- [ ] Private stack deploys, restores, upgrades, and exposes actionable telemetry independently.
- [ ] Legacy public projects are gone only after preservation and parity evidence.
- [ ] Public Event remains fully self-hostable/administered without private software.
- [ ] Production runbooks have been exercised, not merely written.

---

## Phase 15: Explicitly Deferred Evolution

Do not implement these without measured need and an approved plan update:

- [ ] Outbound Event agent/controller for restricted inbound environments.
- [ ] mTLS or Keycloak client credentials for machine trust.
- [ ] BYOC-specific orchestration.
- [ ] Second infrastructure provider.
- [ ] Minimal provider abstraction after a second provider is approved.
- [ ] Standalone operation worker after API-hosted runner limits are measured.
- [ ] Cross-partner tenancy.
- [ ] Contracted full-case moderation transfer.
- [ ] Generic catalog, marketplace, arbitrary workload, shell, terminal, or Coolify-clone behavior.

---

## Canonical Future Verification Commands

Run only commands whose projects exist in the current slice:

```bash
dotnet restore --locked-mode
dotnet build --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Architecture.Tests/Event.ControlPlane.Architecture.Tests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Migration.CharacterizationTests/Event.ControlPlane.Migration.CharacterizationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Domain.UnitTests/Event.ControlPlane.Domain.UnitTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Application.UnitTests/Event.ControlPlane.Application.UnitTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Persistence.IntegrationTests/Event.ControlPlane.Persistence.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Infrastructure.IntegrationTests/Event.ControlPlane.Infrastructure.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.API.IntegrationTests/Event.ControlPlane.API.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Blazor.ComponentTests/Event.ControlPlane.Blazor.ComponentTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Blazor.IntegrationTests/Event.ControlPlane.Blazor.IntegrationTests.csproj --configuration Release --verbosity quiet
```

Every completed phase must also be manually exercised through its real surface: API calls, browser interactions, PostgreSQL migrations/restores, Keycloak login/denial, Coolify preview/provisioning, registration replay, operation crash/recovery, or deployment restore as applicable.

---

## Workstream Completion Gate

The workstream is not complete until every Definition of Done item in the plan is evidenced, all non-deferred tasks above are checked, exact automated verification is recorded, and the complete product has been manually exercised from private Control Plane login through Coolify Event provisioning, automatic registration, fleet operation, backup/restore, and upgrade recovery while standalone public Event remains fully functional without Control Plane.

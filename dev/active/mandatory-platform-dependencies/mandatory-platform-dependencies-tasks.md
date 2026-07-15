<!-- ABOUTME: Tracks dependency-ordered implementation tasks for the mandatory Keycloak, Cerbos, Svix, and Coolify architecture. -->
<!-- ABOUTME: Makes provider cutovers, deletion gates, real integration tests, and alignment resumption explicit and maintainable. -->

# Mandatory Platform Dependencies - Task Checklist

Last Updated: 2026-07-15 Europe/Brussels

## Status Summary

- **Overall status:** Complete - mandatory provider implementation accepted.
- **Completed:** 56/56 implementation tasks.
- **Prerequisite:** Complete. The owner explicitly authorized full implementation on 2026-07-14 and Event-reference alignment Tasks 0.1-0.6 are complete.
- **Current priority:** Event-reference alignment A.1 Freeze Runtime/OpenAPI Posture Inventory.
- **Next recommended slice:** Alignment A.1-A.2.
- **Owner decisions:** Operator lifecycle/typed roles, bootstrap proof, Cerbos catalog/bundle/errors, Svix catalog/ambiguity/cutover, and external Coolify topology are resolved and authoritative.
- **Resume gate:** Phase F re-baselines and resumes the paused alignment backlog.

## Implementation Maintenance Rules

- [x] Read plan, context, and checklist before each slice.
- [x] Verify prerequisite tasks and scoped git status before editing.
- [x] Update all three mandatory dev docs after every meaningful task or architecture discovery.
- [x] Update the alignment context at cross-workstream pause/resume gates.
- [x] Never add runtime provider selection, factory, registry, local/null/disabled/dry-run/composite implementation, or silent fallback.
- [x] Keep provider SDK/transport types out of Domain and Application.
- [x] Test doubles are test-assembly-only; real integration paths use real Keycloak, Cerbos, Svix, and Coolify connectivity.
- [x] Delete superseded code/config/schema/routes/tests/docs in the parity-proven cutover slice; no compatibility aliases or dual runtime.
- [x] Never edit applied migrations; add focused corrective migrations.
- [x] Preserve public Event independence and required provenance.
- [x] Final slice summaries use Implemented / Verified / Remaining / Next / Docs updated.

## Prerequisite Review Gate

- [x] **0.0 Approve mandatory plan and task decomposition**
  - **Acceptance:** status changes to User-reviewed/Approved; corrections are reflected in plan/context/tasks.
  - **Validation:** owner review of architecture decisions, Phases A-F, deletion gates, and failure semantics.
- [x] **0.1 Complete Event-reference alignment Phase 0**
  - **Files:** `dev/active/event-reference-alignment/`
  - **Acceptance:** Tasks 0.1-0.6 complete; workstream paused; mandatory Phase A named as next owner.
  - **Validation:** alignment Phase 0 commands and current handoff.

The two prerequisite checkboxes are not part of the 56 mandatory implementation tasks.

## Phase A: Inventory and Deletion Ledger - COMPLETE

- [x] **A.1 Capture Mandatory-Stack Baseline**
  - **Files:** solution, AppHost, Compose, six current test projects, mandatory context/tasks.
  - **Acceptance:** build/tests, resource graphs, provider packages/configuration, current failure behavior, and concurrent work recorded.
  - **Validation:** current project-level Release commands.
  - **Effort:** S
  - **Dependencies:** Prerequisites 0.0-0.1

- [x] **A.2 Inventory Human Auth and Bootstrap Paths**
  - **Files:** Blazor/API authentication, actor model, Keycloak fixture/provisioner/config, auth tests/docs.
  - **Acceptance:** Keycloak BFF paths marked keep; human/partner/registration credentials separated; missing operator/bootstrap models marked new; every fallback has deletion owner.
  - **Validation:** source/reference inventory with keep/replace/delete status.
  - **Effort:** M
  - **Dependencies:** A.1

- [x] **A.3 Inventory Authorization Requests, Relations, and Local Decisions**
  - **Files:** `src/Event.ControlPlane.Application/Authorization/`, request types, DI registrations, support grants, endpoint/HAL relations, tests.
  - **Acceptance:** every request classified; every mutation relation mapped to request/resource/action; local authorizers have replace/delete disposition; scoped queries/invariants retained.
  - **Validation:** generated inventory reconciled with runtime endpoints and tests.
  - **Effort:** L
  - **Dependencies:** A.1

- [x] **A.4 Inventory Callback Parity and Deletion Graph**
  - **Files:** callback Domain/Application/Infrastructure/API/Persistence/generated client/UI/tests/docs/migrations.
  - **Acceptance:** all current events/states/payloads inventoried; outbox/audit/idempotency keep/adapt decisions recorded; sender/secrets/subscriptions/retries/logs/worker/health/routes/generated/schema/tests/docs classified; no dual engine.
  - **Validation:** event-by-event parity matrix and exact deletion graph.
  - **Effort:** L
  - **Dependencies:** A.1

- [x] **A.5 Inventory Provider Selectors, Fallbacks, and Test Doubles**
  - **Files:** production registrations/options/factories/clients, `UnconfiguredFleetClient`, test fixtures, downstream deployment models.
  - **Acceptance:** every runtime fallback has delete/constrain owner; fakes are test-only; downstream Event topology is not misclassified; no generic provider abstraction proposed.
  - **Validation:** source and DI/config architecture inventory.
  - **Effort:** M
  - **Dependencies:** A.1

- [x] **A.6 Approve Keep/Replace/Delete Ledger**
  - **Files:** mandatory plan/context/tasks and affected source/doc ledger.
  - **Acceptance:** every path has an owner phase; no provider ambiguity; deletions/corrective migrations explicit; parity criteria approved before B-D.
  - **Validation:** owner-reviewed ledger and phase prerequisites.
  - **Effort:** S
  - **Dependencies:** A.2-A.5
  - **Status:** Owner approved on 2026-07-14 through the explicit instruction to continue and fully implement the plan.

## Phase B: Keycloak-Only Human Authentication and Bootstrap - COMPLETE

- [x] **B.1 Define Operator and Application-Role Domain Model**
  - **Files:** `src/Event.ControlPlane.Domain/Accounts/OperatorAccounts.cs` (new); focused tests.
  - **Acceptance:** UUIDv7 and unique Keycloak subject; Pending/Active/Disabled lifecycle; fixed typed role rows encode full Owner, bounded Administrator, operations-only OperationsEngineer, grant-bound SupportEngineer, and read-only Auditor; Pending/Disabled have no authority; no speculative membership model or framework/provider types.
  - **Validation:** Domain/Application unit tests and architecture tests.
  - **Effort:** L
  - **Dependencies:** A.2, A.6
  - **Status:** Complete 2026-07-14. Implemented Pending/Active/Disabled `OperatorAccount`, monotonic lifecycle/role mutations, and read-only typed `OperatorRoleAssignment` rows for the exact five-role catalog. Verified by 81 Application unit tests, 31 Architecture tests, and a warning-free Release solution build.

- [x] **B.2 Persist Operator Identity and Initialization State**
  - **Files:** account configurations, DbContext, repositories, new corrective migration.
  - **Acceptance:** UUIDv7/concurrency/unique subject/typed role rows/single initialization constraints; first Owner+proof consumption+permanent close atomic; role/status writes lock initialization row for last-active-Owner; no-tracking entity reads; applied migrations untouched.
  - **Validation:** Persistence integration and migration characterization tests.
  - **Effort:** L
  - **Dependencies:** B.1
  - **Status:** Complete 2026-07-14. Added entity-returning operator/initialization ports and EF mappings with `xmin`, unique subject, exact database checks, composite typed-role key, a seeded coherent singleton, and transaction-required row locking. Generated focused migration `20260714165358_AddOperatorIdentityAndInitialization`; EF reports no pending model changes and produces an idempotent script. Verified by 83 Application, 25 API integration, and 31 Architecture tests plus a warning-free Release build.

- [x] **B.3 Enrich Current Actor from Control Plane DB**
  - **Files:** `Application/Abstractions/ExecutionContext.cs`, new actor-enrichment port/service, API actor implementation.
  - **Acceptance:** token role is only coarse admission; newly observed subject may receive Pending enrollment only; roles/status/existing ownership/support grant come from DB; unknown/Pending/Disabled denied; partner/registration actors distinct.
  - **Validation:** Application and API integration tests.
  - **Effort:** L
  - **Dependencies:** B.2
  - **Status:** Complete 2026-07-14. Added a request-scoped entity-free profile backed by private operator lifecycle/roles, serialized first-observation Pending enrollment, selected active subject-bound support context, Active-profile admission, and human HTTP role projection that ignores token roles. Partner-machine classification remains unchanged. Verified by 87 Application, 26 API integration, 38 Infrastructure integration, and 31 Architecture tests plus a warning-free Release build.

- [x] **B.4 Define One-Time Bootstrap Domain/Application Contract**
  - **Files:** `src/Event.ControlPlane.Application/Features/Initialization/`, Domain bootstrap proof, repository/secret ports, EF configuration/repository/migration.
  - **Acceptance:** authenticated Keycloak subject required; deployment secret stays outside application tables and is verified constant-time; random proof is subject-bound, one-time, 10 minutes, hash-only at rest; first Owner+consumption+closure atomic; rotation only while open; closure cannot reopen.
  - **Validation:** unit and persistence integration tests.
  - **Effort:** L
  - **Dependencies:** B.2-B.3
  - **Status:** Complete 2026-07-14. Added an exact ten-minute subject-bound one-time SHA-256 proof, callback-only deployment-secret port with constant-time verification and open-only current-secret-verified rotation, and an authenticated-human Application service that serializes issue/claim/replay through the singleton row lock. First claim atomically activates the existing Pending operator as Owner, consumes the proof, and permanently closes initialization; same-owner replay is idempotent. Migration `20260714172121_AddBootstrapProofs` persists only hash/subject/expiry/consumption. Verified by 93 Application, 26 API integration, and 31 Architecture tests, no EF model drift, an idempotent script, and a warning-free Release build.

- [x] **B.5 Implement Bootstrap API and Stable Problems**
  - **Files:** `src/Event.ControlPlane.API/Initialization/ControlPlaneInitializationEndpointExtensions.cs` (new), results/problems/tests.
  - **Acceptance:** human bearer required; rate/timeout metadata; no secret logging/echo/plaintext/OpenAPI example; stable closed/invalid/expired/consumed/conflict problems; affordance only while open.
  - **Validation:** API integration/OpenAPI tests.
  - **Effort:** L
  - **Dependencies:** B.4
  - **Status:** Complete 2026-07-14. Added a bootstrap-only human bearer policy for Pending operators and Active-Owner replay without weakening Active-only product authorization. Added authenticated initialization status, issue-proof, claim-first-owner, and open-only secret-rotation endpoints with registered HAL relations, registration-rate and timeout metadata, stable secret-safe RFC7807 outcomes, redacted request representations, and write-only/password/no-example OpenAPI credential schemas. HAL setup actions disappear permanently when initialization closes. Verified by 94 Application, 32 API integration, and 31 Architecture tests, a warning-free Release build, and clean diagnostics/diff checks.

- [x] **B.6 Integrate Bootstrap into Private BFF Without Weakening Sessions**
  - **Files:** auth endpoints, ticket/session services, initialization page/service (new).
  - **Acceptance:** existing OIDC/session/refresh CAS/antiforgery preserved; deployment secret and proof stay server-side; plaintext proof only in protected BFF ticket and never JS; 10-minute expiry/signout clears it; no setup-login UI.
  - **Validation:** Blazor integration and real-browser security tests.
  - **Effort:** L
  - **Dependencies:** B.5
  - **Status:** Complete 2026-07-14. Added normal-Keycloak-authenticated, antiforgery-protected POST-only BFF endpoints and a dedicated server-side API client using the existing bearer handler. The subject-bound plaintext proof is returned to no caller and persists only within the Data Protection encrypted opaque ticket with the strict API expiry. Existing ticket lease/version CAS preserves it across token refresh; terminal claim, expiry, signout, and failed cleanup remove it fail-closed. No setup login, local password, second cookie, JavaScript proof, or browser token path was added. Verified by 46 Blazor integration tests, 31 Architecture tests, a warning-free Release build, scoped formatting, clean diff checks, and Playwright browser-boundary checks with no credential/proof response exposure.

- [x] **B.7 Implement Operator Enrollment and Administration**
  - **Files:** operator commands/queries/endpoints, persistence, HAL resources, focused tests.
  - **Acceptance:** new subjects remain Pending; authorized Owner administration activates/disables and assigns fixed roles; Administrator cannot assign/remove Owner or use break-glass; SupportEngineer still requires active scoped grant; writes preserve concurrency and last-active-Owner.
  - **Validation:** Application/API/Persistence/HAL tests.
  - **Effort:** XL
  - **Dependencies:** B.2-B.3
  - **Status:** Complete 2026-07-14. Added exact-subject Pending self-observation and active Owner-only bounded administration for activation, enablement, disablement, and fixed typed role changes. Application authorization enforces the role matrix and support-grant requirement; every mutation revalidates Owner, locks the closed initialization singleton, checks the expected revision, retains EF `xmin`, and protects the final active Owner. HAL links are Application-derived. OpenAPI and the checked Blazor client are deterministic. Verified by 100 Application tests, 34 API integration tests, 31 Architecture tests, and a warning-free Release build.

- [x] **B.8 Implement Audited Offline Last-Owner Recovery**
  - **Files:** offline maintenance command/host, audit persistence, tests, operations contract.
  - **Acceptance:** app-stopped/exclusive command only; no HTTP/BFF/setup/runtime path; locks initialization row; preserves closed initialization; immutable secret-safe audit; atomic failure.
  - **Validation:** maintenance command and real PostgreSQL tests.
  - **Effort:** L
  - **Dependencies:** B.2, B.7
  - **Status:** Complete 2026-07-14. Added the offline-only Maintenance executable and an Application recovery service that accepts an existing operator UUIDv7 plus expected revision, derives the actor locally, and has no API/BFF/setup exposure. API processes hold shared PostgreSQL advisory leases; maintenance must acquire the exclusive lease before it locks the permanently closed initialization singleton. Operator restoration and immutable secret-safe evidence commit in one transaction, while every denial/failure preserves the Owner set. Real PostgreSQL tests prove lease exclusion, row locking, `xmin`, success evidence, and rollback; disposable live CLI QA proved exits 2/0/3 for invalid/success/runtime-held scenarios. Verified by 104 Application, 2 real Persistence, 34 API integration, and 32 Architecture tests plus a warning-free Release build.

- [x] **B.9 Harden Keycloak Provisioning and Configuration**
  - **Files:** realm fixture/provisioner, AppHost, Compose, validators, options.
  - **Acceptance:** confidential Authorization Code + PKCE; dedicated API/browser clients; distinct partner credentials; no human direct grant; mismatch fails before network; superseded values deleted.
  - **Validation:** Architecture tests and production validator cases.
  - **Effort:** L
  - **Dependencies:** B.3-B.8
  - **Status:** Complete 2026-07-14. The private realm/provisioner now own exactly three fixed clients: bearer-only API audience, confidential Authorization Code plus S256 PKCE BFF, and distinct confidential partner service account. Human direct grants, superseded password-flow test clients, development auth bypasses, configurable client IDs, and AppHost allowlists were deleted. Both confidential clients have inherited scopes removed before exact attachment. API/Blazor validate canonical clients and the dedicated realm before discovery. Live Keycloak 26.5.2 import proved the effective flags and exact five/four scope sets, and the isolated host was stopped cleanly. Verified by 104 Application, 36 API, 47 Blazor, and 32 Architecture tests, static JSON/shell/Compose checks, deterministic contracts, and a warning-free Release build.

- [x] **B.10 Add Real Keycloak Integration Tests**
  - **Files:** `tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/` (new).
  - **Acceptance:** real Keycloak login/token/audience/azp/scope/enrichment/bootstrap/refresh/logout/Pending/disabled/operator administration/last-Owner/outage paths; no auth bypass; sensitive artifacts opaque.
  - **Validation:** real AppHost-hosted provider integration tests.
  - **Effort:** XL
  - **Dependencies:** B.6-B.9
  - **Status:** Complete 2026-07-14. Added an isolated AppHost Keycloak/PostgreSQL graph and a real provider contract test with no authentication bypass. The test drives confidential Authorization Code plus S256 PKCE through production Blazor OIDC, validates real provider tokens through production API handlers, exercises Pending/Active/Disabled operator authority and first/final Owner invariants in PostgreSQL, proves invalid issuer/audience/`azp`/scope/subject denial, performs real refresh/revocation, stops Keycloak to prove no fallback, and checks opaque browser/session storage. The provider run exposed Keycloak 26 access tokens missing `sub`; one explicit BFF subject mapper now converges in fixture/provisioner, and `sid` was removed as an identity fallback. Verified by the real suite plus 104 Application, 36 API, 47 Blazor, 38 Infrastructure, 1 ordinary Persistence, and 32 Architecture tests, deterministic contracts, static checks, scoped format, warning-free Release build, and clean Aspire teardown.

- [x] **B.11 Delete Superseded Human Auth and Initialization Paths**
  - **Files:** A.2 deletion-ledger paths and corrective migrations if required.
  - **Acceptance:** Keycloak is only human auth; no setup-secret login; machine/protocol credentials retained correctly; architecture test prevents reintroduction.
  - **Validation:** architecture, API, Blazor, and Keycloak integration tests.
  - **Effort:** M
  - **Dependencies:** B.10
  - **Status:** Complete 2026-07-14. Reconciled the A.2 deletion ledger and found no local human password, ASP.NET Identity, human API-key, setup-login, password/direct-grant, or obsolete auth configuration path. Deleted the remaining `sid` fallback from bootstrap cookie identity and the unreachable unconfigured-provider login response. Added an architecture guard that prevents those paths and Identity packages from returning while retaining registration challenges, encrypted machine credentials, partner authentication, provider connectors, and callback signing. The real Keycloak parity test, 104 Application, 36 API, 47 Blazor, 38 Infrastructure, and 33 Architecture tests, deterministic contracts, scoped formatting, warning-free Release build, diagnostics, diff check, and Aspire cleanup all passed.

- [x] **B.12 Document Keycloak and Bootstrap Operations**
  - **Files:** architecture/security/API/production operations/troubleshooting/dev docs.
  - **Acceptance:** identity ownership, Pending enrollment/activation/fixed roles, ceremony, readiness, provisioning, MFA, open-only secret rotation, audited offline last-Owner recovery, closure, and managed/external topology documented without fallback.
  - **Validation:** docs/path review and operator walkthrough.
  - **Effort:** M
  - **Dependencies:** B.7-B.11
  - **Status:** Complete 2026-07-14. Reconciled architecture, security, API, operations, production runbook, troubleshooting, README, and durable handoff guidance against B.1-B.11. The documented first-owner ceremony and offline final-Owner recovery are distinct; managed/external Keycloak share the same product contract; no local/setup/password fallback is offered. The review also found and fixed the missing production deployment-secret store: the API now initializes purpose-protected ciphertext once from `CONTROL_PLANE_INITIALIZATION_SECRET`, preserves open-state rotations across restarts, and validates the distinct secret before network access. The real provider suite, 104 Application, 36 API, 47 Blazor, 39 Infrastructure, and 34 Architecture tests, static realm/shell/Compose checks, deterministic contracts, scoped formatting, warning-free Release build, diagnostics, diff check, and Aspire cleanup all passed.

## Phase C: Cerbos-Only Fine-Grained Authorization - COMPLETE

- [x] **C.1 Freeze Authorization Action/Resource Catalog**
  - **Files:** `src/Event.ControlPlane.Application/Authorization/ControlPlaneAuthorizationCatalog.cs` (new), inventory tests.
  - **Acceptance:** one closed static catalog keyed by request type and HAL relation; every sensitive request/relation exactly once; missing/duplicate mappings fail architecture/startup tests; attributes and bootstrap/machine/unrestricted classifications explicit; no Cerbos SDK types.
  - **Validation:** architecture/inventory tests.
  - **Effort:** XL
  - **Dependencies:** A.3, B.3
  - **Status:** Complete 2026-07-14 and kept current through D.9. The closed provider-neutral catalog covers 78 protected requests, the registration-challenge command, four direct initialization operations, and 43 mutation entries. Application and API startup fail on request/relation drift; Architecture and API inventories enforce exact parity.

- [x] **C.2 Define Cerbos Anti-Corruption Contracts**
  - **Files:** `src/Event.ControlPlane.Application/Authorization/CerbosAuthorizationContracts.cs` (new).
  - **Acceptance:** private principal/resource/action/check/result primitives; single and batch checks; allow/deny/unavailable distinct; one expected runtime client; no selector or SDK type.
  - **Validation:** Application unit and architecture tests.
  - **Effort:** M
  - **Dependencies:** C.1
  - **Status:** Complete 2026-07-14. Added private Application records for bounded Cerbos attributes, principal, resource, action, single checks, and correlated batch items/results, plus the sole `ICerbosDecisionClient` port. Allow, deny, and unavailable are separate outcomes. Architecture guards reject additional Cerbos interfaces, provider selectors/factories, and HTTP/gRPC/protobuf leakage. No implementation, registration, SDK dependency, or behavior change was added. Verified by 107 Application and 38 Architecture tests, warning-free Release build, scoped formatting, and deterministic contracts.

- [x] **C.3 Implement Principal and Resource Context Mapping**
  - **Files:** new context builders and feature-owned attribute contributors.
  - **Acceptance:** bounded normalized actor/role/status/support/owner/lifecycle facts; missing/wrong-owner is 404; contributors only load facts and never decide or call Cerbos.
  - **Validation:** feature unit tests and cross-owner cases.
  - **Effort:** XL
  - **Dependencies:** B.3, C.2
  - **Status:** Complete 2026-07-14 and closed by C.11 parity. One open-generic provider-neutral contributor delegates to an exact typed resolver for every catalog request requiring facts. Existing owner-scoped repositories provide real resource, partner, customer, and lifecycle data; absent/wrong-owner returns not-found, and the stale workspace requirement was removed rather than fabricated. Startup and Architecture tests enforce exact non-reflective coverage and prohibit contributor decisions or Cerbos calls. Verified by 121 Application and 45 Architecture tests plus real cross-owner PostgreSQL evidence.

- [x] **C.4 Replace AuthorizationBehavior Decision Path**
  - **Files:** `src/Event.ControlPlane.Application/Behaviors/AuthorizationBehavior.cs`, contracts/registrations.
  - **Acceptance:** every sensitive request classified once; centralized Cerbos decision; no per-command Cerbos authorizer; machine/bootstrap explicit; no bypass.
  - **Validation:** Application and architecture tests.
  - **Effort:** XL
  - **Dependencies:** C.1-C.3
  - **Status:** Complete 2026-07-14. The centralized behavior requires exactly one catalog entry, maps bounded actor/resource context, calls the sole Cerbos port once, and distinguishes not-found, deny, and unavailable. All 82 per-request authorizer registrations were removed with no fallback. C.11 completed exact typed contributor coverage and real owner-scope parity. Verified by 121 Application, 45 Architecture, and 42 API integration tests.

- [x] **C.5 Implement Batched HAL Authorization**
  - **Files:** authorization decision service and API HAL/resource builders.
  - **Acceptance:** request and HAL share catalog/actions; bounded deduplicated batch; unavailable yields no mutation links; UI remains link-only authority.
  - **Validation:** API/HAL integration and policy matrix tests.
  - **Effort:** XL
  - **Dependencies:** C.3-C.4
  - **Status:** Complete 2026-07-15 and kept current through D.9. All current 43 mutation catalog entries share request-enforcement actions and non-serialized candidates. One bounded filter deduplicates and batches decisions; denial removes only mutations, while invalid/unavailable decisions remove all mutations and return 503. The UI remains link-only authority.

- [x] **C.6 Implement Infrastructure Cerbos Client**
  - **Files:** `src/Event.ControlPlane.Infrastructure/Authorization/CerbosDecisionClient.cs` (new), options/registration.
  - **Acceptance:** official CheckResources batch boundary; bounded timeout/cancellation/telemetry; failures become unavailable; no allow cache; SDK remains Infrastructure; one runtime implementation.
  - **Validation:** unit and real Cerbos integration tests.
  - **Effort:** L
  - **Dependencies:** C.2
  - **Status:** Complete 2026-07-14, pulled forward with C.4 for resolvable fail-closed runtime DI. The official `Cerbos.Sdk` 1.10.2 adapter supports bounded correlated batches, timeout/cancellation, private primitive mapping, secret-safe low-cardinality warnings, and unavailable outcomes for transport/protocol failures. Exactly one runtime registration exists with no allow cache or local/null/disabled implementation. Verified by 42 Infrastructure integration and 41 Architecture tests.

- [x] **C.7 Add Fail-Closed API and Health Semantics**
  - **Files:** API problems/exception handling, health/readiness, HAL tests.
  - **Acceptance:** stable 404 missing/wrong-owner, 403 existing valid resource policy denial, and 503 `authorization_service_unavailable`; no mutation links or local/Keycloak-role fallback; secret-safe health.
  - **Validation:** API and real Cerbos outage tests.
  - **Effort:** L
  - **Dependencies:** C.4-C.6
  - **Status:** Complete 2026-07-15. Authorization errors retain stable 401/404/403/503 semantics, with Cerbos inability mapped to `authorization_service_unavailable` rather than denial. C.5 removes every mutation link on unavailable. C.9 upgraded the fixed non-sensitive readiness probe to expected-allow against an explicit bundle version: allow verifies the loaded release, while deny/unavailable/fault is unhealthy and only bounded version/status fields are exposed. Tests prove no endpoint or exception detail and no fallback. Verified by 42 API integration, 42 Architecture, 118 Application, and 42 Infrastructure tests before C.9 version assertions.

- [x] **C.8 Add Private Cerbos Policies and Policy Tests**
  - **Files:** `policies/cerbos/resource_policies/`, optional derived roles, `policies/cerbos/tests/` (new).
  - **Acceptance:** every catalog action/resource covered with allow/deny, owner/lifecycle/support/disabled/partner/machine cases; compile/tests pass; no runtime editor.
  - **Validation:** `cerbos compile` and policy test runner.
  - **Effort:** XL
  - **Dependencies:** C.1, C.3
  - **Status:** Complete 2026-07-15. Added 24 explicit resource policies plus one derived-role definition under the sole private policy repository. Exact catalog/action coverage is architecture-tested. Cerbos 0.53.0 compile executes 217 allow/deny decisions across fixed roles, operator lifecycle, disabled actors, operations/audit boundaries, projected active support grants, cross-owner and revoked/expired denial, partner scopes, registration challenge, and open/closed bootstrap. A pinned repository script is the one validation entrypoint; no runtime editor or alternate source exists. C.9 owns deployment and bundle-version activation.

- [x] **C.9 Provision Versioned Cerbos Policy Bundle**
  - **Files:** AppHost/Compose, `docker/cerbos/` (new), policy version/provisioning/release gate.
  - **Acceptance:** invalid policy blocks deployment; immutable bundle version expected/loaded in readiness; approved bundle mounted read-only; local/managed/external Cerbos use identical source.
  - **Validation:** provisioner tests and real AppHost startup.
  - **Effort:** L
  - **Dependencies:** C.8
  - **Status:** Complete 2026-07-15. Release `20260715_1` is the single policy/default/client/deployment version. AppHost and Compose run the same Cerbos 0.53.0 digest with networkless compile/test gating, read-only bundle/config mounts, disabled watching/Admin API, and API health ordering. Every SDK resource selects the expected version; readiness reports expected and verified-loaded versions only after an expected-allow sentinel. Policy tests pass 217/217, malformed disposable policy is rejected, Compose validates, the provider-only AppHost suite passes, and a disposable live PDP allows only the approved version.

- [x] **C.10 Delete Local Decision Engine and Registrations**
  - **Files:** local human/partner authorizers, generic request-authorizer contract/registrations, A.3 tests/docs.
  - **Acceptance:** no local fine-grained decision or giant DI block; no Keycloak-role fallback; scoped queries/invariants retained; architecture test prevents reintroduction.
  - **Validation:** full Application/API/architecture/Cerbos suites.
  - **Effort:** L
  - **Dependencies:** C.4-C.9, C.11
  - **Status:** Complete 2026-07-15. Deleted the generic request-authorizer/decision contracts, human/enrollment/Owner authorizers, partner-machine authorizer, and residual onboarding scope decision helper after C.11 real parity. Retained only request markers, fixed partner scopes/permissions, enriched actor and owner-scoped resource facts, support grants, transactions, and Domain lifecycle invariants. Architecture now rejects removed files/types, local decisions, and coarse Keycloak-role claims in Application. Application 115, Architecture 46, API 42, and the real Keycloak/PostgreSQL/Cerbos suite pass with no local fallback.

- [x] **C.11 Add Real Cerbos Integration and Outage Tests**
  - **Files:** PlatformDependencies and API integration tests.
  - **Acceptance:** real policies/provider; all application roles; allow/deny for every mutation relation; cross-owner denial; outage 503/no links/no cached allow; recovery proven.
  - **Validation:** real AppHost-hosted Cerbos tests.
  - **Effort:** XL
  - **Dependencies:** C.5-C.9
  - **Status:** Complete 2026-07-15. The provider-only AppHost suite waits for the digest-pinned `20260715_1` PDP and drives the production SDK client against every current mutation catalog entry. Owner, Administrator, OperationsEngineer, SupportEngineer, Auditor, Pending enrollment, PartnerMachine, RegistrationChallenge, and BootstrapHuman boundaries are represented; every mutation has allow and deny proof. A real PostgreSQL owner-scope case returns not-found before policy. Stopping Cerbos after an allow returns unavailable from the same uncached client, and restarting restores allow without a process restart. The test exposed and fixed SDK response collisions for equal IDs across resource kinds plus first-item-only fact loss for several actions on one resource. The real suite, 121 Application, 45 Architecture, 42 API, and 44 Infrastructure tests, policy compile, deterministic contracts, and warning-free Release build pass.

- [x] **C.12 Document Cerbos Authorization Operations**
  - **Files:** architecture/API/security/operations/troubleshooting/policy contributor/dev docs.
  - **Acceptance:** catalog/context/policy review-compile-test-provision/outage/version/rollback documented; no local fallback guidance.
  - **Validation:** docs and operator/contributor walkthrough.
  - **Effort:** M
  - **Dependencies:** C.7-C.11
  - **Status:** Complete 2026-07-15. Added `docs/CERBOS_POLICY_CONTRIBUTING.md` as the reproducible catalog/fact/policy/HAL review and release workflow, including pinned compile/tests, real-provider parity, coordinated bundle-version updates, activation evidence, and whole-release rollback. Security documents the immutable sole-provider boundary; production troubleshooting and alerts cover validation, exact-version readiness, outage, denial, owner-scoped not-found, and same-process recovery. A documentation architecture guard requires these contracts and rejects local decisions, Keycloak-role fallback, disabled checks, or cached-allow instructions.

## Phase D: Svix-Only Outbound Webhooks - COMPLETE

- [x] **D.1 Approve Bounded Event Catalog and Envelope**
  - **Files:** `src/Event.ControlPlane.Application/Webhooks/ControlPlaneWebhookEventCatalog.cs` (new), schema docs/tests.
  - **Acceptance:** exactly ten existing onboarding events (accepted, approved, provisioning, retried, waiting_for_provider, waiting_for_registration, waiting_for_tenant, completed, failed, cancelled); Created internal; minimal eventId/eventType/schemaVersion/occurredAt/partnerId/optional customerId/correlationId/data envelope; no transport IDs or speculative events.
  - **Validation:** owner-approved catalog and schema tests.
  - **Effort:** L
  - **Dependencies:** A.4, A.6
  - **Status:** Complete 2026-07-15. Added the exact ten-event provider-neutral Application catalog and strongly typed UUIDv7 envelope/data schema; `Created` and speculative events remain excluded. Every entry carries durable trigger, owner, recipient, schema, additive-only compatibility, and executable example. Tests prove exact parity, bounded correlation, business fields only under `data`, and absence of transport IDs, secrets, credentials, tokens, provider responses, contact data, external references, and hashes. The legacy callback enqueuer delegates only event-name mapping to the catalog, so D.1 introduces no publisher or dual delivery path. `docs/WEBHOOK_EVENTS.md` records examples, authenticated detail retrieval, compatibility, and cutover boundaries. Application 119/119, Architecture 47/47, Release build, scoped format, deterministic contracts, diagnostics, and diff checks pass.

- [x] **D.2 Create Domain Publication Aggregate**
  - **Files:** `src/Event.ControlPlane.Domain/Webhooks/OutboundWebhookPublication.cs` (new).
  - **Acceptance:** stable UUIDv7 identity, owner/type/schema/hash/length/status/opaque Svix refs/claims/ambiguity/terminal evidence; no SDK/endpoint/secret/response body.
  - **Validation:** Domain/Application unit tests.
  - **Effort:** L
  - **Dependencies:** D.1
  - **Status:** Complete 2026-07-15. Added the provider-neutral publication aggregate with one UUIDv7 event/publication identity, truthful owner scope, immutable type/schema/hash/length, recoverable claim leases, one attempt per claim, retry and ambiguity timing, opaque provider references, and idempotent Published/DeadLettered evidence. Tests reject wrong owners, premature claims, repeated attempts, conflicting terminal evidence, oversized bounded evidence, and any public payload/endpoint/secret/response-body surface. Application 123/123, Architecture 47/47, scoped formatting, the warning-free Release build, deterministic contracts, diagnostics, and diff checks pass; D.3 owns persistence and migrations.

- [x] **D.3 Persist Publication, Application Mapping, and Corrective Migration**
  - **Files:** new Persistence configuration/repository/DbContext/migration.
  - **Acceptance:** exact bytes/hash and owner/event/idempotency constraints; opaque app/message refs; claim/reconcile indexes; no endpoint/signing secret; applied migrations untouched.
  - **Validation:** Persistence integration and migration tests.
  - **Effort:** XL
  - **Dependencies:** D.2
  - **Status:** Complete 2026-07-15. Added deterministic owner/idempotency identity, opaque one-to-one partner application mapping, exact canonical shadow bytes, PostgreSQL SHA-256/length constraints, `xmin`, and due/reconcile indexes. Repository ports and EF implementations cover application lookup, publication/idempotency/byte reads, due and ambiguous work, optimistic claims, and validated byte insertion. New migration `20260715015238_PersistOutboundWebhookPublications` contains only the two focused tables and their FK/unique/check/index contract; no applied migration or endpoint/signing/provider-sensitive ownership changed. Model and disposable PostgreSQL tests prove uniqueness, byte/hash rejection, due/reconcile recovery, and one-winner claim concurrency.

- [x] **D.4 Create Canonical Payload and Transactional Enqueuer**
  - **Files:** new `src/Event.ControlPlane.Application/Webhooks/` builder/enqueuer; existing onboarding parity source.
  - **Acceptance:** deterministic exact bytes/hash/identity; business change and publication atomic; duplicate trigger idempotent; schema/redaction enforced.
  - **Validation:** Application/Persistence tests.
  - **Effort:** XL
  - **Dependencies:** D.1-D.3
  - **Status:** Complete 2026-07-15. Added deterministic typed-envelope serialization, exact SHA-256/length, and event UUID identity/idempotency through a provider-free staged enqueuer. Existing publications are accepted only when immutable scope/type/schema/fingerprint and exact stored bytes match. The repository consults tracked entities and shadow bytes, so duplicate observation before commit remains one publication. Disposable PostgreSQL proves business-state/publication commit and rollback in the same `IUnitOfWork`; unit/schema tests prove byte stability, internal-event exclusion, and forbidden-field absence. No Svix or legacy sender call was added, and runtime cutover remains D.10.

- [x] **D.5 Define Svix Anti-Corruption Port**
  - **Files:** `src/Event.ControlPlane.Application/Webhooks/ISvixMessagePublisher.cs` (new).
  - **Acceptance:** private app/event/type/bytes/idempotency/retention/message primitives; created/existing/unavailable/permanent/ambiguous outcomes; one runtime implementation; no SDK types.
  - **Validation:** Application unit and architecture tests.
  - **Effort:** M
  - **Dependencies:** D.1
  - **Status:** Complete 2026-07-15. Added one Application-only `ISvixMessagePublisher` with exact-byte publication and same-identity reconciliation requests, explicit publish/reconciliation outcomes, opaque message evidence, and no SDK/HTTP/runtime registration. Application 130/130 and Architecture 50/50 pass.

- [x] **D.6 Lock Ambiguous-Acceptance Reconciliation Contract**
  - **Files:** official Svix evidence, port/tests/docs.
  - **Acceptance:** publication UUID is Svix event ID and Idempotency-Key; look up same application/event ID then retry identical POST/key if absent; stop at 12h and dead-letter; never new identity.
  - **Validation:** source-backed contract tests and decision record.
  - **Effort:** M
  - **Dependencies:** D.5
  - **Status:** Complete 2026-07-15. Official idempotency and C# `GetAsync` evidence now backs one deterministic decision contract: found completes, unavailable retries lookup, absent before the deadline reuses the identical request object, and permanent/unresolved work dead-letters at 12 hours. A cited runbook forbids changed identity/bytes/key, publishing before absence, deadline extension, or alternate sender. Application 132/132 and Architecture 51/51 pass.

- [x] **D.7 Implement Infrastructure Svix Publisher**
  - **Files:** `src/Event.ControlPlane.Infrastructure/Webhooks/SvixMessagePublisher.cs` (new), options/registration.
  - **Acceptance:** official client/narrow HTTP boundary with exact payload/event/idempotency/retention; bounded timeout/cancellation/telemetry; safe ambiguity; protected credential; no alternate runtime publisher.
  - **Validation:** unit and real Svix integration tests.
  - **Effort:** L
  - **Dependencies:** D.5-D.6
  - **Status:** Complete 2026-07-15. The sole `SvixMessagePublisher` sends the canonical raw payload with the stable event UUID, identical idempotency key, and bounded retention through a hardened named client. Explicit provider responses map to created/existing/unavailable/permanent outcomes; timeout or transport loss maps ambiguous and reconciliation uses the same application/event identity. The token is Data Protection ciphertext at rest, response bodies are bounded and never surfaced, telemetry is low-cardinality, and architecture rejects alternate implementations. Infrastructure 47/47, Architecture 52/52, and API integration 42/42 pass. Runtime cutover and provider provisioning remain later tasks.

- [x] **D.8 Implement Publication Worker and Evidence**
  - **Files:** new processor/worker/health/audit/incident paths.
  - **Acceptance:** fresh-scope leased claims; publish outside transaction; durable pending/delivered/failed; Svix outage does not roll back core transaction; crash/claim/ambiguity tested; no local endpoint/delivery duplication.
  - **Validation:** Application/API/real Svix failure tests.
  - **Effort:** XL
  - **Dependencies:** D.3-D.7
  - **Status:** Complete 2026-07-15. The scoped processor claims with a one-minute lease, commits attempt/evidence changes in short transactions, performs publish/reconcile calls outside transactions, and records bounded audit evidence. Ambiguous acceptance looks up the same identity before an identical retry; crashes recover after lease expiry; outages schedule capped retry without rolling back core state. A fresh-scope API worker processes bounded batches, and runtime onboarding remains single-engine until D.10. Application 134/134, API 42/42, Architecture 52/52, and Release build pass.

- [x] **D.9 Replace Endpoint Management with Svix Application/Portal Mapping**
  - **Files:** new partner webhook API/Application/Blazor/Persistence surfaces and generated contracts; old callback routes marked delete.
  - **Acceptance:** PartnerAccount ownership and Cerbos checks; opaque app mapping; short-lived no-store portal; no API key in browser; custom subscription/secret rotation absent from final surface.
  - **Validation:** API/Blazor/Cerbos/Svix integration tests.
  - **Effort:** XL
  - **Dependencies:** C.5, D.3, D.7
  - **Status:** Complete 2026-07-15. One active partner maps to one opaque Svix application and receives only a 15-minute, explicitly scoped, no-store App Portal URL. The protected API token never reaches the browser. Custom subscription CRUD/rotation routes, DTOs, generated operations, HAL/catalog/resolver entries, and policy were removed with no alias. Infrastructure 48/48, Application 135/135, API 42/42, Blazor 47/47, Architecture 53/53, policies 217/217, and deterministic contracts pass. D.11 now gates D.10 legacy delivery deletion.

- [x] **D.10 Execute Atomic Callback Cutover and Delete Custom Engine**
  - **Files:** all A.4 delete-ledger paths and new corrective migration.
  - **Acceptance:** no custom sender/HMAC secret/subscription retry scheduler/delivery log/worker/old route/config/generated model/doc/test; empty tables drop; terminal evidence preserved; pending unsent keeps identity; ambiguous legacy dead-letters; endpoint/secrets/attempts not migrated; no dual runtime/shim.
  - **Validation:** architecture/source inventory, migration, generated contract, full callback/Svix suites.
  - **Effort:** XL
  - **Dependencies:** D.1-D.9, D.11
  - **Status:** Complete 2026-07-15. The canonical publication enqueuer is the sole onboarding/provisioning runtime path. The sender, HMAC lifecycle, subscription/delivery domain and persistence engine, retry worker, health path, routes, policies, tests, docs, and generated contracts were removed without compatibility. Corrective migration `20260715043207_CutOverToSvixPublications` preserves bounded terminal evidence, migrates pending/failed work under the same event identity, dead-letters processing ambiguity, removes old outbox pointers, and drops legacy schema without copying endpoints, secrets, or detailed attempts. Focused PostgreSQL and every canonical/real-provider gate pass.

- [x] **D.11 Add Real Svix Integration and Failure Tests**
  - **Files:** PlatformDependencies/API/Application/Persistence tests.
  - **Acceptance:** real application mapping, exact payload, idempotency/lost response, message refs, outage queue/recovery, recipient event identity, portal access, and secret absence; fake remains unit-test-only.
  - **Validation:** real AppHost-hosted Svix tests.
  - **Effort:** XL
  - **Dependencies:** D.7-D.9
  - **Status:** Complete 2026-07-15. Digest-pinned real Svix 1.96.1 runs with dedicated PostgreSQL in the provider-only AppHost graph. Production application/portal/publish/reconcile paths prove exact raw bytes, stable identity/idempotency, whole-day retention, protected-token opacity, outage ambiguity, no cached acceptance, and same-client recovery after restart. The combined real provider suite passes 1/1 and all canonical gates remain green. D.10 deletion is now unblocked.

- [x] **D.12 Document Svix Event and Operations Contract**
  - **Files:** partner automation/API/security/architecture/operations/troubleshooting/schema/dev docs.
  - **Acceptance:** catalog/schema/compatibility/portal/idempotency/at-least-once/retention/outage/rotation/cutover/removed routes documented; no custom/local/composite guidance.
  - **Validation:** docs and consumer/operator walkthrough.
  - **Effort:** M
  - **Dependencies:** D.9-D.11
  - **Status:** Complete 2026-07-15. Added the Svix operations runbook and synchronized partner, API, security, architecture, operations, production, schema, reconciliation, README, and durable guidance with the sole publication/portal runtime. The docs cover the ten-event additive schema, replay dedupe, whole-day retention, protected token and endpoint-secret rotation ownership, outage/reconciliation/dead-letter behavior, evidence-preserving cutover, and whole-release rollback. Source-bound Architecture guard passes 56/56 and rejects deleted HMAC/sender/worker/read-route guidance.

## Phase E: Mandatory Stack Deployment and Operations - COMPLETE

- [x] **E.1 Define Typed Mandatory Dependency Configuration**
  - **Files:** API/Blazor/AppHost/MigrationService options/validators and `.env.example`.
  - **Acceptance:** endpoints/credentials/timeouts/topology for all four dependencies; fail before network; no provider type/local/fallback option; secret-safe diagnostics.
  - **Validation:** architecture/options/production validator tests.
  - **Effort:** L
  - **Dependencies:** B.9, C.6, D.7
  - **Status:** Complete 2026-07-15. Capability-specific options now fail before network with secret-safe diagnostics. Production supplies only deployment-owned Svix HTTPS endpoint/token in addition to existing typed Keycloak/Cerbos inputs; the token is validated before DI construction and protected at rest. Local Aspire explicitly permits loopback HTTP, generates the local Svix JWT, wires API settings, and waits for Svix. Coolify endpoint/token ownership remains encrypted per connector rather than duplicated into global deployment configuration. Architecture 59/59, Infrastructure 45/45, API 42/42, Blazor 47/47, safe Compose validation, shell syntax, scoped formatting, and warning-free Release build pass with no provider selector, local mode, or fallback option.

- [x] **E.2 Run Real Mandatory Stack Through AppHost**
  - **Files:** `src/Event.ControlPlane.AppHost/Program.cs` and resource config.
  - **Acceptance:** AppHost provisions real Keycloak/Cerbos/Svix and connects to real external Coolify; AppHost never provisions Coolify; readiness and isolated worktree support; Svix degrades publication only.
  - **Validation:** Aspire integration startup and health tests.
  - **Effort:** XL
  - **Dependencies:** E.1
  - **Status:** Complete 2026-07-15. The serialized normal AppHost graph applies every migration before API, uses dynamic Keycloak/Cerbos/Svix endpoint references, exposes API/Blazor liveness, verifies exact Cerbos bundle readiness, and keeps core liveness through a real Svix stop/start. The scoped SQL generator corrects only the malformed historical dedicated-preview create operation without editing migration history. No Coolify resource is provisioned; readiness is intentionally degraded when no connector exists, and an opt-in external probe exercises the production encrypted credential and client path. Platform tests pass 2/2; Architecture 60/60, Infrastructure 45/45 plus one external skip, Persistence 2/2 plus three real skips, migration parity, deterministic contracts, and warning-free build pass.

- [x] **E.3 Define Production Managed/External Topologies**
  - **Files:** `compose.production.yaml`, Coolify blueprints/templates, production docs.
  - **Acceptance:** managed production may provision or connect Keycloak/Cerbos/Svix, Coolify remains external, and all use identical runtime contracts/approved Cerbos bundle; no substitution; management ports private; hardening preserved.
  - **Validation:** production configuration/architecture tests.
  - **Effort:** XL
  - **Dependencies:** E.1-E.2
  - **Status:** Complete 2026-07-15. A versioned Coolify blueprint defines managed and external ownership for PostgreSQL, Keycloak, Cerbos, Svix, API, Blazor, migrations, operation runner, and external Coolify against one `mandatory-v1` runtime contract. It pins the approved provider artifacts and Cerbos bundle, makes only API/Blazor upstreams public, keeps every management/provider/database endpoint private, and requires non-root/read-only/cap-drop/no-new-privileges controls. Production Compose references the contract without adding a provider selector or host port. Architecture 61/61 and safe Compose validation pass.

- [x] **E.4 Add One-Shot Provisioning and Release Gates**
  - **Files:** Keycloak provisioner, Cerbos policy bundle/provisioner, Svix bootstrap/application setup, migration graph.
  - **Acceptance:** additive/convergent/idempotent; Keycloak no realm import/delete; Cerbos compile/tests pre-activation; Svix bootstrap secret-safe; failure blocks dependents.
  - **Validation:** provisioner and startup failure tests.
  - **Effort:** XL
  - **Dependencies:** B.9, C.9, D.9, E.3
  - **Status:** Complete 2026-07-15. Keycloak remains additive/convergent with no realm import/delete, and the exact Cerbos bundle still compiles before PDP activation. A focused Infrastructure registration lets the one-shot migrator reconcile the stable partner Svix application after schema/partner bootstrap and outside the migration lock, persist only its opaque reference, and fail closed on unavailability or mismatch. AppHost uses the named Svix endpoint and waits for it; production Compose supplies the same protected token/key volumes and gates API on migration success. Architecture 62/62, serialized real AppHost graphs 2/2, warning-free build, and secret-safe source guards pass.

- [x] **E.5 Implement Cross-Stack Health and Failure Semantics**
  - **Files:** ServiceDefaults/API/Blazor health, worker gates, telemetry.
  - **Acceptance:** Keycloak unhealthy, Cerbos fail-closed unhealthy, Svix queued/degraded, Coolify degraded/reconcile behavior; no secrets/high-cardinality; worker gates; public metrics unavailable.
  - **Validation:** API/AppHost/outage tests.
  - **Effort:** L
  - **Dependencies:** E.2-E.4
  - **Status:** Complete 2026-07-15. Keycloak/Cerbos remain unhealthy and fail closed; Svix outage and absent external Coolify are degraded without fabricating provider availability. A fixed Svix readiness probe and exact per-worker dependency gate stop webhook/operation claims until Svix/Coolify are individually healthy, while cleanup retains its database/storage gate. Worker logs and telemetry are low-cardinality, public `/metrics` remains 404, and real Svix stop/start preserves 200/Degraded readiness plus core liveness and same-process recovery. API 44/44, Architecture 63/63, serialized AppHost 2/2, scoped formatting, and warning-free Release build pass.

- [x] **E.6 Define and Test Secret Rotation**
  - **Files:** protected stores, mandatory-provider config, operations docs.
  - **Acceptance:** provider-specific order/verification/rollback/revocation; bounded credential overlap only; no plaintext; recoverable failure; old credential destroyed.
  - **Validation:** real-provider rotation tests.
  - **Effort:** XL
  - **Dependencies:** E.3-E.5
  - **Status:** Complete 2026-07-15. Provider-specific procedures cover PostgreSQL, three Keycloak credential classes, Svix, Coolify, the open-only first-owner secret, and the credential-free Cerbos policy boundary. Svix deployment-token changes now reconcile atomically into protected ciphertext and roll back by restoring the prior deployment value; invalid candidates preserve the active file. Coolify retains candidate validation, transactional reference replacement, and old-file revocation. Architecture 64/64 and Infrastructure 46/47 with one opt-in external Coolify skip prove protected rotation ordering and plaintext absence.

- [x] **E.7 Define Backup and Restore Order**
  - **Files:** production operations, scripts/manifests, Operational tests.
  - **Acceptance:** ordered DB/protected-state/policy-version/provider-mapping recovery; provider-owned secrets/logs not falsely local; partial restore fails closed; disposable drill proves login/policy/queued publication/reconciliation.
  - **Validation:** coordinated restore drill.
  - **Effort:** XL
  - **Dependencies:** E.3-E.6
  - **Status:** Complete 2026-07-15. A versioned recovery manifest and pre-mutation SHA-256/release validator now bind PostgreSQL, API protected state, BFF protected sessions, the exact Cerbos archive/version, topology, image/migration inventory, and secret-free provider evidence. Partial and corrupted sets are refused; externally owned provider databases/logs and plaintext secrets are excluded. The executable disposable drill reruns the serialized real provider/full graph and passed 2/2 with no leftover resources.

- [x] **E.8 Define Version Pinning and Upgrade Compatibility**
  - **Files:** package/container pins, compatibility matrix, upgrade runbook.
  - **Acceptance:** version owner/cadence; policy/schema/client checks; no unbounded latest; one-step upgrade/rollback limitations documented.
  - **Validation:** compatibility and upgrade tests.
  - **Effort:** L
  - **Dependencies:** E.2-E.4
  - **Status:** Complete 2026-07-15. The machine-readable mandatory dependency matrix owns exact package, provider image/digest, OpenAPI tool/schema, and Cerbos bundle pins plus owner, cadence, compatibility gate, and rollback boundary. Its executable checker rejects drift/mutable tags and passed the pinned Cerbos 217/217 suite, deterministic contract generation, and serialized real-provider/full-stack 2/2 tests. The version guide limits rollout to one component at a time, prohibits automatic major upgrades, and documents whole-release/provider-backup rollback limits.

- [x] **E.9 Add Mandatory-Stack Outage and Recovery Tests**
  - **Files:** PlatformDependencies and `tests/Event.ControlPlane.OperationalTests/` (new).
  - **Acceptance:** Keycloak login/refresh block; Cerbos 503/no links; Svix durable queue/recovery; Coolify degraded/hide/reconcile; credential/policy/lost-response/restart scenarios; no downgrade.
  - **Validation:** real mandatory-stack operational tests.
  - **Effort:** XL
  - **Dependencies:** E.5-E.8
  - **Status:** Complete 2026-07-15. The executable failure matrix composes API 404/403/503 and worker gates, Infrastructure transport/credential failures, and serialized real Keycloak/Cerbos/Svix/PostgreSQL AppHost graphs. It proves stale-policy denial, no cached Cerbos allow, Svix lost-response ambiguity and queued same-identity recovery, Coolify claim degradation/reconciliation, protected-token corruption refusal, provider restart without process replacement, and secret-safe no-downgrade behavior.

- [x] **E.10 Publish Mandatory-Stack Operations Contract**
  - **Files:** architecture/security/API/operations/production operations/troubleshooting/partner automation/dev docs.
  - **Acceptance:** one provider per capability; topologies/failure/health/rotation/upgrade/restore/recovery complete; no local/selector/fallback guidance; public Event independence explicit.
  - **Validation:** docs and operator recovery walkthrough.
  - **Effort:** M
  - **Dependencies:** E.1-E.9
  - **Status:** Complete 2026-07-15. The consolidated mandatory-stack handoff names the sole provider and authority boundary for PostgreSQL, Keycloak, Cerbos, Svix, Coolify, and protected state; links every release, readiness, outage, rotation, restore, upgrade, and incident procedure to executable evidence; states public Event independence; and is guarded against selector, local-mode, fallback, cached-allow, alternate-sender, or public-management instructions. Architecture 68/68 passes.

## Phase F: Acceptance Gate and Alignment Resume - COMPLETE

- [x] **F.1 Run Mandatory Architecture Acceptance Audit**
  - **Files:** runtime assemblies, config, generated contracts, policies, docs, tests.
  - **Acceptance:** Keycloak-only human auth; every protected action/relation through Cerbos; Cerbos outage fail closed; all outbound via Svix; no custom sender; no SDK leakage; no selector/fallback; real stack green.
  - **Validation:** architecture/source/config/policy/generated/real-provider test suite.
  - **Effort:** L
  - **Dependencies:** Phases A-E
  - **Status:** Complete 2026-07-15. The closed runtime-source/generated-contract guard found no current compatibility engine or provider leakage outside immutable migration history. The executable acceptance script proves Keycloak-only human auth, centralized Cerbos request/HAL decisions and fail-closed outage behavior, Svix-only webhook management/publication, sole provider registrations, deterministic contracts, 217 policy decisions, and serialized real-provider/full-stack 2/2 parity. Architecture 69/69, Application 126/126, API 44/44, and Infrastructure 47/48 pass; only the deployment-owned Coolify probe is opt-in.

- [x] **F.2 Verify Public/Private and Provenance Boundaries**
  - **Files:** project graph, manifests, generated artifacts, public Event scoped status.
  - **Acceptance:** no cross-repo project reference; provenance current; generation deterministic; shared extraction only by separate approval and genuine reuse; CLA or equivalent contribution-policy implications recorded before future third-party contributions are accepted.
  - **Validation:** architecture/provenance/hash/public status checks.
  - **Effort:** M
  - **Dependencies:** F.1
  - **Status:** Complete 2026-07-15. The schema-v1 public/private boundary contract and executable checker prove there are no cross-repository project references, validate immutable historical import receipts, and bind current generated artifacts independently. The private build is warning-free and deterministic; the dirty public Event tree independently builds with zero errors and the same HEAD/status hash before and after verification. No shared package was extracted because genuine reuse is not established; separate approval is mandatory. Public external contributions require the active CLA v1.0 or equivalent policy and legal-review confirmation before merge. Architecture 70/70 and the boundary checker pass.

- [x] **F.3 Re-baseline Event-Reference Alignment Backlog**
  - **Files:** `dev/active/event-reference-alignment/` plan/context/tasks.
  - **Acceptance:** paused outcomes become implementation-sized tasks against real Cerbos/Svix/AppHost; authorization inventory maps classifications/actions/resources; HAL uses Cerbos truth; tests use mandatory stack; no superseded assumptions.
  - **Validation:** six-doc consistency and owner review.
  - **Effort:** M
  - **Dependencies:** F.1-F.2
  - **Status:** Complete 2026-07-15. Replaced the paused outcome list with 12 dependency-ordered implementation tasks across HTTP/posture, HAL/client lifecycle, authenticated browser evidence, and operations/theme cleanup. Mandatory provider foundations are explicit prerequisites; A.1 is the sole current task. Architecture 71/71 proves current Cerbos/Svix/AppHost terminology and rejects superseded assumptions.

- [x] **F.4 Handoff to Resumed Alignment Workstream**
  - **Files:** both workstreams' plan/context/tasks.
  - **Acceptance:** mandatory implementation complete; alignment active; versions/baseline/debt recorded; one next alignment task named; no hidden provider decision.
  - **Validation:** final handoff and Definition of Done.
  - **Effort:** S
  - **Dependencies:** F.3
- **Status:** Complete 2026-07-15. All six workstream documents agree on 56/56 mandatory completion and an active 0/11 alignment backlog with A.1 as the only next task. Baseline, provider pins, executable release evidence, public/private provenance, deferred non-requirements, and the deployment-owned opt-in Coolify probe are recorded. The final Architecture handoff guard prevents stale mandatory or paused-alignment pointers from returning.

## Verification Checklist

- [x] All modified/new files have required ABOUTME headers.
- [x] LSP diagnostics are clean for modified source.
- [x] `dotnet build --configuration Release --verbosity quiet` passes.
- [x] Eight current test projects pass individually in Release mode, with deployment-owned opt-in probes skipped when credentials are absent.
- [x] PlatformDependencies integration tests pass against real Keycloak/Cerbos/Svix.
- [x] Operational tests pass against the real mandatory AppHost stack.
- [x] `cerbos compile` and private policy tests pass.
- [x] Generated OpenAPI/clients are deterministic and generated markers preserved.
- [x] Production validation/provisioning positive and negative cases pass.
- [x] Architecture audit finds no prohibited runtime provider/fallback/SDK leakage/custom sender.
- [x] No secrets/tokens/provider responses/unnecessary PII appear in DB, logs, traces, errors, payloads, DOM, generated examples, or test artifacts.
- [x] Corrective migrations are focused and applied migrations unchanged.
- [x] AppHost/Compose/Coolify topologies use the same mandatory capability contract.
- [x] Outage/rotation/upgrade/backup/restore procedures have executable evidence.
- [x] Public Event remains independently buildable and unchanged by private implementation.
- [x] Plan/context/tasks for both workstreams match actual status before handoff.

## Remaining / Deferred Work

- No mandatory provider capability is deferred.
- Runtime-editable Cerbos policy management is out of scope until a concrete product requirement exists.
- Customer-specific Svix application mapping is out of scope until a named customer-facing recipient contract exists; partner application mapping remains mandatory.
- Shared package extraction is out of scope until genuine repeated reuse is proven and separately approved.
- Public Event provider flexibility is unchanged and remains outside this private workstream.
- No mandatory capability or implementation task remains.

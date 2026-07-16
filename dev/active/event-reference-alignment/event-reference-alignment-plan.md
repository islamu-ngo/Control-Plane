<!-- ABOUTME: Defines the resumed Event-reference alignment plan after mandatory providers and structural alignment. -->
<!-- ABOUTME: Records completed Phase S ownership before the eleven pending HTTP, HAL, browser, operations, and CSS tasks. -->

# Event Reference Alignment - Resumed Implementation Plan

Last Updated: 2026-07-16 Europe/Brussels

## 0. Planning Metadata

- **Status:** Active - resumed after mandatory provider completion
- **Task directory:** `dev/active/event-reference-alignment/`
- **Progress:** 0/11 resumed tasks complete; historical Phase 0 remains complete.
- **Current task:** A.1 Freeze Runtime/OpenAPI Posture Inventory
- **Structural prerequisite:** Phase S - COMPLETE
- **Evidence source:** `dev/report/EVENT_REFERENCE_ALIGNMENT_REPORT.md`, current private source/contracts/tests, and the completed 56/56 `mandatory-platform-dependencies` workstream.
- **Public boundary:** Public Event remains independently buildable and read-only for this workstream. Runtime protocols and documented patterns are references; there is no project reference.

## 1. Completed Foundation

The mandatory workstream established the prerequisites that the former backlog lacked:

- Keycloak-only human authentication with opaque BFF sessions;
- Cerbos-only fine-grained authorization through one request behavior and one batched HAL filter;
- Svix-only outbound webhooks with canonical bytes, durable publications, portal ownership, and ambiguity recovery;
- Coolify-only orchestration through encrypted per-connector credentials;
- a real serialized `Event.ControlPlane.PlatformDependencies.IntegrationTests` stack;
- deterministic OpenAPI/generated clients, version/failure/recovery matrices, and public/private provenance evidence.

These are locked dependencies. The resumed tasks extend contract and user evidence; they do not redesign provider ownership.

Historical Phase 0 also remains complete: mutation methods are explicit, customer update advertises PUT, runtime mutation inventory is executable, production identity values are canonical, and generated artifacts are deterministic.

## 2. Phase S - COMPLETE

Phase S completed the controller-first structural prerequisite without changing the wire or data contract:

- Domain types now have focused ownership inside their existing bounded-context folders.
- Application owns CQRS requests, handlers, contracts, ports, and services in focused files. Thin MVC controllers bind transport input and dispatch through MediatR; Application handlers retain manual validation.
- Persistence owns capability-specific repository implementations and one focused EF configuration per entity. The EF model, snapshot, and all applied migrations remain unchanged.
- Infrastructure owns focused provider/capability adapters. Coolify, Keycloak, Cerbos, Svix, protected storage, telemetry, and generated provider boundaries retain their mandatory behavior.
- API business transport is owned by 20 version-neutral controllers. All 17 business `*EndpointExtensions.cs` modules and their 18 mappings are gone; framework health, telemetry, OpenAPI, controller mapping, and relation validation remain native in `Program.cs`. The Blazor authentication endpoint extension remains host-owned and explicitly out of API scope.
- The centralized flow is thin MVC -> MediatR/manual validation -> shared `ApplicationResult`/RFC7807 mapping -> one shared HAL filter. That filter batches Cerbos decisions and fails closed when authorization is unavailable or indeterminate; controllers do not inspect roles or authorize individual links.
- Route templates, operation IDs, authentication, rate/timeout metadata, JSON, RFC7807, HAL, NDJSON, and development-only Partner bootstrap visibility remain contract-equivalent. OpenAPI and the Blazor client are deterministic generated outputs.

### Phase S evidence

- Tasks 1-5: `.omo/evidence/task-1-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-2-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-3-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-4-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-5-control-plane-structure-mvc-alignment.txt`.
- Tasks 6-10: `.omo/evidence/task-6-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-7-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-8-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-9-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-10-control-plane-structure-mvc-alignment.txt`.
- Tasks 11-15: `.omo/evidence/task-11-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-12-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-13-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-14-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-15-control-plane-structure-mvc-alignment.txt`.
- Tasks 16-20: `.omo/evidence/task-16-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-17-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-18-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-19-control-plane-structure-mvc-alignment.txt`, `.omo/evidence/task-20-control-plane-structure-mvc-alignment.txt`.

The exact resume point is A.1. Phase S does not complete any HTTP posture, HAL client, browser, operational, theme, or product task in Waves A-D.

## 3. Active Scope

The remaining work is limited to four waves:

1. complete HTTP and workload posture evidence;
2. harden generated-client HAL target and page-dispatch behavior;
3. add authenticated real-browser accessibility/responsive evidence;
4. execute the few remaining operational drills, then consolidate theme/CSS authority behind replacement coverage.

Sensitive request classification, provider deployment, webhook delivery, restore, outage, and provenance programs are complete and are not repeated here.

## 4. Non-Negotiable Constraints

1. Preserve Keycloak-only human authentication, Cerbos-only fine-grained authorization, Svix-only outbound webhooks, and Coolify-only orchestration.
2. HAL links remain the browser's sole mutation authority.
3. Missing owner-scoped resources remain 404 before policy; policy denial remains 403; dependency loss remains fail closed.
4. Do not inspect Keycloak roles in the browser or reintroduce per-request decision classes.
5. Do not add alternate provider paths, compatibility aliases, hand-edited generated clients, or mutable provider configuration.
6. Preserve server-held tokens, protected sessions, antiforgery, no-store secret-bearing responses, and secret-safe logs.
7. Public Event must remain independently buildable and must not reference private code.
8. New browser work follows `DESIGN.md`, CSS isolation, keyboard access, reduced motion, forced colors, mixed direction, and the 375/768/1280 viewport matrix.
9. Applied migrations remain immutable.
10. Update plan, context, and tasks after each completed task.

## 5. Architecture Decisions

### AD-01: Behavior parity, not framework cloning

Control Plane keeps private operator workflows and its fleet-console design behind version-neutral MVC controllers. Event patterns are adopted only where the invariant is applicable.

### AD-02: Provider foundations are prerequisites

Authorization tests target the current Cerbos catalog and policies. Webhook tests target durable Svix publications. No resumed task adds a second decision or delivery path.

### AD-03: Generated contracts remain outputs

Runtime/OpenAPI posture is corrected at API metadata owners, then generated artifacts are regenerated and checked twice. Client validation wraps generated models rather than editing generated source.

### AD-04: Real-browser evidence is a distinct layer

Unit, API, bUnit, and provider tests remain necessary but do not prove authenticated keyboard, focus, axe, reflow, reconnect, preference, or visual behavior. The Playwright wave supplies that evidence.

### AD-05: Cleanup follows replacement evidence

Theme/CSS consolidation is last. Characterization or duplicate styling is removed only after browser and component evidence proves the replacement.

## 6. Resumed Task Plan

### Wave A - HTTP and Workload Contracts

#### A.1 Freeze Runtime/OpenAPI Posture Inventory

- **Goal:** Generate one executable inventory for every API operation: operation ID, method/path, authentication class, Cerbos classification/resource/action when sensitive, rate policy, timeout policy, JSON posture, and HAL mutation relation.
- **Files:** API metadata/OpenAPI owners; `tests/Event.ControlPlane.API.IntegrationTests`; Architecture tests; generated schemas only through the generator.
- **Acceptance:** runtime routes and OpenAPI match; every sensitive operation maps to the closed catalog; platform health/auth/bootstrap exceptions are explicit; duplicates or omissions fail.
- **Validation:** API, Architecture, deterministic contracts.
- **Dependencies:** completed mandatory foundation and completed Phase S.

#### A.2 Add Risk-Weighted HTTP Contract Suites

- **Goal:** Exercise the highest-risk boundaries through HTTP rather than handler-only tests.
- **Coverage:** support grant issue/revoke/use and wrong owner; registration challenge route/body/replay/expiry; evidence export authority/redaction; webhook portal no-store/owner scope; publication dependency failures.
- **Acceptance:** exact 400/401/403/404/409/410/429/503 RFC7807 codes where applicable; no secret/provider body leakage; owner mismatch is not-found before policy.
- **Validation:** API integration and real provider tests where provider evidence is required.
- **Dependencies:** A.1.

#### A.3 Enforce Workload and JSON Failure Contracts

- **Goal:** Make identity-aware rate partitions, workload timeouts, strict input JSON, and RFC7807 mappings executable across the inventory.
- **Acceptance:** human/partner/registration/bootstrap partitions are bounded; missing actor data does not collapse partitions; unknown JSON members and malformed bodies fail consistently; cancellation/timeout/dependency responses are stable and secret-safe.
- **Validation:** API contract matrix, Architecture tests, Release build.
- **Dependencies:** A.1.

### Wave B - HAL and Generated-Client Lifecycle

#### B.1 Validate HAL Targets in the Generated Client Boundary

- **Goal:** Add one handwritten validator around generated HAL values.
- **Acceptance:** relation is expected, href is nonblank/relative-or-approved-origin, method matches relation metadata, and resource identity matches the current page target; invalid links never dispatch.
- **Validation:** dedicated client tests with malicious/stale/mismatched links.
- **Dependencies:** A.1.

#### B.2 Prove Relation-to-Page Lifecycle Dispatch

- **Goal:** Inventory each mutation relation's owning page/component and prove visible, hidden, dispatch, success refresh, conflict, dependency loss, and stale-link behavior.
- **Acceptance:** UI gates solely on links; one dispatch path per relation; no role/scope checks; denied/unavailable links are absent; focus and announcements survive refresh/errors.
- **Validation:** component/client tests and generated contract checks.
- **Dependencies:** B.1, A.2.

#### B.3 Add Durable Generated-Client Contract Tests

- **Goal:** Establish a dedicated non-generated client test boundary for serialization, HAL validation, problem parsing, and cancellation.
- **Acceptance:** generated code stays untouched; tests cover representative polymorphic/problem/HAL payloads and all validator rejection classes; deterministic regeneration remains green.
- **Validation:** new client test project, generated checker, Release build.
- **Dependencies:** B.1.

### Wave C - Authenticated Browser Evidence

#### C.1 Establish Authenticated Playwright Harness

- **Goal:** Use the serialized mandatory AppHost and real Keycloak login to create reusable authenticated browser state without test authentication.
- **Acceptance:** harness starts/stops isolated resources, logs in through Authorization Code + PKCE, records no browser token/secret, and fails closed when identity/policy providers stop.
- **Validation:** Playwright smoke against API/Blazor liveness and one HAL-authorized action.
- **Dependencies:** A.2, B.2, `Event.ControlPlane.PlatformDependencies.IntegrationTests`.

#### C.2 Execute Six-Route Responsive and Accessibility Matrix

- **Routes:** dashboard, customers, deployments, managed instances, operations, operators.
- **Viewports:** 375px, 768px, 1280px.
- **Acceptance:** keyboard completion, focus visibility/order, axe critical/serious zero, no horizontal loss, stable compact tables/cards, correct empty/loading/error states, and link-governed actions.
- **Validation:** authenticated Playwright artifacts and screenshots with cleanup receipts.
- **Dependencies:** C.1.

#### C.3 Prove Reconnect, Preference, and Secret-Absence States

- **Goal:** Cover reconnect/no-replay, forced colors, reduced motion, mixed direction, expired session, provider outage, and browser artifact/network secret scans.
- **Acceptance:** no mutation replay, deterministic recovery, accessible status announcement, no access/refresh/Svix/bootstrap/Coolify secret in DOM, storage, URLs, screenshots, or captured browser logs.
- **Validation:** authenticated Playwright scenarios and visual QA.
- **Dependencies:** C.1, C.2.

### Wave D - Remaining Operations and Maintainability

#### D.1 Execute Remaining Operational Drills

- **Goal:** Close only evidence still absent after the mandatory full-stack, failure-matrix, and recovery drills.
- **Scenarios:** concurrent migration-lock contender, management-port metrics isolation from public ports, end-to-end correlation from request through operation/publication evidence, and any gap found by re-running the current drill ledger.
- **Acceptance:** executable artifact per gap, bounded secret-safe evidence, no duplicate drill for already-proven provider outage/restore behavior.
- **Validation:** serialized AppHost/operational tests and runbook update.
- **Dependencies:** A.1, A.3.

#### D.2 Consolidate Theme and CSS Authority

- **Goal:** Use browser/component evidence to remove duplicate theme/token/CSS ownership without visual redesign.
- **Acceptance:** one private MudTheme/token authority, CSS isolation preserved, no Event visual cloning, no removal before replacement coverage, all six routes retain responsive/accessibility evidence.
- **Validation:** component tests, C.2-C.3 Playwright matrix, scoped style audit.
- **Dependencies:** C.2, C.3.

## 7. Verification Baseline

Run project-level tests serially where projects share generated/build outputs:

```bash
dotnet build --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.API.IntegrationTests/Event.ControlPlane.API.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Application.UnitTests/Event.ControlPlane.Application.UnitTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Architecture.Tests/Event.ControlPlane.Architecture.Tests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Blazor.IntegrationTests/Event.ControlPlane.Blazor.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Infrastructure.IntegrationTests/Event.ControlPlane.Infrastructure.IntegrationTests.csproj --configuration Release --verbosity quiet
bash scripts/check-generated-contracts.sh
bash scripts/check-mandatory-architecture.sh
```

Browser and operational tasks add their own exact commands/artifact cleanup to the task checklist when implemented.

## 8. Definition of Done

This resumed workstream is complete when all 11 tasks are checked, HTTP posture and high-risk failures are executable, all mutation links validate and dispatch through one client boundary, authenticated browser evidence covers six routes and required preference/reconnect states, remaining operational gaps are drilled, theme/CSS ownership is consolidated behind evidence, generated contracts remain deterministic, and the public Event repository remains independently buildable and unmodified by this workstream.

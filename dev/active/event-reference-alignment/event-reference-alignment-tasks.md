<!-- ABOUTME: Tracks the eleven pending Event-reference alignment tasks after mandatory providers and Phase S. -->
<!-- ABOUTME: Records the completed structural prerequisite and keeps A.1 as the exact resume point. -->

# Event Reference Alignment - Task Checklist

Last Updated: 2026-07-16 Europe/Brussels

## Status Summary

- **Overall status:** Active - resumed after mandatory provider completion
- **Progress:** 0/11 resumed tasks complete; historical Phase 0 is complete.
- **Current priority:** A.1 Freeze Runtime/OpenAPI Posture Inventory
- **Next recommended slice:** A.1-A.2
- **Foundation:** mandatory provider workstream complete at 56/56 and Phase S - COMPLETE.

## Implementation Rules

- [x] Read plan/context/tasks and mandatory completion context before resuming.
- [x] Keep Keycloak-only human authentication, Cerbos-only fine-grained authorization, Svix-only outbound webhooks, and Coolify-only orchestration.
- [x] Keep HAL links as the browser's sole mutation authority.
- [x] Do not hand-edit generated clients or schemas.
- [x] Do not add aliases, dual paths, alternate providers, or browser role/scope checks.
- [x] Preserve public/private repository independence and the dirty public Event worktree.
- [ ] Update all three alignment docs after each completed task.
- [ ] Final slice summary uses Implemented / Verified / Remaining / Next / Docs updated.

## Historical Phase 0 - COMPLETE

- [x] Explicit mutation methods and customer PUT link.
- [x] Runtime mutation route/relation/method inventory.
- [x] Canonical production identity configuration.
- [x] Deterministic generated contracts.
- [x] Mandatory pause and handoff, now released by completed Phase F.

## Phase S - COMPLETE

- [x] Focus Domain, Application CQRS/MediatR, Persistence repositories/EF configurations, and Infrastructure provider adapters into final capability-owned files.
- [x] Replace all 17 API business endpoint-extension modules with 20 thin MVC controllers while leaving framework-native and Blazor host mappings in their correct owners.
- [x] Preserve version-neutral routes, operation IDs, authentication, rate/timeout, JSON, RFC7807, HAL, NDJSON, and Partner bootstrap visibility.
- [x] Keep controller dispatch centralized through MediatR/manual validation, shared result mapping, and one batched fail-closed Cerbos HAL filter.
- [x] Prove deterministic OpenAPI/client generation, unchanged EF model/migrations, mandatory provider behavior, and public/private independence.
- [x] Record the exact Tasks 1-20 evidence paths in `event-reference-alignment-plan.md`; Phase S does not mark any Wave A-D task complete.

## Wave A - HTTP and Workload Contracts

- [ ] **A.1 Freeze Runtime/OpenAPI Posture Inventory**
  - **Files:** API metadata/OpenAPI owners; API and Architecture contract tests.
  - **Acceptance:** every operation has method/path/operation ID/auth class/rate/timeout/JSON posture; every sensitive operation references the current Cerbos catalog; every mutation references the HAL registry; omissions/duplicates fail.
  - **Validation:** API, Architecture, generated contracts.
  - **Dependencies:** mandatory foundation and completed Phase S.
  - **Effort:** L.

- [ ] **A.2 Add Risk-Weighted HTTP Contract Suites**
  - **Files:** dedicated API tests for support grants, registration challenge, evidence export, webhook portal/publication failures.
  - **Acceptance:** owner, lifecycle, replay, expiry, redaction, no-store, provider dependency, and exact RFC7807 status/code matrices are executable.
  - **Validation:** API and real provider tests where required.
  - **Dependencies:** A.1.
  - **Effort:** L.

- [ ] **A.3 Enforce Workload and JSON Failure Contracts**
  - **Files:** rate/timeout/JSON/problem-details configuration and contract tests.
  - **Acceptance:** identity-aware partitions, bounded workloads, strict unknown-member handling, stable cancellation/timeout/dependency responses, secret-safe output.
  - **Validation:** API, Architecture, Release build.
  - **Dependencies:** A.1.
  - **Effort:** L.

## Wave B - HAL and Generated-Client Lifecycle

- [ ] **B.1 Validate HAL Targets in the Generated Client Boundary**
  - **Files:** new handwritten client validator and client tests.
  - **Acceptance:** relation/href/method/resource identity validated before dispatch; stale, cross-resource, malformed, or unexpected links fail closed.
  - **Validation:** client tests and deterministic generation.
  - **Dependencies:** A.1.
  - **Effort:** M.

- [ ] **B.2 Prove Relation-to-Page Lifecycle Dispatch**
  - **Files:** Blazor component/page/client tests and relation inventory.
  - **Acceptance:** every mutation relation has one page owner and visible/hidden/dispatch/success/conflict/dependency/stale-link evidence; UI uses no role/scope checks.
  - **Validation:** Blazor/client/API tests.
  - **Dependencies:** A.2, B.1.
  - **Effort:** L.

- [ ] **B.3 Add Durable Generated-Client Contract Tests**
  - **Files:** new client test project and representative fixtures.
  - **Acceptance:** serialization, problems, HAL validation, cancellation, and malformed payload behavior tested without generated-source edits.
  - **Validation:** client tests, generated checker, Release build.
  - **Dependencies:** B.1.
  - **Effort:** M.

## Wave C - Authenticated Browser Evidence

- [ ] **C.1 Establish Authenticated Playwright Harness**
  - **Files:** new browser test project using the serialized mandatory AppHost.
  - **Acceptance:** real Keycloak Authorization Code + PKCE login, isolated cleanup, no test authentication, one HAL action, browser token/secret absence.
  - **Validation:** Playwright smoke and `Event.ControlPlane.PlatformDependencies.IntegrationTests` prerequisite.
  - **Dependencies:** A.2, B.2.
  - **Effort:** L.

- [ ] **C.2 Execute Six-Route Responsive and Accessibility Matrix**
  - **Files:** Playwright route matrix and evidence artifacts.
  - **Acceptance:** dashboard/customers/deployments/managed-instances/operations/operators at 375/768/1280; keyboard/focus/axe/reflow/state/action evidence.
  - **Validation:** authenticated Playwright plus screenshot cleanup receipts.
  - **Dependencies:** C.1.
  - **Effort:** XL.

- [ ] **C.3 Prove Reconnect, Preference, and Secret-Absence States**
  - **Files:** Playwright reconnect/preference/security scenarios.
  - **Acceptance:** no replay; forced colors; reduced motion; mixed direction; expired session/provider outage recovery; no sensitive values in browser artifacts.
  - **Validation:** authenticated Playwright and visual QA.
  - **Dependencies:** C.1, C.2.
  - **Effort:** L.

## Wave D - Operations and Maintainability

- [ ] **D.1 Execute Remaining Operational Drills**
  - **Files:** operational/AppHost tests and runbooks.
  - **Acceptance:** migration-lock contender, public-vs-management metrics isolation, and end-to-end correlation evidence; no duplicate of already-green provider outage/restore drills.
  - **Validation:** serialized AppHost/operational tests.
  - **Dependencies:** A.1, A.3.
  - **Effort:** L.

- [ ] **D.2 Consolidate Theme and CSS Authority**
  - **Files:** private theme/tokens/CSS isolation and replacement tests.
  - **Acceptance:** one private theme/token authority, no visual redesign/Event clone, duplicate ownership removed only behind C.2-C.3 evidence.
  - **Validation:** component tests, browser matrix, style audit.
  - **Dependencies:** C.2, C.3.
  - **Effort:** L.

## Resume Verification Checklist

- [x] Alignment Architecture guard passes.
- [x] All three alignment documents say Active and A.1 current.
- [x] No superseded local decision, legacy webhook, or alternative-provider assumption remains.
- [x] Mandatory provider completion is a prerequisite, not duplicated work.
- [x] Phase S is a completed prerequisite with Tasks 1-20 evidence indexed in the plan.
- [x] A.1 and all later HTTP/HAL/browser/theme/product tasks remain pending.
- [x] Public Event has no F.3-authored modification.
- [x] `git diff --check` passes.

<!-- ABOUTME: Records the active Event-reference alignment state after mandatory providers and Phase S. -->
<!-- ABOUTME: Preserves the controller-first handoff and directs implementation to the eleven pending tasks. -->

# Event Reference Alignment - Context

Last Updated: 2026-07-16 Europe/Brussels

## SESSION PROGRESS

### COMPLETED

- Historical Phase 0 repaired HAL method metadata, runtime mutation inventory, production identity, and deterministic generated contracts.
- `mandatory-platform-dependencies` completed Keycloak-only human authentication, Cerbos-only fine-grained authorization, Svix-only outbound webhooks, Coolify-only orchestration, production topology, release gates, health, rotation, recovery, versioning, failure tests, and public/private provenance.
- The request/HAL catalog, typed owner-scoped facts, immutable Cerbos policies, and real provider matrix are executable.
- Canonical Svix publications are the sole webhook runtime; endpoint and signing-secret management is Svix portal-owned.
- Serialized provider-only and full AppHost tests prove real Keycloak, PostgreSQL, Cerbos, Svix, migrations, API, and Blazor behavior.
- Phase F re-baselined the former outcome bullets into 12 implementation-sized tasks.
- Phase S is complete: focused ownership now spans Domain, Application CQRS/MediatR, Persistence repositories/EF configurations, Infrastructure provider adapters, and a controller-first API.
- All 17 API business endpoint-extension modules were replaced by 20 version-neutral MVC controllers while preserving routes and deterministic contracts. Task evidence is indexed in `event-reference-alignment-plan.md` under "Phase S evidence".

### IN PROGRESS

- A.1 Freeze Runtime/OpenAPI Posture Inventory.

### NEXT

1. Complete A.1 and update all three alignment documents with the derived inventory/evidence.
2. Execute A.2 risk-weighted HTTP contracts.
3. Continue dependency order in `event-reference-alignment-tasks.md`; do not skip into browser/theme work.

### BLOCKERS

- None. Mandatory provider completion removed the intentional pause.
- Real external Coolify connectivity remains deployment-credential opt-in; source/config/health behavior is still testable without a fake provider.

## Quick Resume

1. Read `event-reference-alignment-plan.md`.
2. Read `event-reference-alignment-tasks.md`.
3. Read `../mandatory-platform-dependencies/mandatory-platform-dependencies-context.md` for completed foundation evidence.
4. Read the completed Phase S handoff and Tasks 1-20 evidence index in `event-reference-alignment-plan.md`.
5. Start the first unchecked dependency-satisfied alignment task, currently A.1.
6. Preserve the dirty public Event worktree; never reset, revert, or modify unrelated public work.

## Workstream Identity

- **Status:** Active - resumed after mandatory provider completion
- **Progress:** 0/11 resumed tasks complete; historical Phase 0 is complete.
- **Active wave:** A - HTTP and Workload Contracts
- **Current priority:** A.1 Freeze Runtime/OpenAPI Posture Inventory
- **Foundation:** Keycloak/Cerbos/Svix/Coolify mandatory architecture and Phase S are complete and must not be redesigned here.

## Current Source Reality

- Human login is confidential Keycloak Authorization Code + PKCE through opaque protected BFF sessions.
- Fine-grained request and HAL decisions use the closed Cerbos catalog/policy bundle; Keycloak roles are coarse admission only.
- Outbound partner automation uses durable canonical Svix publications and short-lived portal management.
- Coolify orchestration uses encrypted per-connector credentials and owner-scoped repositories.
- The normal AppHost graph completes migrations/provisioning before API/Blazor and exposes private management health/metrics.
- OpenAPI and generated Blazor/Coolify clients are deterministic outputs.
- Public Event and private Control Plane have independent project graphs; public source is reference-only.
- Business HTTP actions are owned by 20 thin MVC controllers. They dispatch through MediatR; Application handlers retain manual validation; shared infrastructure maps `ApplicationResult` to RFC7807 and applies one batched, fail-closed Cerbos HAL decision per response.
- Persistence repository/configuration ownership is focused while the EF model, snapshot, applied migrations, provider behavior, and protected generated provider clients remain unchanged.

## Key Decisions

1. Resume only the implementation gaps that survived current-source reconciliation.
2. Do not count mandatory-provider implementation as alignment backlog work.
3. HTTP posture inventory precedes contract suites and operational drills.
4. HAL validation lives in one handwritten client boundary, never generated source.
5. UI mutation authority remains link-only; no browser role/scope inspection.
6. Real authenticated Playwright evidence is required because server/component tests cannot prove browser accessibility or secret absence.
7. Theme/CSS cleanup follows browser evidence and does not redesign the private visual identity.
8. No alternate provider path, compatibility alias, or direct public/private project reference is permitted.
9. Phase S is a completed prerequisite only; it does not satisfy A.1 or any later HTTP/HAL/browser/theme/product task.

## Validation Baseline

The completed Phase S Task 20 acceptance gate recorded:

- Architecture 100/100;
- Application 133/133;
- API 87/87;
- Infrastructure 50 passing with only the deployment-owned external Coolify probe skipped;
- Cerbos policy suite 217/217;
- deterministic generated contracts;
- serialized real provider/full AppHost 2/2;
- private Release build 0 warnings/errors;
- unchanged EF model/migration hashes and protected provider artifacts;
- public Event read-only boundary evidence.

Architecture gates assert current source, dependency, and runtime-topology capabilities. Completed plan prose remains historical context, not executable authority.

## Risks

- Route posture work can duplicate the Cerbos catalog if it creates a second authority; inventory must reference the catalog.
- Browser tests can accidentally use test authentication; C.1 must use the real Keycloak flow.
- Broad UI cleanup before replacement evidence can cause regressions; D.2 stays last.
- Public Event is heavily dirty with unrelated work; this workstream must not author changes there.
- Provider-backed guards use a process-local semaphore. Separate test processes can tear down the same fixed provider resources, so provider guards must remain cross-process serialized until a repository-wide lock is implemented.

## Handoff - 2026-07-16 Europe/Brussels

- **Current state:** Mandatory foundations and Phase S are complete; the resumed 11-task alignment backlog remains 0/11 with A.1 current.
- **Implemented:** controller-first, version-neutral MVC transport and focused five-layer ownership; Tasks 1-20 evidence is indexed in the plan.
- **Verified:** deterministic wire/client contracts, unchanged EF model/migrations/provider boundaries, centralized RFC7807, and batched fail-closed Cerbos HAL behavior.
- **Remaining:** A.1-A.3, B.1-B.3, C.1-C.3, and D.1-D.2 are all pending.
- **Next:** derive and lock A.1 runtime/OpenAPI posture inventory without changing provider architecture or redoing Phase S.
- **Docs updated:** `event-reference-alignment-plan.md`, `event-reference-alignment-context.md`, and `event-reference-alignment-tasks.md` record the Phase S handoff.
- **Blockers:** none.
- **Residual risk:** provider-backed guards require serialized cross-process execution; external Coolify verification remains credential opt-in.

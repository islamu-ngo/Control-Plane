<!-- ABOUTME: Reconciles the current private Event Control Plane implementation with the current public Event reference. -->
<!-- ABOUTME: Replaces stale roadmap assumptions with verified parity, concrete gaps, intentional exceptions, and ordered acceptance gates. -->

# Event Reference Current Alignment Report

> Status: Current-state research complete; implementation active. Of 29 todos, 17 are confirmed, 0 are ready-for-reverify, 2 are in progress, 9 are not started, and 1 is blocked at its remaining runtime acceptance.
>
> Target: `/home/amir/ISLAMU/Github/Event-Control-Plane`, branch `main`, current recorded HEAD `707d0bdc2d25264d1b7b83b61f902282870f57d8` plus this report's active private working tree.
>
> Reference: `/home/amir/ISLAMU/Github/Event`, branch `develop`, current recorded HEAD `8f62253c2589aea8512802e3d722c7a37f4c0aac` plus the user-owned working tree observed on 2026-07-20, including the active optional retained erasure-authority implementation.
>
> Report date: 2026-07-20, Europe/Brussels.
>
> Supersedes as a current implementation guide: `dev/report/EVENT_REFERENCE_ALIGNMENT_REPORT.md`. The earlier report remains a useful 2026-07-14 historical decision record.

## 1. Purpose

The private Control Plane has changed too substantially for the 2026-07-14 alignment report to remain an accurate implementation plan. Since that report was committed, the private repository changed 733 files with 75,803 insertions and 26,753 deletions. The API moved from minimal endpoints to version-neutral MVC controllers, authorization moved to a closed Cerbos-backed catalog, HAL mutation methods became explicit, mandatory provider topology was added, and product-domain webhooks became a durable Svix-only capability.

This report answers the current question: what still needs to change so Event Control Plane follows the same proven conventions, quality bar, structure, and executable rules as Event wherever that is correct, while preserving the Control Plane's private product boundary and stronger private architecture?

It provides:

1. A reconciled current-state assessment rather than a replay of the old roadmap.
2. A source-backed parity and non-alignment matrix across architecture, HTTP, authorization, persistence, integrations, UI, operations, dependencies, testing, and governance.
3. Exact **retain**, **adapt**, **implement**, **reject**, and **defer** decisions.
4. A dependency-ordered implementation roadmap with acceptance evidence.
5. Explicit warnings where the current Event reference is itself weaker or defective and must not be copied.

This is an implementation guide, not a request to make the repositories identical. Equivalent invariants matter more than identical syntax.

## 2. Decision Categories

| Category | Meaning | Required action |
|---|---|---|
| **Retain** | Control Plane already has equivalent or stronger behavior. | Keep it and protect it with the smallest useful regression gate. |
| **Adapt** | Event has a valuable invariant, but its mechanism conflicts with the private trust boundary or topology. | Reuse the invariant and implement the private equivalent. |
| **Implement** | A correctness, security, accessibility, operability, or governance gap is verified. | Close it in the phase specified by this report. |
| **Reject** | Copying the Event mechanism would weaken Control Plane or violate a product boundary. | Document and test the intentional exception. |
| **Defer** | The capability is not justified by a current contract or measured need. | Do not scaffold it; reopen only at the stated decision gate. |

Priorities mean:

- **P0**: a shipped production path can fail, leak, duplicate, mis-authorize, or become unrecoverable.
- **P1**: the implementation is materially incomplete or can drift without detection.
- **P2**: maintainability, evidence breadth, or product polish should improve after P0/P1 closure.

## 3. Non-Negotiable Boundaries

### 3.1 Repository direction and provenance

The public Event repository must remain independently self-hostable and must never reference private Control Plane code. Private code may consume public assets only through an approved package, project, schema, or generated-client boundary. Imported public files retain their recorded provenance and generated status.

The 73-row import receipt reproduces against private import commit `9099b0a`: 71 rows match the recorded public commit exactly and the remaining two mismatches are documented. At the current private baseline, 24 imported files remain unchanged, 33 have evolved, and 16 have been removed. This is strong historical evidence, but it is not a license conclusion. The public source carries AGPL-3.0-or-later; legal review remains the authority for obligations. `[Control Plane: docs/provenance/]`

### 3.2 Svix-only outbound product webhooks

Control Plane product-domain publication is now implemented and must remain Svix-only. Do not restore:

- local webhook delivery;
- composite Local/Svix dispatch;
- generic provider selection abstractions;
- public self-hosted provider selection UI;
- the removed partner callback delivery pipeline under a new name.

Provider callback ingestion and product-domain publication remain different protocols. Provider callbacks must remain fail-closed until authenticity can be verified. `[Control Plane: docs/SVIX_WEBHOOK_OPERATIONS.md]`

### 3.3 Private BFF and UI identity

Retain protected server-side authentication tickets, serialized token refresh, antiforgery logout, server-only bearer forwarding, and the Control Plane fleet-console design. Event's interaction and circuit patterns are references; its visual identity and raw-token storage mechanisms are not copy targets. `[Control Plane: src/Event.ControlPlane.Blazor/Authentication/]` `[Control Plane: DESIGN.md]`

### 3.4 Architectural direction

The private API is now controller-first MVC. Keep it that way. The previous report's instruction to preserve minimal API modules is obsolete. Controllers should stay thin, dispatch through `ISender`, use shared transport results, and rely on the central authorization/HAL infrastructure. `[Control Plane: src/Event.ControlPlane.API/]` `[Control Plane: tests/Event.ControlPlane.Architecture.Tests/MvcControllerConventionTests.cs]`

### 3.5 Evidence over documentation

Executed behavior outranks comments, plans, and string-search architecture tests. A green solution build does not prove an isolated Docker build, a Blazor circuit event, provider acceptance ambiguity, or a real restore.

### 3.6 Optional retained erasure authority is managed deployment intent

Event's approved location-erasure durability contract has exactly two modes: `ApplicationDatabase` is the one-database default and keeps erasure transactional, while `RetainedAuthority` is an explicit higher-assurance deployment that adds an independently retained PostgreSQL authority so pre-erasure application backups can be corrected before traffic. Secret presence must never activate retained mode, retained failures must never fall back, and a second database in the same restore set must not be advertised as protection.

Control Plane now represents this as typed deployment intent and opaque secret references. Retained mode receives a separate PostgreSQL service and volume, and the canonical mode/connection settings flow only to Event migration and API services—never Event UI, public responses, health details, logs, audit, or retained evidence. The private schema, migration, generated contracts, manifest graphs, UI, and recovery documentation are confirmed by the Todo 29 evidence. The public Event implementation is still active under `dev/active/optional-retained-erasure-authority/`; Control Plane must not claim released cross-repository compatibility before the public final audit ships.

## 4. Evidence Method and Limitations

### 4.1 Evidence order

Evidence is ranked as follows:

1. Executed end-to-end or focused runtime proof.
2. Current source and generated contracts.
3. Tests that execute the claimed behavior.
4. Static architecture tests.
5. Current operational and architecture documentation.
6. Archived plans and historical reports.

### 4.2 Citation convention

- `[Control Plane: path:line]` identifies private source.
- `[Event: path:line]` identifies public reference source.
- `[Executed 2026-07-18: description]` identifies a command or purpose-built runtime proof performed during this audit.
- Line numbers describe the audited baseline and may move after implementation.

### 4.3 Snapshot caveat

The private repository was clean before report creation. The public repository already contained extensive user-owned ATProto and configuration work, including modified and untracked files. This audit read that working tree because it is the user's current Event codebase; it did not modify it. Claims that depend on the public reference are therefore valid for the stated commit plus that working tree, not for the commit alone.

### 4.4 Verification limitations

Docker Desktop was unhealthy during the focused container and commit-ambiguity checks. The migration image defect is deterministic from its project graph and Dockerfile, but isolated image execution and fresh-volume ownership remain unexecuted. These are reported as source-confirmed or high-confidence risks, not as successful runtime demonstrations.

## 5. Executive Assessment

### 5.1 Bottom line

Control Plane is no longer broadly behind Event in architecture. It now has high structural alignment and, in several private-product areas, a stronger boundary:

- version-neutral MVC controllers and thin `ISender` dispatch;
- Clean Architecture project boundaries;
- closed Cerbos policy/resource catalog and fail-closed HAL filtering;
- deterministic OpenAPI and generated-client checks;
- protected BFF tickets instead of browser token storage;
- explicit Keycloak, Cerbos, Svix, Coolify, migration, and management-listener topology;
- dedicated durable Svix publication state rather than a generic provider abstraction;
- focused persistence repositories, configuration classes, migrations, leases, and audit evidence.

The maturity gap has moved. It is now concentrated in five areas:

1. **Production-path correctness**: the migration Dockerfile cannot reproduce the migration project's current dependency graph.
2. **Runtime boundaries hidden by request-scoped tests**: interactive Blazor circuit calls lose the bearer token after `HttpContext` disappears.
3. **Retry and side-effect semantics**: the unit of work retries on the same tracked context, while credential files are created or rotated inside retryable database delegates.
4. **Provider acceptance ambiguity and recovery**: accepted Svix messages can be duplicated or incorrectly dead-lettered, and dead letters lack operator remediation.
5. **Executable governance**: implementation has outrun private documentation, architecture gates, CI, and branch protection.

### 5.2 Alignment scorecard

| Area | Current assessment | Decision |
|---|---|---|
| Solution and Clean Architecture structure | Strongly aligned | Retain |
| MVC/API organization | Strongly aligned; old report obsolete | Retain |
| HTTP contract rigor | Largely aligned with specific gaps | Implement P0/P1 |
| Authentication and Cerbos authorization | Strong external boundary; internal catalog hole remains | Implement P0/P1 |
| HAL production | Strong server authority; client validation incomplete | Adapt P1 |
| Persistence and migrations | Strong model/repository breadth; retry semantics unsafe | Implement P0 |
| Svix-only product publication | Correct specialization; ambiguity/recovery incomplete | Implement P0/P1 |
| BFF host | Strong ticket design; circuit forwarding broken | Adapt P0 |
| UI lifecycle behavior | Good breadth; customer-detail race and coverage gaps | Implement P1 |
| Design and accessibility | Strong identity and basics; measurable responsive/contrast gaps | Implement P1/P2 |
| Operations and recovery | Good topology/config artifacts; drills are mostly documentary | Implement P1 |
| Managed Event erasure durability | Private typed intent, persistence, generated contracts, parsed manifests, UI, and restore semantics implement the approved two-mode design; public runtime release remains in progress | Retain and enforce |
| Dependencies and generated contracts | Strong lockfile/central-package practice | Retain and enforce |
| Test breadth | Large and useful; two architecture tests currently fail | Repair P0/P1 |
| CI and repository governance | Below both the implementation and intended quality bar | Implement P1 |

### 5.3 Live implementation progress (2026-07-20 Europe/Brussels)

This is a live execution overlay, not a change to the decisions or acceptance criteria in this report. **Confirmed** requires both a checked todo in `.omo/plans/event-reference-current-alignment-implementation.md` and a confirmed `task-completed` record for this plan in `.omo/start-work/ledger.jsonl`. **Ready-for-reverify** means implementation evidence exists but fresh independent confirmation is absent or a prior final verdict was not confirmed. **In progress** means implementation, diagnosis, or evidence closure remains active. **Not started** means the plan remains unchecked and the current-plan ledger has no accepted task evidence. **Blocked** means the remaining acceptance cannot be executed safely under the current conditions.

| Todo | Live status | Exact current evidence | Residual blocker or next proof |
|---|---|---|---|
| 1. Architecture gates and local provider ports | **Blocked** | `.omo/evidence/event-reference-current-alignment/task-1/verification.md`; `.omo/evidence/event-reference-current-alignment/task-1/apphost-concurrency/runtime-recovery.md` | Source, build, architecture, manifest, and private dynamic-binding evidence are green. The dual-AppHost runtime remains unconfirmed because every usable unchanged public profile attaches a pre-existing public volume; do not run it again until a safe isolated public profile exists or the user explicitly authorizes that attachment. |
| 2. Exact reproducible release inputs/images | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-2/release-images/docker-runtime-verification.md`; `.omo/start-work/ledger.jsonl` | None for Todo 2; later aggregate release/restore gates remain separate todos. |
| 3. Production configuration and process health | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-3/config-health/README.md`; `.omo/evidence/event-reference-current-alignment/task-3/config-health/apphost-runtime.md`; `.omo/evidence/event-reference-current-alignment/task-3/config-health/apphost-runtime-migration-failure.md`; `.omo/start-work/ledger.jsonl` | None for Todo 3; worker and independent private-only runs passed initial/replayed migrations, dependency health transitions, explicit API `WaitForCompletion`, live local-token expiry contrast, source suites/builds, and exact cleanup. The historical exit `1` remains honestly unattributed because its exception was not retained. |
| 4. Provenance/reference observation boundary | **Confirmed** | `.omo/start-work/artifacts/task-4/boundary/evidence.md`; `.omo/start-work/ledger.jsonl` | None for Todo 4. |
| 5. Interactive Server bearer continuity | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-5/adversarial-verify.json`; `.omo/start-work/ledger.jsonl` | None for Todo 5. |
| 6. Retry-safe transaction contract | **Confirmed** | `.omo/evidence/task-6/uow/postgres-runtime/README.md`; `.omo/start-work/ledger.jsonl` | None for Todo 6. |
| 7. Durable credential-file reconciliation | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-7/credential-crash-matrix/README.md`; `scripts/qa/todo7-credential-crash-recovery.sh`; `tests/Event.ControlPlane.CredentialCrashHarness/Event.ControlPlane.CredentialCrashHarness.csproj`; `.omo/start-work/ledger.jsonl` | None for Todo 7. |
| 8. Registration/cache/request-universe/actor-kind closure | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-8/http-auth/README.md`; `.omo/start-work/ledger.jsonl` | None for Todo 8. |
| 9. Svix acceptance fence and transport truth | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-9/svix-acceptance/README.md`; `.omo/start-work/ledger.jsonl` | None for Todo 9. |
| 10. Fair Svix reconciliation and lease semantics | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-10/svix-fairness/README.md`; `.omo/start-work/ledger.jsonl` | None for Todo 10. |
| 11. BFF readiness and authority refresh | **In progress** | `.omo/evidence/event-reference-current-alignment/task-11/bff-readiness-authority/README.md`; `.omo/evidence/event-reference-current-alignment/task-11/bff-readiness-authority/VERIFIER.md`; `.omo/start-work/ledger.jsonl` | All seven earlier verifier findings were implemented; current local gates and the focused exact-process API stop/restart lane pass. The final full Aspire/Keycloak re-verification was interrupted and is no longer authorized because the user prohibited further Aspire/container-heavy local runs, so Todo 11 remains unconfirmed without mislabeling the partial provider result. |
| 12. Strict JSON and RFC 7807/OpenAPI contract | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-12/http-contract/README.md`; `.omo/start-work/ledger.jsonl` | None for Todo 12; final regeneration remains Todo 21. |
| 13. Actor-partitioned limits and workload timeouts | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-13/workload-policies/README.md`; `.omo/start-work/ledger.jsonl` | None for Todo 13. |
| 14. Server/client HAL contracts and relation ledger | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-14/hal-ledger/verification.md`; `src/Event.ControlPlane.Client/Contracts/ControlPlanePageHalTargets.cs`; `tests/Event.ControlPlane.Migration.CharacterizationTests/ControlPlaneHalRelationLedgerTests.cs`; `tests/Event.ControlPlane.Migration.CharacterizationTests/ControlPlaneProductionHalPageMatrixTests.cs`; `.omo/start-work/ledger.jsonl` | None for Todo 14. |
| 15. Customer-detail stale-work lifecycle | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-15/customer-lifecycle/visual/README.md`; `.omo/start-work/ledger.jsonl` | None for Todo 15; the final mobile action squeeze and CSS-isolation loss were corrected before independent functional and visual confirmation. |
| 16. Deployment-operation resume | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-16/deployment-resume/README.md`; `.omo/start-work/ledger.jsonl` | None for Todo 16. |
| 17. Svix dead-letter operations and retention | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-17/webhook-operations/README.md`; `tests/Event.ControlPlane.Persistence.IntegrationTests/OutboundWebhookPublicationOperationsPostgreSqlTests.cs`; `.omo/start-work/ledger.jsonl` | None for Todo 17; worker and independent verifier both passed the full non-provider matrix, real PostgreSQL 3/3, Cerbos 241/241, deterministic contracts, source audit, redaction checks, and exact provider cleanup. |
| 18. Svix telemetry and business correlation | **In progress** | `.omo/plans/event-reference-current-alignment-implementation.md`; `.omo/start-work/ledger.jsonl` | Implementation is active after Todo 17 confirmation. A new corrective migration will preserve the confirmed Todo 17 artifact while adding bounded correlation/trace context; listener tests, real trace evidence, provider-backed migration proof, and independent verification remain required. |
| 29. Optional retained erasure-authority deployment | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-29/retained-erasure-authority/VERIFIER.md`; `.omo/evidence/event-reference-current-alignment/task-29/retained-erasure-authority/visual/README.md`; `.omo/evidence/event-reference-current-alignment/task-29/retained-erasure-authority/upstream-observation.md`; `.omo/start-work/ledger.jsonl` | None for the private Todo 29 contract. The default and retained graphs, opaque-secret boundary, schema-v2 compatibility, schema-v3 migration, deterministic generated contracts, UI behavior, and independent restore semantics are confirmed without Aspire or containers. Public OREA-000 through OREA-130 are observed confirmed and OREA-140 remains current, so released cross-repository compatibility is intentionally not claimed. |
| 19. Complete endpoint posture inventory | **Not started** | `.omo/plans/event-reference-current-alignment-implementation.md`; `.omo/start-work/ledger.jsonl` | Todo 29's managed Event deployment prerequisite is confirmed; Todo 19 still waits for the remaining route-stabilization dependencies through Todo 18, and no accepted Todo 19 evidence exists. |
| 20. Operation-specific idempotency | **Not started** | `.omo/plans/event-reference-current-alignment-implementation.md`; `.omo/start-work/ledger.jsonl` | Depends on Todos 6, 7, and 19; no accepted Todo 20 evidence exists. |
| 21. Final contracts, clients, locks, and repeated builds | **Not started** | `.omo/plans/event-reference-current-alignment-implementation.md`; `.omo/start-work/ledger.jsonl` | Todo 29's generated deployment contracts are confirmed; final regeneration still waits for stabilized routes/contracts through Todo 20, and no accepted Todo 21 evidence exists. |
| 22. Populated migrations, concurrent migrators, and leases | **Not started** | `.omo/plans/event-reference-current-alignment-implementation.md`; `.omo/start-work/ledger.jsonl` | Waits for the corrective migrations and provider work; no accepted Todo 22 evidence exists. |
| 23. Responsive, contrast, token, and command-status behavior | **Confirmed** | `.omo/evidence/event-reference-current-alignment/task-23/design-a11y/README.md`; `.omo/evidence/event-reference-current-alignment/task-23/design-a11y/visual/`; `.omo/start-work/ledger.jsonl` | None for Todo 23; independent functional verification passed Migration 68/68, Architecture 187/187, Blazor 73/73 and zero-warning product builds, while two fresh visual reviewers passed all 21 final route/viewport captures. |
| 24. Semantic recovery-set validation | **Not started** | `.omo/plans/event-reference-current-alignment-implementation.md`; `.omo/start-work/ledger.jsonl` | Todo 29 confirms that the managed authority database is excluded from the Control Plane's own recovery set; aggregate validation still depends on Todos 2, 17, and 22. |
| 25. Isolated restore-and-operate evidence | **Not started** | `.omo/plans/event-reference-current-alignment-implementation.md`; `.omo/start-work/ledger.jsonl` | Todo 29's topology prerequisite is confirmed; the remaining runtime, migration, telemetry, and recovery prerequisites have no accepted Todo 25 evidence yet. |
| 26. Mandatory CI and repository rules | **Not started** | `.omo/plans/event-reference-current-alignment-implementation.md`; `.omo/start-work/ledger.jsonl` | Waits for the named checks and runtime proofs to exist; no accepted Todo 26 evidence exists. |
| 27. Governance/operations/provenance reconciliation | **Not started** | `.omo/plans/event-reference-current-alignment-implementation.md`; `.omo/start-work/ledger.jsonl` | Waits for implementation decisions through Todo 26; no accepted Todo 27 evidence exists. |
| 28. Authenticated seven-route browser lane | **Not started** | `.omo/plans/event-reference-current-alignment-implementation.md`; `.omo/start-work/ledger.jsonl` | Final-wave prerequisites remain open; no accepted Todo 28 evidence exists. |

#### QA incidents and local-history containment

Two runtime-QA incidents remain part of the live evidence and are not converted into successful acceptance:

1. A diagnostic command emitted runtime environment and short-lived dashboard material into transient tool output. No value, credential, process identifier, or sensitive local path is reproduced or retained in this report; task runtime resources were stopped and retained evidence was scanned. Receipt: `.omo/evidence/event-reference-current-alignment/task-1/apphost-concurrency/secret-hygiene-incident.md`.
2. An invalid public AppHost profile selection fell back to a default profile and attached pre-existing public named volumes before the run was stopped. No volume was deleted, reset, restored, renamed, or repaired; persistent impact remains unknown, so the dual-runtime acceptance is blocked. Receipt: `.omo/evidence/event-reference-current-alignment/task-1/apphost-concurrency/runtime-recovery.md`.

Implementation also created 15 local commits despite the plan's explicit `Commit: N` boundary. They are preserved on `main` from baseline `bc6508a` through current `707d0bd`; no reset, amend, rebase, or history rewrite was used to conceal the mutation. The executable local `.git/hooks/pre-commit` now exits nonzero and blocks further commits while this plan remains active. Nothing in this live status authorizes staging, committing, pushing, or rewriting those commits.

## 6. What Changed Since the Earlier Report

The old report must not be used as a backlog without this reconciliation.

| Earlier report claim or premise | Current reality | Disposition |
|---|---|---|
| Preserve Control Plane minimal API modules. | Business routes are now expressed by 20 version-neutral MVC controllers. | Obsolete; retain MVC. |
| Endpoint posture inventory is missing. | `ControlPlaneEndpointBaselineTests` inventories the current route posture and OpenAPI surface. | Closed; extend the existing inventory only. |
| Customer update HAL advertises POST for PUT. | Mutation registration now records explicit methods and method-correct tests exist. | Closed. |
| Product-domain Svix publication is absent/deferred. | A ten-event catalog, durable publication model, migrations, processor, gateway, reconciliation, worker, health, and tests now exist. | Obsolete; audit the implementation. |
| Legacy partner callbacks should remain separate. | The legacy callback delivery pipeline was intentionally removed during the Svix-only cutover. | Obsolete; do not restore it. |
| Generated operation count is 74. | The current observed development/OpenAPI surface is 80 operations and the production surface is 79. | Historical count only. |
| Browser automation is an Event parity requirement. | Event removed its tracked E2E suite. Browser evidence may still be justified for private risk, but it is not literal parity. | Reclassify as risk-driven P2. |
| Main gaps are architecture adoption and UI breadth. | Architecture and route breadth are largely present; high-risk gaps are runtime, recovery, and enforcement. | Replace roadmap. |

The prior report remains valuable for its boundaries, evidence hierarchy, strict HTTP recommendations, HAL-as-authority model, accessibility goals, and warning against mechanical copying.

## 7. Current Reference Patterns to Preserve or Adapt

### 7.1 Patterns worth preserving in both repositories

1. **Controller-first transport with application dispatch.** Thin controllers make route metadata and transport semantics reviewable while keeping business logic in application handlers.
2. **Strict request-pipeline order.** Correlation, exception handling, forwarded headers, routing, rate limiting, authentication, scope/actor enrichment, authorization, timeout, and endpoint execution form a security contract.
3. **Central endpoint and authorization catalogs.** Route classification must be executable and must close over the independent universe of request types.
4. **HAL as server-produced action authority.** UI affordances derive from resource links, while the server still reauthorizes every action.
5. **Retry-aware EF transactions.** Failed attempts clear tracking; unsupported nesting is explicit; transient retry and concurrency translation are tested. Event demonstrates the important cleanup invariant. `[Event: src/Explore.Persistence/EfCoreUnitOfWork.cs:62]` `[Event: src/Explore.Persistence/EfCoreUnitOfWork.cs:81]` `[Event: src/Explore.Persistence/EfCoreUnitOfWork.cs:107]`
6. **Blazor circuit-aware outbound authentication.** Interactive server events cannot assume request `HttpContext`. Event explicitly bridges circuit state. `[Event: src/Explore.Blazor/Services/TokenCircuitHandler.cs:32]` `[Event: src/Explore.Blazor/Services/CircuitAccessTokenService.cs:139]`
7. **Generated-client boundaries.** UI components depend on UI services/adapters, not directly on transport details.
8. **Explicit lifecycle states and stale-work rejection.** Loading, empty, error, success, mutation, conflict, and completion states are product behavior.
9. **Dedicated migrator and readiness gating.** Database migration must remain outside API startup in the private production topology.
10. **Source-backed operations.** Recovery, lease reclaim, migration locking, correlation, and provider ambiguity need executable drills, not only runbooks.

### 7.2 Event mechanisms not safe to copy mechanically

The current Event tree is a reference, not an infallible template.

- Event's circuit code stores access tokens in circuit/singleton stores. Control Plane should bridge an opaque session or ticket reference and re-resolve through `OidcSessionTokenService`; copying raw-token storage would weaken the private ticket boundary.
- Event's `CodeHygieneTests` combines the repository root with bare project names, although test projects live below `tests/`. The focused tests executed successfully while scanning zero files. `[Event: tests/Event.Architecture.Tests/CodeHygieneTests.cs:17]` `[Event: tests/Event.Architecture.Tests/CodeHygieneTests.cs:141]`
- Event's current `Skip` rule does not govern `[Explicit]`, and the current tree contains explicit tests. Do not import a partial policy.
- Event's public browser suite was removed. Do not create private browser infrastructure merely to claim parity.
- Event and Control Plane have different production migration and provider topologies. Preserve the private dedicated migrator and Svix-only boundary.
- Event UI sources also contain responsive/container-query debt. Copy the behavioral invariant, then verify it in the private component hierarchy.
- Event's UoW behavior should inform failure cleanup, but Control Plane must retain its own application/persistence contract and decide `SaveChanges` ownership explicitly.

## 8. Detailed Non-Alignment Matrix

### 8.1 Build, dependency, and container integrity

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P0 Implement** | The migration project references Infrastructure, and startup calls `AddControlPlaneSvixPublisher`, but the migration Dockerfile copies neither the Infrastructure project nor its lockfile/source before locked restore and `--no-restore` publish. Production Compose builds this Dockerfile. | `[Control Plane: src/Event.ControlPlane.MigrationService/Event.ControlPlane.MigrationService.csproj:13]` `[Control Plane: src/Event.ControlPlane.MigrationService/Program.cs:14]` `[Control Plane: src/Event.ControlPlane.MigrationService/Dockerfile:15]` `[Control Plane: compose.production.yaml:152]` | Add the already-required Infrastructure project inputs to the Docker build graph. Prove an isolated clean-context migration image build in locked mode. |
| **P0 Verify** | The non-root migrator may not own fresh mounted secret/evidence directories; unlike API/Blazor images, the migrator image does not prepare them. | `[Control Plane: src/Event.ControlPlane.MigrationService/Dockerfile]` `[Control Plane: compose.production.yaml]` | Boot production Compose from fresh named volumes as the configured non-root user; prove migration and Svix secret access without manual `chown`. |
| **P1 Implement** | SDK resolution drifts: `global.json` requests 10.0.300 with `latestPatch`, local verification resolved 10.0.301, while Docker pins 10.0.300. The checker verifies text, not resolved SDK identity. | `[Control Plane: global.json]` `[Control Plane: src/Event.ControlPlane.API/Dockerfile]` | Choose one policy: exact pin everywhere or intentionally permit patch drift and record the resolved SDK in CI. |
| **P1 Implement** | All 19 solution projects have lockfiles and Docker restores locked, but repository-wide locked restore is not a merge gate. | `[Control Plane: Directory.Packages.props]` `[Control Plane: scripts/check-generated-contracts.sh]` | Run locked restore/build in CI and fail on lock drift. Do not add a new dependency tool. |
| **P1 Verify** | Parallel builds can instantiate the generated client project more than once with a shared output, and a historical run recorded an intermittent `IOException`. One current Release build succeeded. | `[Control Plane: tests/Event.ControlPlane.Migration.CharacterizationTests/Event.ControlPlane.Migration.CharacterizationTests.csproj]` | Run repeated clean parallel Release builds. If reproduced, remove the duplicate build path or isolate output; do not mask it with retries. |

### 8.2 API transport and HTTP contract

Current strengths to retain:

- 20 version-neutral MVC controllers with architecture tests.
- 80 development/OpenAPI operations and 79 production operations.
- thin controller-to-`ISender` dispatch and shared application-to-HTTP results.
- correlation, problem details, authentication, Cerbos, rate-limit, timeout, and OpenAPI infrastructure.
- deterministic OpenAPI/client generation and wire-parity tests.

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P0 Implement** | Secret-bearing bootstrap-proof and registration-challenge success responses do not set `Cache-Control: no-store`; the portal response already demonstrates the correct private convention. | `[Control Plane: src/Event.ControlPlane.API/Initialization/BootstrapHttpResults.cs:11]` `[Control Plane: src/Event.ControlPlane.API/ManagedInstances/ManagedEventInstanceContracts.cs]` `[Control Plane: src/Event.ControlPlane.API/Onboarding/WebhookPortalController.cs:44]` | Apply one shared secret-response cache policy to every response carrying a proof, challenge, credential, or portal secret. Add real HTTP assertions. |
| **P0 Implement** | Missing, duplicate, blank, or oversized registration-challenge headers return from the authorization filter without an authentication result, allowing later model binding to produce 400 rather than deterministic 401. | `[Control Plane: src/Event.ControlPlane.API/ManagedInstances/RegistrationChallengeAuthenticationFilter.cs:36]` `[Control Plane: tests/Event.ControlPlane.API.IntegrationTests/Wave3MvcRealHttpQaTests.cs]` | Fail fast with the stable authentication problem contract before body binding. Test missing, duplicate, blank, oversized, invalid, expired, and consumed values. |
| **P1 Implement** | Validation and unexpected-error problem details omit the stable `code` extension used by application failures. | `[Control Plane: src/Event.ControlPlane.API/ProblemDetails/ControlPlaneExceptionHandlers.cs:82]` `[Control Plane: src/Event.ControlPlane.API/ProblemDetails/ControlPlaneExceptionHandlers.cs:181]` | Define and assert one RFC 7807 matrix for validation, authentication, authorization, conflict, timeout, transport, and unexpected errors. |
| **P1 Implement** | Request-body deserialization is mixed: 19 of 26 observed body contracts use strict JSON while seven remain permissive, including initialization, Coolify, partner bootstrap, and capacity inputs. | `[Control Plane: tests/Event.ControlPlane.API.IntegrationTests/ControlPlaneMvcJsonSerializationParityTests.cs]` | Make strictness explicit per endpoint; reject unknown members for security/command contracts unless a documented compatibility requirement exists. |
| **P1 Adapt** | Three fixed-window policies are global by policy and execute before authenticated actor enrichment, allowing unrelated actors to contend for one bucket. | `[Control Plane: src/Event.ControlPlane.API/Platform/ControlPlaneApiPlatformExtensions.cs]` | Partition by stable authenticated actor/tenant where available and by safe fallback at unauthenticated edges. Add cross-actor non-interference tests. |
| **P1 Adapt** | One 30-second timeout class covers workloads with different latency and ambiguity profiles. | `[Control Plane: src/Event.ControlPlane.API/Platform/ControlPlaneApiPlatformExtensions.cs]` | Create only the workload classes justified by current routes, especially provider mutation versus local read. Prove cancellation and 504 problem behavior. |
| **P1 Retain/extend** | The route posture inventory now exists, but it does not yet carry every decision field needed for change review. | `[Control Plane: tests/Event.ControlPlane.API.IntegrationTests/ControlPlaneEndpointBaselineTests.cs]` | Extend this inventory—do not create a second one—with request type, actor kind, Cerbos classification, ownership source, sensitivity, JSON posture, idempotency, rate policy, and timeout policy. |
| **P1 Inventory** | Fourteen of 45 mutations use idempotency. The correct gap is an operation-by-operation risk inventory, not global middleware. | `[Control Plane: src/Event.ControlPlane.Application/Features/]` | Require idempotency for retried create/remote-effect operations; explicitly exempt deterministic revision-bound transitions. |

### 8.3 Authorization and HAL

Current server behavior is strong: 34 registered mutation relations use explicit methods; the filter removes unauthorized links; all mutations remain server-authorized; and startup/tests close many catalog and route mismatches.

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P0 Implement** | `AuthorizationBehavior` passes requests that do not implement the marker interface, while the expected authorization universe is derived from that same marker. A concrete internal query can therefore fall outside the catalog even when its HTTP route is protected. | `[Control Plane: src/Event.ControlPlane.Application/Behaviors/AuthorizationBehavior.cs:23]` `[Control Plane: src/Event.ControlPlane.Application/Authorization/ControlPlaneAuthorizationCatalog.cs]` `[Control Plane: src/Event.ControlPlane.Application/Features/OperatorAuthority/Requests/Queries/GetOperatorAuthorityQuery.cs]` | Build the expected request universe independently from all concrete MediatR request types in application assemblies. Every request must be explicitly authorized or explicitly classified as internal/public. |
| **P1 Implement** | Catalog classification and current actor kind are not independently proven compatible for direct application dispatch. | `[Control Plane: src/Event.ControlPlane.Application/Authorization/]` | Reject wrong-kind dispatch before handler execution and test human, partner-machine, registration-challenge, worker, and internal paths. |
| **P1 Adapt** | `ControlPlaneHal.HasLink` checks relation presence only. The generated adapter uses fixed endpoints, so malformed links do not create an immediate redirect bypass, but a malformed link can enable an invalid action. | `[Control Plane: src/Event.ControlPlane.Client/Contracts/ControlPlaneHal.cs:11]` | Add relation-specific method/target validation in the client adapter layer. Validate resource identity, revision where required, and exact route shape without turning the client into an authorizer. |
| **P1 Implement** | A future raw HAL producer can bypass the central mutation registry unless its resource is also recognized by the authorization filter. | `[Control Plane: src/Event.ControlPlane.API/Infrastructure/ControlPlaneHalAuthorizationProcessor.cs]` | Add one architecture/runtime test that rejects unregistered mutation relations and unauthorized raw mutation links. |
| **P1 Adapt** | Admin role projection happens at cookie sign-in, while the cookie can live eight hours without principal revalidation. API Cerbos remains the primary defense, but shell/navigation authority can become stale. | `[Control Plane: src/Event.ControlPlane.Blazor/Authentication/]` | Revalidate or refresh shell authority at a bounded interval; prove revoked admin claims stop producing privileged affordances while API denial remains fail-closed. |

### 8.4 Application transactions and non-database side effects

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P0 Implement** | `ControlPlaneUnitOfWork` retries the delegate on the same `DbContext` without clearing failed-attempt tracking. It also silently joins an ambient transaction and calls `SaveChanges` again. | `[Control Plane: src/Event.ControlPlane.Persistence/Repositories/ControlPlaneUnitOfWork.cs:24]` `[Event: src/Explore.Persistence/EfCoreUnitOfWork.cs:62]` `[Event: src/Explore.Persistence/EfCoreUnitOfWork.cs:81]` | Clear tracking between failed attempts, make nesting fail-fast or explicitly owned, preserve the original exception during rollback cleanup, and define `SaveChanges` ownership once. |
| **P0 Confirmed** | A focused SQLite retry proof observed one tracked entity on attempt two. Replaying a stable key failed with a duplicate-tracking exception and committed zero rows; adding only `ChangeTracker.Clear()` before retry produced one durable row. The Npgsql execution strategy also classified `NpgsqlException(TimeoutException)` as retryable. | `[Executed 2026-07-18: real ControlPlaneUnitOfWork retry probe on .NET 10.0.301]` | Add the smallest repository regression suite for transient retry, stable-key replay, rollback, nested call, concurrency translation, and PostgreSQL commit ambiguity. |
| **P0 Implement** | Bootstrap secret rotation performs filesystem mutation inside a retryable database transaction. A commit retry can rotate the file, then replay the delegate against stale input. | `[Control Plane: src/Event.ControlPlane.Application/Features/Initialization/ControlPlaneBootstrapService.cs:189]` | Separate durable intent/DB state from file application, or make replay deterministic and reconciled. Prove failure before and after file replacement. |
| **P0 Implement** | Connector creation/rotation and managed-instance registration stage credential files before database commit; transaction failure can orphan secrets, while retry can repeat side effects. | `[Control Plane: src/Event.ControlPlane.Application/Features/InfrastructureConnections/]` `[Control Plane: src/Event.ControlPlane.Application/Features/ManagedInstances/]` | Introduce no generic outbox. Add the minimum durable intent and compensating cleanup/reconciliation for these existing file effects. Test crash/failure boundaries. |
| **P1 Implement** | Filesystem cleanup and old-secret removal failures are mostly warnings, with no complete operator-visible reconciliation ledger. | `[Control Plane: src/Event.ControlPlane.Infrastructure/Security/ProtectedDeploymentBootstrapSecretStore.cs]` | Expose bounded pending/orphaned secret work to health, metrics, audit, or an operator endpoint; add safe retry. |

### 8.5 Persistence, migrations, leases, and ownership

Current strengths to retain:

- explicit entity configurations and focused repositories;
- optimistic revisions and database uniqueness constraints;
- migration serialization through a dedicated service;
- durable operation/publication claims and expired-lease recovery;
- explicit product ownership instead of copying Event tenant-query filters;
- PostgreSQL integration tests for critical ownership and publication behavior.

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P1 Implement** | Migration tests cover model/current behavior but do not prove upgrade from a populated pre-Svix legacy database through the full current chain. | `[Control Plane: src/Event.ControlPlane.Persistence/Migrations/]` | Restore a representative pre-cutover database, run every migration once, and verify identities, payload hashes, uniqueness, ownership, and removal of legacy callback state. |
| **P1 Implement** | The concurrent migration lock is characterized mainly by source/static assertions. | `[Control Plane: src/Event.ControlPlane.MigrationService/DatabaseMigrationWorker.cs]` | Start two real migrators against one PostgreSQL database. Prove one owner, deterministic loser/waiter behavior, readiness, and post-migration Svix convergence. |
| **P1 Implement** | Lease-reclaim behavior is well tested per subsystem but lacks a common failure-injection matrix for crash-before-effect, crash-after-effect, settle failure, and expired owner. | `[Control Plane: tests/Event.ControlPlane.Persistence.IntegrationTests/]` | Add only missing cross-owner cases, especially after provider acceptance and before local settlement. |
| **P2 Retain** | Event tenant filters are not the correct ownership mechanism for this private operator product. | `[Control Plane: src/Event.ControlPlane.Persistence/Repositories/]` | Keep explicit owner/account predicates and prove cross-owner denial in repository and API tests. Do not import ambient tenant filters. |

### 8.6 Svix-only publication

Current strengths to retain:

- a closed ten-event catalog with schema and owner rules; `[Control Plane: src/Event.ControlPlane.Application/Webhooks/ControlPlaneWebhookEventCatalog.cs]`
- canonical payload bytes and hashes persisted at enqueue; `[Control Plane: src/Event.ControlPlane.Application/Webhooks/ControlPlaneWebhookPublicationEnqueuer.cs]`
- fixed Svix provider identity and database uniqueness for owner/event/idempotency;
- provider calls outside short database transactions;
- explicit retry, ambiguity, reconciliation, published, and dead-letter states;
- no Local, Composite, or generic provider implementations;
- source tests that prohibit the removed legacy callback pipeline.

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P0 Implement** | If the worker crashes after Svix accepts a publish but before local ambiguity/published state is stored, the expired claim returns as ordinary due work and publishes again. Lookup-first behavior only begins after `AmbiguousSinceAt` is persisted. | `[Control Plane: src/Event.ControlPlane.Application/Webhooks/OutboundWebhookPublicationProcessor.cs:39]` `[Control Plane: src/Event.ControlPlane.Application/Webhooks/OutboundWebhookPublicationProcessor.cs:104]` `[Control Plane: src/Event.ControlPlane.Domain/Webhooks/OutboundWebhookPublication.cs]` | Persist an acceptance-unknown state before the ambiguous remote boundary or otherwise fence expired claims into lookup-first recovery. Prove accept-then-process-kill without duplicate effect. |
| **P0 Implement** | A successful 2xx with missing, malformed, or oversized message ID is classified as permanent failure and dead-lettered even though Svix may have accepted the message. | `[Control Plane: src/Event.ControlPlane.Infrastructure/Webhooks/SvixMessagePublisher.cs:100]` `[Control Plane: src/Event.ControlPlane.Infrastructure/Webhooks/SvixMessagePublisher.cs:301]` | Classify every accepted-but-unprovable response as ambiguous. Reassess 5xx/transport classes against actual ambiguity and test malformed/oversized/truncated bodies. |
| **P0 Implement** | Ordinary due work is concatenated before ambiguous work and then truncated, so sustained ordinary load can starve reconciliation. | `[Control Plane: src/Event.ControlPlane.Application/Webhooks/OutboundWebhookPublicationProcessor.cs:39]` | Reserve capacity or use deterministic fair ordering. Prove bounded ambiguous age under continuous ordinary load. |
| **P0 Implement** | Dead letters are not operator-visible or remediable through API/UI; terminal failures are weakly represented in audit/health. | `[Control Plane: docs/SVIX_WEBHOOK_OPERATIONS.md]` | Add the minimum list/detail/retry-or-resolve operator flow, HAL-authorized and audited. Include failure code and immutable payload identity without exposing sensitive payload data. |
| **P1 Implement** | The one-minute claim competes with up to 30-second reconciliation and 30-second publication timeouts, without renewal or safety margin. | `[Control Plane: src/Event.ControlPlane.Application/Webhooks/OutboundWebhookPublicationProcessor.cs:20]` `[Control Plane: src/Event.ControlPlane.Infrastructure/Webhooks/SvixMessagePublisher.cs]` | Derive lease duration from the bounded remote path or renew before expiry. Prove a slow response cannot create a second active owner. |
| **P1 Implement** | Attempt exhaustion can dead-letter before the intended 12-hour provider idempotency/reconciliation window. | `[Control Plane: src/Event.ControlPlane.Application/Webhooks/OutboundWebhookPublicationProcessor.cs:23]` | Drive ambiguity lifetime from elapsed time/deadline, not only ten attempts. Keep retry bounds for ordinary unavailability. |
| **P1 Implement** | Generic logging exists, but Svix-specific attempt, ambiguity age, reconcile result, dead-letter, and terminal-latency signals are incomplete; obsolete callback telemetry remains registered. | `[Control Plane: src/Event.ControlPlane.ServiceDefaults/]` | Add bounded metrics/traces and remove orphan callback instruments. Prove correlation from API mutation to publication to provider evidence. |
| **P1 Verify** | Tests use controlled HTTP fixtures but do not prove a real Svix receiver/signature flow or accept-then-drop behavior. | `[Control Plane: tests/Event.ControlPlane.Infrastructure.IntegrationTests/SvixMessagePublisherTests.cs]` | Add one real-provider test lane or deterministic receiver fixture covering signature verification, stable event ID, and duplicate delivery. |
| **P1 Decide** | Local canonical payload retention after provider acceptance is fixed in code but not a documented data-governance decision. | `[Control Plane: src/Event.ControlPlane.Application/Webhooks/OutboundWebhookPublicationProcessor.cs:20]` | Document retention, deletion, audit, replay, and sensitive-field rules; enforce them with one cleanup test. |

### 8.7 BFF, token forwarding, and host health

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P0 Confirmed** | `UserAccessTokenHandler` clears caller authorization and can resolve a ticket only when request `HttpContext` exists. Interactive Server events later run without it, so API calls are sent without bearer authorization. | `[Control Plane: src/Event.ControlPlane.Blazor/Services/UserAccessTokenHandler.cs:20]` `[Event: src/Explore.Blazor/Services/TokenCircuitHandler.cs:32]` | Add a circuit-scoped bridge for an opaque session/ticket reference, then re-resolve through `OidcSessionTokenService`. Do not store raw access tokens in browser state. |
| **P0 Runtime proof** | The real private flow `IControlPlanePartnerService -> FleetControlPlaneApiAdapter -> ControlPlaneApiClient -> UserAccessTokenHandler` forwarded a bearer with `HttpContext`, then sent none after the same accessor became null. The result reproduced twice. The corresponding public bridge proof retained circuit authorization. | `[Executed 2026-07-18: private/public circuit bearer probes on .NET 10.0.301]` | Test initial request, interactive event, reconnect, refresh, logout, ticket eviction, two simultaneous users, and no cross-circuit token resolution. |
| **P1 Implement** | Blazor readiness proves OIDC discovery but not downstream API reachability, protected ticket-store/data-protection health, or graceful session-store shutdown behavior. | `[Control Plane: src/Event.ControlPlane.ServiceDefaults/ControlPlaneServiceDefaultsExtensions.cs:46]` `[Control Plane: src/Event.ControlPlane.Blazor/Program.cs:135]` | Define liveness/readiness narrowly: process health for liveness; required auth/API/session dependencies for readiness. Prove failure and recovery transitions. |
| **P1 Retain** | Protected server-held tickets, serialized refresh leases, compare-and-swap rotation, and antiforgery logout are stronger than copying Event's raw circuit token store. | `[Control Plane: src/Event.ControlPlane.Blazor/Authentication/]` | Preserve these invariants while fixing circuit continuity. |

### 8.8 UI lifecycle, routes, and HAL dispatch

The current client has six primary RCL routes: overview, fleet, customers, customer detail, connections, and deployments. The host also owns `/` and `/Error`.

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P1 Implement** | Customer detail does not fence overlapping route loads by generation, requested ID, or returned ID. A delayed response for customer A can overwrite customer B. | `[Control Plane: src/Event.ControlPlane.Client/Pages/Customers/ControlPlaneCustomerDetailPage.razor:200]` | Add the same generation/identity acceptance rule used by the strongest existing pages. Test A-to-B navigation with A completing last. |
| **P1 Implement** | Archive/restore checks HAL and revision before confirmation but does not revalidate after the dialog. State can change while confirmation is open. | `[Control Plane: src/Event.ControlPlane.Client/Pages/Customers/ControlPlaneCustomerDetailPage.razor:235]` | After confirmation, re-check current resource identity, relation, revision, and busy state before dispatch. Test relation removal and revision change while the dialog is open. |
| **P1 Implement** | Loading and error branches contain no `h1`, while host focus-on-navigation targets `h1`. Summary partial failure is silent. | `[Control Plane: src/Event.ControlPlane.Client/Pages/Customers/ControlPlaneCustomerDetailPage.razor:16]` | Keep a stable page heading through every state and expose summary failure as a bounded status/error. |
| **P1 Implement** | Only a small subset of the observed 28 page/relation pairs has positive and negative dispatch coverage. | `[Control Plane: tests/Event.ControlPlane.Blazor.IntegrationTests/]` | Build one relation-to-page ledger and test each high-impact action for absent link, valid link, stale link, busy state, dispatch arguments, conflict, success refresh, and error focus. |
| **P1 Decide** | Deployment operations can be displayed when known, but durable resume/discovery of active operations is not an explicit API/UI contract. | `[Control Plane: src/Event.ControlPlane.Client/Pages/Deployments/]` | Decide whether operators must resume after reconnect. If yes, add the smallest HAL-authorized active-operation query; if no, document the limitation. |
| **P1 Repair docs/tests** | The active browser plan names dashboard/managed-instances/operations/operators routes that do not match the current six-route client. | `[Control Plane: dev/active/]` | Regenerate route gates from the current route catalog and delete stale route names. |
| **P2 Implement** | Pages use generation fencing inconsistently and generally do not cancel/dispose superseded work. Cancellation is an efficiency improvement; identity/generation fencing is the correctness requirement. | `[Control Plane: src/Event.ControlPlane.Client/Pages/]` | Standardize acceptance first. Add cancellation only where it reduces real provider/server work. |
| **P2 Fix** | Root `ABOUTME` describes an overview while `/` redirects to Fleet. | `[Control Plane: src/Event.ControlPlane.Blazor/Components/Pages/ControlPlaneHome.razor]` | Make the comment and navigation contract truthful. |

### 8.9 Design system, responsiveness, and accessibility

Current strengths to retain include the Control Plane visual identity, 44px action targets, logical CSS properties, reconnect UI, shared action/header/panel primitives, and useful live-region/focus behavior on several command pages.

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P1 Implement** | The shared page header uses a container query, but four of six routes do not place it beneath the required query container. At 375px, a two-column header remained uncollapsed unless an ancestor container was injected. | `[Control Plane: src/Event.ControlPlane.Client/Components/Common/ControlPlanePageHeader.razor.css]` `[Executed 2026-07-18: Chromium 375px component proof]` | Put the container contract in the shared layout/component boundary or use the existing viewport breakpoint. Verify all six routes at 375, 768, and 1280px. |
| **P1 Implement** | Functional input lines use `#A6B1AB` on white, approximately 2.21:1, below the 3:1 non-text contrast target; some borders are lower still. | `[Control Plane: src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor]` `[Control Plane: DESIGN.md]` | Adjust only functional boundaries/states to meet contrast while preserving the design identity. Verify normal, hover, focus, disabled, warning, and error states. |
| **P1 Implement** | Customer detail lacks consistent post-command focus/live-region behavior, while several other pages combine focus and live announcements in a way that can duplicate speech. | `[Control Plane: src/Event.ControlPlane.Client/Pages/]` | Define one shared command-completion rule: focus when context changes materially; live announcement for concise status; avoid announcing the same text twice. |
| **P2 Consolidate** | Theme authority is split across inline Mud theme values, CSS custom properties, and `DESIGN.md`. | `[Control Plane: src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor]` `[Control Plane: src/Event.ControlPlane.Blazor/wwwroot/css/control-plane.css]` | Choose one runtime token authority and map MudTheme/CSS to it. Do not redesign the product. |
| **P2 Decide** | No durable tracked Playwright/axe/Lighthouse suite currently proves authenticated keyboard, reflow, forced-colors, reduced-motion, reconnect, or focus behavior. Event no longer supplies a suite to copy. | `[Control Plane: tests/]` | After P0/P1, add the smallest risk-based browser lane if component/integration tests cannot prove these behaviors. |

### 8.10 Operations, topology, configuration, and recovery

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P1 Implement** | The recovery “drill” validates a manifest and runs fresh provider tests; it never restores the database dump or application/provider archives and never boots from restored state. | `[Control Plane: scripts/run-control-plane-recovery-drill.sh:14]` | Restore into an isolated environment, boot the actual version set, verify migrations/readiness/auth/provider state, and prove representative reads plus Svix reconciliation. |
| **P1 Implement** | The recovery validator checks checksums but not the semantic usability of the SQL dump, archives, image set, migration level, or provider evidence. Random files with recomputed checksums can pass. | `[Control Plane: scripts/validate-control-plane-recovery-set.sh]` | Validate archive structure and database restorability before destructive replacement; retain quarantine and make failure recoverable. |
| **P1 Repair** | Local Event and Control Plane AppHosts currently collide on Cerbos ports 3592/3593 and Svix port 8071. The intended architecture test does not catch this and is itself broken. | `[Control Plane: src/Event.ControlPlane.AppHost/Program.cs]` `[Event: src/Explore.AppHost/Properties/launchSettings.json]` `[Control Plane: tests/Event.ControlPlane.Architecture.Tests/LocalAspireConfigurationTests.cs]` | Allocate non-conflicting defaults or make ownership explicit. Run both AppHosts together and assert the actual bound ports. |
| **P1 Repair** | Migration health always registers OIDC discovery although the migration service does not configure an authority, producing misleading unhealthy management health. | `[Control Plane: src/Event.ControlPlane.MigrationService/Program.cs]` `[Control Plane: src/Event.ControlPlane.ServiceDefaults/Health/OidcDiscoveryHealthCheck.cs]` | Register only dependencies the process actually requires, or configure the intended dependency. Prove management endpoint semantics. |
| **P1 Implement** | Production environment validation omits trusted-proxy/host semantics; runtime parsers ignore malformed CIDR and permit overly broad networks despite runbook guidance. | `[Control Plane: docker/production-validation/validate-production-environment.sh]` `[Control Plane: compose.production.yaml]` | Parse and reject malformed/unsafe networks and hosts before deployment. Test loopback, private ranges, broad ranges, duplicate proxies, and malformed input. |
| **P1 Implement** | `DeploymentSecrets` resolution exists in code but is not coherently wired through `.env`, Compose, and runbooks, so core provisioning can fail with `deployment_secret_unavailable`. | `[Control Plane: src/Event.ControlPlane.Infrastructure/]` `[Control Plane: docs/PRODUCTION_OPERATIONS.md]` | Choose one supported source, wire it end-to-end, validate at startup/readiness, and document rotation. |
| **P1 Execute** | Real drills are still absent for migration lock, migration failure/readiness, generic lease reclaim, management-listener isolation, end-to-end correlation, and coordinated restore. | `[Control Plane: docs/PRODUCTION_OPERATIONS.md]` | Convert each claim into one repeatable failure-injection command and preserve evidence. |

### 8.11 Test enforcement, CI, and repository governance

| Priority | Finding | Evidence | Required action and acceptance |
|---|---|---|---|
| **P0 Repair** | The current Architecture suite has 101 passing and two failing tests. `FinalMandatoryHandoffTests` reads a mandatory plan moved from `dev/active` to `dev/archive`; `LocalAspireConfigurationTests` expects a missing AppHost `launchSettings.json` and stale provider assertions. | `[Control Plane: tests/Event.ControlPlane.Architecture.Tests/FinalMandatoryHandoffTests.cs:12]` `[Control Plane: tests/Event.ControlPlane.Architecture.Tests/LocalAspireConfigurationTests.cs:17]` `[Executed 2026-07-18: Architecture Release run]` | Update gates to assert current capabilities and current paths, not frozen plan prose. Restore a green suite without weakening the intended invariant. |
| **P1 Implement** | The private repository has no `.github` workflow, ruleset, or protected required checks. “Mandatory” scripts are manual. | `[Control Plane: scripts/check-mandatory-architecture.sh]` | Add one lean CI workflow: locked restore, Release build, tests, architecture/boundary/provider checks, generated-contract diff, and Docker builds. Configure required status checks. |
| **P1 Implement** | `check-mandatory-architecture.sh` omits Blazor, Migration Characterization, and Persistence suites. | `[Control Plane: scripts/check-mandatory-architecture.sh]` | Make the script enumerate the current solution's required suites or call the solution test command with explicit exclusions only where justified. |
| **P1 Reject/correct** | Event's skipped-test governance is currently vacuous: runtime reflection found zero source files; the current public tree contains five `Skip`, thirteen `Explicit`, and no commented `[Test]`. | `[Event: tests/Event.Architecture.Tests/CodeHygieneTests.cs:141]` `[Executed 2026-07-18: focused public hygiene tests and independent source count]` | Do not copy this test. Implement a private path-correct rule that governs both skip and explicit behavior, or omit it until CI policy requires it. |
| **P1 Implement** | Private `AGENTS.md`, `docs/ARCHITECTURE.md`, `docs/API.md`, `docs/WEBHOOK_EVENTS.md`, `docs/OPERATIONS.md`, and active plans contain pre-import, pre-MVC, pre-Svix, or wrong-route statements. | `[Control Plane: AGENTS.md]` `[Control Plane: docs/]` `[Control Plane: dev/active/]` | Reconcile governance after P0 design decisions. Keep a concise current task/verification table; archive completed plans rather than testing their wording. |
| **P1 Implement** | `EventReferenceAlignmentTests` freezes an old task status instead of testing current architecture. | `[Control Plane: tests/Event.ControlPlane.Architecture.Tests/EventReferenceAlignmentTests.cs]` | Replace plan-text assertions with source/behavior invariants or delete them when covered elsewhere. |
| **P1 Implement** | The public/private boundary checker proves it did not mutate Event during its own run, but recorded public HEAD/status observations can be stale and are not validated. | `[Control Plane: scripts/check-public-private-boundary.sh]` `[Control Plane: deploy/provenance/public-private-boundary.json]` | Separate immutable import receipt from current-reference observation. Validate recorded identity only when the command claims current equivalence. |
| **P1 Implement** | Generated-client reconciliation documentation names deleted paths and untracked evidence. Package boundary checks cover project references more strongly than package references. | `[Control Plane: docs/provenance/]` `[Control Plane: tests/Event.ControlPlane.Architecture.Tests/PublicPrivateBoundaryTests.cs]` | Update current generated locations and scan both project and package dependency graphs for prohibited public/private references. |

## 9. Stale Claim and Document Ledger

These corrections should be made as governance work, not hidden inside unrelated feature changes.

| Source | Stale statement | Current replacement |
|---|---|---|
| `AGENTS.md` | Import is still future work; Phase 0 prohibits copying; old generated client path is canonical. | Import is complete and recorded; current boundary/provenance rules govern subsequent adaptation. |
| `docs/ARCHITECTURE.md` | Describes pre-MVC or incomplete mandatory topology. | Document controller-first MVC, Cerbos catalog, dedicated migrator, Svix publication, and BFF ticket boundary. |
| `docs/API.md` | Overstates uniform problem `code` and strict request behavior. | Publish the actual RFC 7807 and JSON posture matrix after closing gaps. |
| `docs/WEBHOOK_EVENTS.md` | Does not fully match the current ten-event implementation and ambiguity lifecycle. | Generate or verify event tables from the closed catalog and document retention/remediation. |
| `docs/SVIX_WEBHOOK_OPERATIONS.md` | Implies operational visibility/remediation that is not implemented. | Add the surface or narrow the runbook until it exists. |
| `docs/OPERATIONS.md` / `docs/PRODUCTION_OPERATIONS.md` | Recovery language implies a real restore drill. | Distinguish checksum validation from isolated restore-and-boot evidence. |
| `dev/active/mandatory-platform-dependencies/` references | Tests still expect active paths after archival. | Assert capabilities/current version manifest, not archived plan location. |
| Active browser plan | Names routes not present in the current client. | Derive gates from the six-route catalog. |
| Prior alignment report | Minimal API, missing Svix, 74-operation, and open HAL method claims. | Treat this report as the current guide. |

## 10. Implementation Roadmap

The ordering is intentional. Do not begin design-token consolidation or broad browser infrastructure while production images, circuit authentication, retries, and provider ambiguity are unsafe.

### Phase 0: Restore truth and safety in shipped paths

#### 0.1 Repair the migration image

1. Copy Infrastructure project, lockfile, and source into the migration Docker build context.
2. Run a clean locked restore and isolated publish/image build.
3. Boot the image under production Compose from fresh named volumes as the non-root user.
4. Add this exact image build to CI.

Exit evidence: isolated image build succeeds without prior solution artifacts; migration reaches intended health state against a fresh database.

#### 0.2 Restore bearer continuity across Blazor circuits

1. Capture only an opaque session/ticket reference at circuit open.
2. Resolve the protected ticket through the existing server-side store and `OidcSessionTokenService` for every outbound call.
3. Clear circuit state on logout/close/eviction and preserve refresh serialization.
4. Prove two-user isolation, reconnect, refresh, and null-`HttpContext` interaction.

Exit evidence: the actual adapter/client/handler chain sends the correct bearer after `HttpContext` becomes null and never crosses users.

#### 0.3 Make transaction replay safe

1. Make ambient/nested transaction behavior explicit.
2. Roll back best-effort without hiding the original failure.
3. Clear the change tracker before execution-strategy replay.
4. Lock behavior with stable-key transient retry and PostgreSQL commit-ambiguity tests.
5. Remove or reconcile file mutations inside retryable database delegates.

Exit evidence: retry commits exactly one intended durable state; no orphaned or double-rotated credential remains across every injected boundary.

#### 0.4 Make Svix acceptance ambiguity safe

1. Fence the remote boundary with an acceptance-unknown/lookup-first state.
2. Treat malformed successful responses as ambiguous.
3. Make reconciliation scheduling fair and lease-safe.
4. Add dead-letter visibility and HAL-authorized remediation.

Exit evidence: accept-then-crash, truncated 2xx, timeout, duplicate, sustained load, and settle failure all converge without unbounded duplicate publication or invisible terminal state.

#### 0.5 Close immediate HTTP/authorization defects

1. Apply `no-store` to every secret-bearing success response.
2. Make malformed registration challenge authentication return stable 401 before body binding.
3. Build the authorization universe independently from authorization marker interfaces.
4. Repair the two stale/failing Architecture tests.

Exit evidence: focused real HTTP/security tests and the full Architecture suite are green.

### Phase 1: Make contracts complete and executable

1. Extend the existing endpoint baseline with authorization, ownership, sensitivity, JSON, idempotency, rate, and timeout posture.
2. Complete the RFC 7807 `code` matrix and strict JSON decisions.
3. Partition rate limits by actor and create only justified timeout classes.
4. Add relation-specific HAL method/target/resource validation in the adapter layer.
5. Fence customer-detail loads and post-dialog command dispatch.
6. Complete the high-impact relation-to-page ledger.
7. Test a populated legacy-to-current migration chain and cross-owner denial matrix.

Exit evidence: every operation has one reviewable posture row and every high-impact UI action has positive/negative/stale dispatch proof.

### Phase 2: Convert operational claims into drills

1. Run two migrators against one PostgreSQL database.
2. Inject migration failure and prove API/readiness gating.
3. Prove expired lease reclaim at each remote-effect boundary.
4. Run Event and Control Plane AppHosts concurrently without port collision.
5. Trace one operator command through API, transaction, publication, provider, and audit evidence.
6. Restore a coordinated recovery set into isolation and boot it.
7. Validate trusted proxy, host, deployment secret, and management-listener behavior at runtime.

Exit evidence: each drill has a repeatable command, failure expectation, recovery expectation, and preserved artifact.

### Phase 3: Make the quality bar a merge gate

1. Add one private CI workflow for locked restore, Release build/test, architecture/provider/boundary checks, generated-contract cleanliness, and Docker image builds.
2. Configure required branch checks; a workflow file without protection is not enforcement.
3. Repair `check-mandatory-architecture.sh` coverage.
4. Replace plan-text tests with behavior/source invariants.
5. Reconcile `AGENTS.md`, architecture/API/webhook/operations docs, provenance observations, and active route plans.
6. Decide exact SDK patch policy and prove repeated parallel build stability.

Exit evidence: a drifted lockfile, generated client, policy catalog, Dockerfile dependency graph, public/private reference, skipped/explicit test, or stale architecture invariant fails before merge.

### Phase 4: Consolidate UI evidence and maintainability

1. Fix the shared responsive container contract and functional contrast.
2. Standardize command completion focus/live-region behavior.
3. Unify runtime theme-token authority without changing the design.
4. Decide deployment-operation resume semantics.
5. Add the smallest authenticated browser lane only for risks not provable below the browser.

Exit evidence: all six routes pass the agreed keyboard, focus, 375/768/1280 reflow, contrast, reconnect, and reduced-motion checks.

## 11. Dependency Summary

```text
Migration image ───────────────┐
Circuit bearer ────────────────┤
UoW replay + file effects ─────┼─> Phase 0 safety baseline
Svix ambiguity/remediation ────┤
HTTP/auth immediate defects ───┘
                               │
                               v
Endpoint/HAL/UI/migration contract completion
                               │
                               v
Real operational failure drills
                               │
                               v
CI + governance merge enforcement
                               │
                               v
Browser/design consolidation
```

The phase dependency is one-way: later evidence must not be used to excuse an earlier unsafe path.

## 12. Verification Plan

### 12.1 Verification snapshot from this audit

| Check | Result | Interpretation |
|---|---|---|
| Private Release solution build | Passed, 0 errors, 0 warnings | Normal project graph compiles; does not prove isolated Dockerfiles. |
| API Integration Release suite | 96/96 passed | Strong current MVC/HTTP baseline. |
| Architecture Release suite | 101 passed, 2 failed | Source/test governance is currently red for stale paths/assumptions. |
| Application, Blazor, Infrastructure, Migration focused suites | Process exit 0 | Useful breadth; exact counts were not captured by the compact runner output. |
| Private circuit bearer runtime probe | Reproduced twice | Null-`HttpContext` interactive calls omit bearer. |
| Public circuit bridge counter-proof | Passed | Circuit-aware mechanism is viable, but must be adapted to protected tickets. |
| Private UoW retry probe | Reproduced | Failed-attempt tracking survives; stable-key replay fails until tracker clear. |
| Public code-hygiene focused tests | Passed while scanning zero files | Reference test is vacuous and must not be copied. |
| Migration Docker image execution | Not run; Docker unhealthy | Source graph still proves missing Docker build inputs. |
| PostgreSQL commit ambiguity | Not run; Docker unhealthy | Remains a required Phase 0 test. |

### 12.2 Required report-integrity checks

Before accepting this report change:

1. validate every cited repo-relative file exists at the audited snapshot;
2. run `git diff --check`;
3. run the public/private boundary check;
4. confirm scoped private status contains only this report;
5. confirm public status is byte-for-byte unchanged from the initial observation.

### 12.3 Phase exit evidence

No phase is complete because code exists. A phase is complete only when:

- the named runtime behavior is executed at the real boundary;
- the smallest durable regression gate is committed;
- generated contracts/lockfiles are clean;
- relevant operations documentation describes the observed behavior;
- no intentional private/public boundary has been weakened.

## 13. Explicit Non-Recommendations

Do not:

1. rewrite the MVC API back to minimal APIs;
2. replace Cerbos with Event-specific authorization plumbing;
3. add a generic webhook provider interface, Local provider, Composite provider, or provider-selection UI;
4. restore the removed partner callback delivery system under the product-webhook label;
5. store raw access tokens in browser state or copy Event's token store verbatim;
6. replace protected BFF tickets with direct browser bearer handling;
7. add global idempotency middleware to every mutation;
8. import ambient Event tenant filters into explicit private ownership queries;
9. move migrations into API startup;
10. clone Event's visual design or replace the Control Plane CSS architecture wholesale;
11. copy Event's current code-hygiene test without fixing its source roots and `[Explicit]` policy;
12. build a broad Playwright platform before the P0/P1 runtime gaps are closed;
13. create new abstractions for speculative providers, event types, themes, or deployment modes;
14. treat a successful checksum validation as a recovery drill;
15. treat a green solution build as proof of every production Dockerfile;
16. treat architecture plan-text assertions as runtime evidence;
17. make licensing conclusions beyond preserving recorded source provenance and notices.

## 14. Goalpost Acceptance Criteria

The Control Plane can be called materially aligned with the current Event quality bar when all of the following are true:

### Runtime and security

- Every production image builds in isolation with locked dependencies and boots as its configured non-root user.
- Interactive Blazor circuit calls retain the correct user bearer without request `HttpContext` and cannot cross users.
- Every secret-bearing response is non-cacheable and secret-safe.
- Every application request is independently classified and authorized or explicitly exempted.
- Rate and timeout policies match actor/workload semantics.

### Transactions and integrations

- Transient retry clears failed-attempt state and commits one intended result.
- File/credential effects are replay-safe, compensatable, or durably reconcilable.
- Svix accept-then-crash and malformed-success cases converge through lookup-first ambiguity handling.
- Ambiguous work cannot starve, claims cannot overlap, and dead letters are visible/remediable.
- A populated legacy database upgrades through the current migration chain.

### UI and accessibility

- Every high-impact action is enabled only by a valid relation/method/resource/revision contract and remains server-authorized.
- Route changes and async completions cannot publish stale resource state.
- All routes retain a focusable heading in loading/error/success states.
- Functional contrast and 375/768/1280 responsive behavior meet the agreed standard.
- Browser evidence is added only where lower layers cannot prove the behavior.

### Operations and governance

- Migration locking, migration failure, lease reclaim, management isolation, correlation, and coordinated restore are executed drills.
- Private CI runs locked restore/build/test, generated checks, provider/boundary rules, and production image builds.
- Required status checks protect the integration branch.
- Governance documents describe the current MVC, Cerbos, Svix, BFF, migrator, and route architecture.
- The immutable import receipt is distinct from mutable current-reference observations.
- Public Event remains independent and unchanged by private verification.

## 15. Resolved Decisions

### 15.1 API architecture

Retain controller-first MVC, thin `ISender` dispatch, shared result mapping, version-neutral routes, and deterministic OpenAPI/client generation. Extend the existing endpoint baseline; do not introduce a parallel governance catalog.

### 15.2 Authorization and HAL

Retain Cerbos and server-authoritative HAL. Close the independent request-universe hole and add relation-specific client target validation without making the client an authorizer.

### 15.3 Application and persistence

Adopt Event's failed-attempt cleanup and explicit nesting invariants, adapted to the private UoW contract. Make credential/filesystem effects safe across retry and commit uncertainty.

### 15.4 Webhooks

Retain the ten-event Svix-only implementation and prohibition on Local/Composite/generic providers. Complete acceptance-unknown recovery, fairness, lease safety, observability, retention, and operator remediation.

### 15.5 Blazor host

Retain protected server-held tickets and refresh controls. Adapt Event's circuit-awareness by bridging an opaque private session reference, not a raw bearer token.

### 15.6 UI and design

Retain the six-route fleet-console identity and shared primitives. Fix lifecycle races, HAL target validation, responsive container ownership, functional contrast, and command-completion accessibility.

### 15.7 Operations

Retain the dedicated migrator, management listener, mandatory provider topology, and recovery-set concept. Replace documentary drills with isolated restore/boot and real failure injection.

### 15.8 Governance

The next broad improvement is not more architecture. It is making the existing architecture truthful and mandatory through current tests, CI, required checks, accurate documentation, and production-image verification.

### 15.9 Final answer to the alignment question

Event Control Plane is now structurally close to Event and should not undergo another wholesale architectural rewrite. The shortest path to comparable quality is to preserve the current MVC/Cerbos/Svix/BFF design, repair the five verified runtime and recovery fault lines, complete the existing contract inventories, and turn the resulting guarantees into merge and operational gates. Alignment now means **equivalent enforced behavior**, not more copied code.

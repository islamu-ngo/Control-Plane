<!-- ABOUTME: Defines the development-only implementation contract for current Event and private Control Plane alignment. -->
<!-- ABOUTME: Maps the complete October audit to bounded architecture slices without replacing the completed provider foundation. -->

# Event Reference Alignment — Implementation Plan

Last Updated: 2026-10-18 Europe/Brussels

## 0. Planning Metadata

- **Original request:** Implement all recommendations from the Event/API/Blazor comparison, following the Event implementation-plan skill, this repository's Clean Architecture and UI patterns. Backward compatibility is not required because the products are in development. Research current guidance on the web. This request authorizes planning, not implementation.
- **Workstream:** `dev/active/event-reference-alignment/`; re-baseline the existing workstream rather than create a competing backlog.
- **Planning status:** CTO-refined, **Split Applied**; revision `ERA-2026-10-18-r2`; implementation approval pending.
- **Change classification:** Behavioral Delta. Active P01 prevents unsupported deployment/redeploy effects. Registration, configuration, recovery, API and UI improvements remain programme commitments in the [follow-up backlog](../../backlog/event-reference-alignment-follow-ups.md).
- **Complexity:** Active slice M: one safety outcome in existing Application seams. Original programme XL: twenty-four slices, nine current test suites and coordinated public contracts. Only P01 is executable from this triad; P02–P24 require separately refined activation packets.
- **Primary layers:** Domain invariants → Application CQRS/ports/manual validation → Persistence repositories → Infrastructure provider adapters → thin API MVC controllers; server-authenticated Blazor host → handwritten client adapter → existing client components.
- **I-VSD document:** [Provider-responsibility review](../../../islamic-value-sensitive-design/workstreams/i-vsd-event-reference-alignment.md).
- **I-VSD status / disposition:** `stale` + `refresh-required` for r2 because scope, task mappings and the initial refusal-only behavior changed. The existing report describes r1; its six findings remain open. Refresh is required before implementation, not retroactively asserted here.
- **CTO review:** Applied & Aligned (2026-10-18); planning refinements only, conditional execution readiness.
- **User approval:** Awaiting approval.
- **Matched intents:** active deployment validation, durable-command refusal and HAL eligibility. The original endpoint, schema, UI, policy, CI and bootstrap intents belong to their named backlog owners; P01 adds no endpoint, migration or public dependency.
- **Skills/rules consulted:** public `senior-cto-feedback` and all review resources, prior `implementation-plan`, `grill-me`, `conventional-commit`, `ip-clean-room`, I-VSD integration/report contracts; API/Application/Blazor/testing rules; private `AGENTS.md`, `docs/ARCHITECTURE.md`, `docs/TESTING.md`, `DESIGN.md`. Ponytail: smallest complete change, not a framework transplant.
- **Private fallback contract:** public intent registries describe a different product. The private owning layers, paths, mandatory providers, PostgreSQL-only persistence, MVC/MediatR pipeline, and Interactive Server UI take precedence. Public counterpart changes follow Event's native CQRS and public documentation rules.
- **Resolved intake decisions:** cover all twenty audit findings, the previous eleven pending alignment tasks, dependency maintenance, and governance updates; preserve completed work. Replace obsolete development contracts rather than add aliases. Keep Event independently self-hostable; keep Configurator separate. Prefer existing workflows and house components. Do not introduce a replacement mediator, auth provider, frontend, or multi-database matrix.
- **Execution decisions:** planning does not create branches/worktrees, fetch, switch branches, commit, run generators, or start services. An implementing agent first establishes a clean task-owned execution context without discarding current work. Existing active documents are tracked here despite the public skill's ignored-ledger assumption; do not change ignore rules or untrack them as incidental work.
- **Validation conflicts requiring approval:** (1) CTO guidance requires an observed failing Red invariant before production changes, while its phase-gate guidance permits only an end-of-phase build/test. Proposed narrow resolution: one selected offline Red invocation before Green, then the ordinary single Release build/selected project test. Until explicitly accepted, Red execution and implementation are blocked; an authored test is not observed Red. (2) Actual restore/provider/authenticated-browser proof remains a separately approval-blocked programme release requirement. No such runtime execution is authorized by this planning review.

### 0.1 CTO Scorecard And Right-Sizing Decision

Scores are design assessments out of five, not test results or product certification.

| Dimension | Before → refined | Evidence and remaining gate |
|---|---|---|
| Completeness | 3 → 4 | All twenty findings and eleven prior tasks retained; exact active call sites and Worst Break added. Follow-up/public packets still need activation review. |
| Correctness | 2 → 4 | Corrected recovery ownership, obsolete tool paths, preview bypass and misleading Red sequencing. No build/runtime evidence produced. |
| Coherence | 2 → 4 | One independently shippable refusal slice; twenty-three named follow-ups; I-VSD accurately marked stale rather than silently carried forward. |

Right-sizing triggers: multiple independent intents, twenty-four major phases, cross-layer/public big-bang delivery, and a backend safety outcome that can ship independently. **Split Applied:** keep P01 active; graduate P02–P24 with requirements, owners, activation triggers and acceptance in the backlog. This changes execution scope, not the commitment to all original outcomes. No deferred finding is accepted as permanently safe.

## 1. Executive Summary

Control Plane already has the right private foundation: Keycloak admission, Cerbos authorization, durable Svix publication, Coolify orchestration, encrypted credentials, restart-safe operations, MVC controllers, and a protected server-side UI. Replacing that architecture would create more risk than value.

The immediate problem is compatibility with **current October Event**, not missing architectural layers. Generated deployments omit required secret/bootstrap configuration, use obsolete database/erasure settings, expose the wrong management ingress, and submit an outdated tenant payload. Some successful-looking observations cannot establish convergence. Current native recovery tests establish supplied-artifact integrity, not restoration. UI background polling can outlive its authenticated circuit activity, and selectors miss later pages.

First stop unsupported deployment and redeploy mutations at every entry and execution boundary. **There is currently no proven supported tuple: P01 initially refuses new provisioning/dedicated onboarding and redeploy, including previously queued work; it does not certify a deployable release.** Existing read-only reconciliation and restart safety remain available under their existing checks. Re-enablement requires the compiler, authority, registration and convergence evidence in P02–P07 plus the activation matrix in P23. Subsequent slices deliver the remaining API/UI and Event-owned administration outcomes through narrow reviewed boundaries. Every destructive or externally consequential operation retains explicit authority, durable receipts and reconciliation after uncertain results.

**Non-goals:** public event/ticket/editor/AI feature parity; an Event visual clone; bundled Configurator; anonymous private GETs; forwarding browser cookies or bearer tokens; public-to-private project dependencies; production backward-compatibility shims; automatic deletion of existing development volumes; copying Event's entire CI/release framework.

## 2. Source-Grounded Current State Report

### 2.0 Pre-Flight Structural Context (Blast Radius)

Evidence is the inspected working trees, not only HEAD. Public Event was clean at `ac6e6a123c1ab9b32c16ab00e50e813bea29272f` (`develop`). Private HEAD was `707d0bdc2d25264d1b7b83b61f902282870f57d8` (`main`), with substantial pre-existing changes. No remote freshness is claimed. The code-review-graph snapshot is dated 2026-10-16 and matches HEAD, not all current dirty bytes. CTO review on 2026-10-18 verified relevant callers with indexed call graphs and source; name-only edges were checked, heuristic risk scores were not treated as findings.

```text
Flow: private deployment approval → durable provisioning coordinator
  → EventStackManifestBuilder → Coolify mutation/observation
  → Event migration/API/UI → registration challenge → managed instance evidence
Risk: critical; credentials, persistent authority, uncertain external side effects.
Anchors: EventManagementClientTests; RetainedErasureAuthorityManifestTests;
  ReleaseProvisioningTests; real PostgreSQL operation tests.

Flow: tenant creation → MVC → MediatR/manual validator → owner-scoped handler
  → EventManagementClient → public managed-tenant contract/canonical codec
Risk: critical; identity binding, directory operator, idempotency and capacity.
Anchors: EventManagementTenantProvisioningClientTests; customer/API contracts.

Flow: inbound authenticated circuit → CircuitSessionAccessor activity
  → page → FleetControlPlaneApiAdapter → UserAccessTokenHandler → private API
Risk: high; detached polling loses activity authority; API still fails closed.
Anchors: CircuitBearerContinuityTests; UserAccessTokenHandlerTests; page tests.

Flow: CONTROL_PLANE_RECOVERY_SET → Operations.Tests/RecoverySetTests
  → supplied-artifact integrity checks (not a restored supplied backup)
Risk: critical if integrity is relabelled as restoration.
Anchors: docs/TESTING.md; recovery tests; production restore runbook.
```

### 2.1 Evidence Log

Locators are repository-relative unless prefixed `Event:`. Recheck the affected slice before editing; the private baseline contains concurrent work.

| Claim | Evidence | Confidence | Notes |
|---|---|---|---|
| Current deployment environment is not current Event bootstrap | `src/Event.ControlPlane.Infrastructure/Provisioning/EventStackManifestBuilder.cs`; Event: `src/Explore.Secrets/Configuration/SecretAuthorityConfiguration.cs` | High, source | Explicit secret authority and current database-role configuration are required; old `POSTGRESQL_*` alone is insufficient. |
| Erasure authority selection/persistence differs | same builder; Event: `PrivacyErasureDurabilityOptions.cs:6-87` | High, source | Real namespace is `PrivacyErasure:Authority:Topology`; default embedded authority is not covered by an API-only optional media mount. |
| Browser ingress strips management credential | Event: `EventBffForwardedHeaderSanitizer.cs:11-42`, `EventApiProxyExtensions.cs:43-55,97-102`; private registration derives `/api/management/` from public endpoint | High, source | Do not relax browser header sanitization to make management work. |
| Event resolves directional registration secrets before registration | Event: `EventTriggerManagedRegistrationHandler.cs:53-60,181-190,247-249`; private provisioning steps inject only mode/URL/id/token | High, source | Requires the actual Event registration bundle, not merely a bootstrap token. |
| Current tenant body is rejected | `EventManagementClient.cs:1588-1619`; Event: `ManagedTenantProvisioningDtos.cs:7-49` and validator | High, source | Missing directory operator and obsolete invitation identity shape. |
| Convergence is indeterminate by construction | `CoolifyClient.Observation.cs:134-155`; `CoolifyServiceStateObservation.cs:12-13` | High, source | Domains always add an indeterminate drift code; registration-only values also need phase ownership. |
| Joining fingerprint fields with newline is ambiguous | `CreateCustomerAccountCommandHandler.cs:43-49,123-128,443-444`; partner create equivalent; validators allow newlines in values | High, source | Different field tuples can yield identical encoded bytes. This is not a SHA-256 collision. |
| Polling inherits an activity that is later revoked | deployments page `1120-1182`; `CircuitSessionAccessor.cs:61-70`; `ControlPlaneCircuitHandler.cs:31-37` | High, source | Detached work must not be granted long-lived ambient authority. |
| Some selectors only load the first page | deployments page `497-507`; overview `437-453` | High, source | Deployment/customer/connection/instance limits differ; bounded search must reach later targets. |
| Form error paths are flattened then not rendered | `FleetControlPlaneApiAdapter.cs:692-723`; `ControlPlaneUiText.cs:10-19` | High, source | Preserve typed error paths through to fields and a summary. |
| Supplied recovery integrity is not restoration | `tests/Event.ControlPlane.Operations.Tests/RecoverySetTests.cs`; `docs/TESTING.md` | High, source, 2026-10-18 | Earlier shell drill is deleted in the current tree. Native tests explicitly do not prove restore/schema compatibility; P14 must complete that separate proof. |
| Current checks use native .NET owners | `docs/TESTING.md`; `Event.ControlPlane.slnx`; `build/Contracts.proj`; `tools/Event.ControlPlane.Boundary` | High, source, 2026-10-18 | Nine suites including Operations.Tests. Deleted architecture/generated/recovery shell runners must not be resurrected by this plan. |
| Real PostgreSQL tests exist but are opt-in | `ControlPlaneUnitOfWorkPostgreSqlTests.cs:24-33`; `OutboundWebhookPublicationOperationsPostgreSqlTests.cs:205-312` | High, source | CI must provision the connection and reject an all-skipped result. |
| No in-repository GitHub workflows exist | root `.github`/`.ci` absence checked | High, local tree | External CI and actual repository settings were not inspected. |
| Existing telemetry is substantial | `ControlPlaneTelemetry.cs:18-106,190-269`; `ProviderTelemetryHandler.cs:9-53`; operations runbook `690-722` | High, source | Add export/privacy evidence and executable operations assets; do not rebuild Svix instrumentation. |
| Generated hashes matched their receipt on 2026-10-16 | `deploy/provenance/generated-artifacts-current.json`; historical hashes in context | Historical, bytes | Not recomputed in this CTO review; does not establish current-code regeneration or Event compatibility. |
| Event development migrations were re-baselined | Event: `docs/internal/BACKUP_RESTORE_UPGRADE.md:292-314`; PostgreSQL initial `20260929055344_Init` | High, source | Old development database histories are not automatically upgradeable. |
| A blocked compatibility row does not block approval | `Features/Deployments/DeploymentPreviewContracts.cs:72`; `EventDeploymentPreviewBuilder.cs:150-157`; revision handler → domain `EventDeploymentRevision.Approve` | High, source, 2026-10-18 | `HasBlockedSteps` reads steps only. P01 must integrate compatibility into the actual approval invariant, not just render a warning. Application paths are under `src/Event.ControlPlane.Application/`. |
| Shared provisioning seam covers direct and dedicated routes | `ActivePartnerDeploymentAccess.EnsureProvisionable` → preview eligibility, provisioning handler, processor and dedicated onboarding | High, source/call graph | Reuse this seam. Recheck at execution: an old approved/queued receipt is not current permission to mutate. |
| Redeploy bypasses that shared seam | `Features/Operations/ManagedInstanceOperationFeature.cs`; `ProvisioningOperationProcessor.ManagedInstance.cs`; `Features/ManagedInstances/Handlers/Queries/GetManagedEventInstanceQueryHandler.cs` | High, source | Separate scheduling, execution and HAL eligibility all need the same refusal decision. Read-only reconciliation after an uncertain effect must still run. |

### 2.2 Existing Implementation

- **Domain:** UUIDv7 identities, revision checks, append-only audit facts, lease-owned operations with bounded attempts and terminal states. Extend these invariants rather than create a second job engine.
- **Application:** MediatR handlers, explicit validators, owner-scoped access, repositories/ports, canonical desired state and idempotency, closed authorization vocabulary. No HTTP, EF queries, provider SDKs, or secret material in domain decisions.
- **Persistence:** PostgreSQL repositories, explicit EF configuration, transactions/advisory locks, protected credentials, durable leases/outbox. Dedicated migrator already locks migrations and performs provisioning; schema tests include real populated corrective-migration failure cases.
- **Infrastructure:** handwritten Event transport, generated Coolify transport, Svix and Cerbos adapters, deployment manifest compiler, bounded/redacted provider observations. Generated files are not hand-edited.
- **API:** authenticated private MVC, strict JSON, problem responses, rate/time budgets, request/HAL authorization, owner-before-policy semantics. Missing common authorization-unavailable metadata must be fixed without a second policy source.
- **UI:** Interactive Server, opaque protected BFF sessions, server-only bearer handler, handwritten typed result/HAL adapter, MudBlazor house wrappers and private theme. Existing cancellation/disposal and HAL target checks should be reused and completed, not replaced.
- **Public Event:** current secret authority, role-separated persistence, erasure authority topology, strict managed tenant contracts, configuration portability/import/ownership planning, SetupLive adapters, managed provider provisioning, richer diagnostics. Configurator is now a separate product; Event owns schemas and backend semantics.

### 2.3 Existing Tests And Verification Coverage

Retain all nine current suites: API Integration, Application Unit, Architecture, Blazor Integration, Infrastructure Integration, Migration.Characterization, Persistence Integration, PlatformDependencies Integration and Operations.Tests. `CredentialCrashHarness` is a supporting executable, not a tenth suite. Pure domain invariant tests live in the existing Application unit project; do not add a project for symmetry. The characterization project is not a database-migration suite. `docs/TESTING.md` owns native runners, serialized builds/provider tests and explicit generated-contract targets.

Existing important anchors include `CircuitBearerContinuityTests`, `ControlPlaneApiAdapterTests`, `EventManagementTenantProvisioningClientTests`, `RetainedErasureAuthorityManifestTests`, `ReleaseImageIntegrityTests`, `BackupRecoveryTests`, `ControlPlaneUnitOfWorkPostgreSqlTests`, `OutboundWebhookPublicationOperationsPostgreSqlTests`, and real Keycloak/full-AppHost contracts. Some architecture tests assert source contracts only; they complement, not replace, behavior tests. No maintained public browser suite was established from leftover build artifacts.

This planning session ran no .NET build/test. C#/Razor inspection was incomplete because Roslyn/Razor language servers were unavailable. Historical green counts are retained only in context, not adopted as a current baseline.

### 2.4 Existing Documentation, Contracts, And Research

Private authorities: [architecture](../../../docs/ARCHITECTURE.md), [API](../../../docs/API.md), [security](../../../docs/SECURITY.md), [production operations](../../../docs/PRODUCTION_OPERATIONS.md), [version compatibility](../../../docs/VERSION_COMPATIBILITY.md), [migration](../../../docs/MIGRATION.md), [secret rotation](../../../docs/SECRET_ROTATION.md), [public/private boundary](../../../docs/PUBLIC_PRIVATE_BOUNDARY.md), [design](../../../DESIGN.md). Retain `docs/provenance/` import receipts, `deploy/versions/mandatory-dependencies.json`, generated OpenAPI/clients, Cerbos policies, and protected-store recovery contracts.

Official web research, accessed **2026-10-16**; used for principles/contracts, not copied implementation:

| Source | Decision applied | Limit |
|---|---|---|
| [Microsoft Blazor security](https://learn.microsoft.com/en-us/aspnet/core/blazor/security/?view=aspnetcore-10.0), ASP.NET documentation via Context7 | Revalidate long-lived circuit authority; do not assume current `HttpContext`; browser callback enters a fresh authenticated activity | `InvokeAsync` alone only dispatches to the renderer; it does not create authenticated authority. |
| [PostgreSQL logical backup/restore](https://www.postgresql.org/docs/18/backup-dump.html) | Test restoration and ownership/roles as well as checksum integrity; inventory companion authorities | A database dump is not a complete system backup or PITR capability. |
| [EF Core applying migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying) | Dedicated reviewed migration deployment and immutable generated artifacts | Current repository lineage remains the authority; do not guess a cross-rebaseline upgrade. |
| [GitHub secure workflow use](https://docs.github.com/en/actions/reference/security/secure-use) | Least privilege, trusted artifacts, immutable dependencies, untrusted-PR isolation | Current docs prefer dependency lockfiles where supported; use verified full-SHA references as the minimum supported repo pattern, not floating tags. Secret masking is not a security boundary. |
| [OWASP logging guidance](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html) | Bounded interaction correlation, secret/PII exclusion, export sink tests, bounded collector failure | No general “log all requests/bodies” behavior. |
| [WCAG 2.2 quick reference](https://www.w3.org/WAI/WCAG22/quickref/) | Focus, error identification, nonduplicated status announcements, target size and responsive use | Search/source guidance, not an accessibility conformance audit; one attempted detailed-page extraction failed. |
| [RFC 9457](https://www.rfc-editor.org/info/rfc9457/) | Preserve interoperable HTTP problem details and typed validation errors | No pointless wholesale rewrite of working RFC7807-compatible responses. |

CTO research, accessed **2026-10-18**:

| Tool/source | Applied decision | Evidence limit |
|---|---|---|
| Tavily MCP, two research queries (backup verification; idempotent retries) | Requested research provider was actually attempted | Both returned HTTP 432 / usage limit. No Tavily research result was available; do not attribute fallback evidence to it. |
| Context7, Microsoft EF migration guidance and [applying migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying) | Reviewed deployment scripts/bundles and explicit lineage gates; no automatic crossing of the Event rebaseline | Framework guidance does not prove this repository's migration compatibility. |
| Context7, [TUnit test filters](https://github.com/thomhurst/TUnit/blob/main/docs/docs/execution/test-filters.md) | .NET 10 direct `--treenode-filter`; one named offline selection; no VSTest `--filter` | Minimum discovery counts alone are not proof of passed, non-skipped cases; retain actual results. |
| Anysearch, [PostgreSQL pg_verifybackup](https://www.postgresql.org/docs/18/app-pgverifybackup.html) | Integrity verification cannot replace restoring and operating on the restored data | Tool applies to physical base backups, not a validator for arbitrary `pg_dump` or CP archives. |
| Anysearch, [OWASP SSRF prevention](https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Request_Forgery_Prevention_Cheat_Sheet.html) | Approved management targets, DNS/IP policy and redirects disabled at the actual outbound boundary | URL validation alone does not solve connection-time rebinding or network policy. |
| Anysearch, [AWS safe retries](https://aws.amazon.com/builders-library/making-retries-safe-with-idempotent-APIs/) | Preserve explicit idempotent intent and reconciliation after uncertainty | Search excerpt only; full extraction returned a cookie shell. No detailed protocol claim rests on this source. |

No external implementation code was copied. Current checked-in contracts and owner-scoped source remain authoritative over generic guidance.

### 2.5 Current Pain Points / Improvement Areas

The twenty audit recommendations are fully retained through the following programme coverage map and [backlog receipt](../../backlog/event-reference-alignment-follow-ups.md). Only P01 is active. “Missing” means a verified source gap or a specifically named new capability, not a claim that every Event feature belongs in CP.

| Audit ID | Outcome to deliver | Requirement | Phase(s) |
|---|---|---|---|
| A01 | Current bootstrap, explicit secret authority, database roles and least privilege | R01 | P02, P03 |
| A02 | Correct durable erasure authority topology | R02 | P03 |
| A03 | Separate approved management ingress | R03 | P04 |
| A04 | Directional registration secrets and crash-safe handshake | R04 | P04 |
| A05 | Current tenant identity/directory operator body and hash parity | R05 | P05 |
| A06 | Migration-lineage-aware development transition | R06 | P01, P22 |
| A07 | Supplied-backup semantic validation and real restore proof | R07 | P14 |
| A08 | Truthful Coolify/domain/phase-owned environment convergence | R08 | P06 |
| A09 | Effective S3/mail/admin origin configuration | R09 | P07 |
| A10 | Fresh-activity authenticated polling | R10 | P09 |
| A11 | Unambiguous customer request fingerprints | R11 | P08 |
| A12 | Reachable paged inventory selections | R12 | P10 |
| A13 | Enforced full tests, non-skipped provider lane, release receipts | R13 | P13, P24 |
| A14 | Truthful HTTP/OpenAPI/HAL/cache and upstream contract boundary | R14 | P01, P12 |
| A15 | Structured form errors and unsaved-work protection | R15 | P11 |
| A16 | Safe URL state and cancellation/lifecycle | R16 | P10 |
| A17 | Long-circuit authority and authenticated browser evidence | R17 | P09, P24 |
| A18 | Day 0/2 configuration, SetupLive, provider provisioning, rotation, backup, upgrades, explicit supported modes | R18–R25 | P16–P23 |
| A19 | Correlation, doctor, privacy export tests, alerts/performance evidence | R26 | P15 |
| A20 | Honest locale scope, RTL/accessibility/private theme | R27 | P24 |

Previous pending tasks are absorbed, not marked retrospectively complete: A.1→P12; A.2→P05/P08/P12; A.3→P12; B.1/B.2/B.3→P11/P12; C.1/C.2/C.3→P09/P24 approval-blocked release proof; D.1→P13/P14/P15/P24; D.2→P24. Historical Phase 0, mandatory-provider foundation and Phase S remain completed history, not new implementation tasks.

### 2.6 Unknowns After Investigation

No proven deployable source/schema/image/lineage tuple is established. P01 therefore has an empty supported set, not a guessed happy path. Record observed facts and unknowns separately; do not build a generic release-registry parser, remote discovery service, override flag or new persistence solely for refusal. Re-enablement needs real image and lineage evidence in a separately reviewed follow-up.

Public capability consent/storage and exact schemas in D09 remain proposed designs, not execution-ready contracts. Each backlog activation must inventory existing owners, policies, persistence, generated outputs and tests, refresh I-VSD, then publish its public prerequisite before private consumption. CI settings, performance baselines and release-proof permissions remain unverified. Active execution requires I-VSD refresh, resolution of the Red policy conflict and user implementation approval.

## 3. Proposed Future State: Behavioral Contract & Scenarios

All requirements below are retained programme contracts, not a claim that P01 implements them all. `MUST`/`SHALL` remain mandatory for their owning backlog slices. Active acceptance is S06c/S14c and the unsupported-transition refusal subset of S06; reset/export, successful deployment and authorization-service 503 posture are deferred to their explicit owners.

### R01 — Supported deployment bootstrap
The system SHALL deploy only a pinned, supported development version with explicit secret authority, correct database accounts, and role-limited configuration.
- **S01:** GIVEN an approved supported deployment, WHEN it is prepared, THEN every process receives only its required configuration and can resolve its intended account; missing required configuration prevents submission.
- **S01b:** GIVEN a UI process or invalid provider selection, WHEN startup is attempted, THEN it cannot obtain database administrator/migration secrets and fails with a bounded, secret-free diagnostic where configuration is invalid.

### R02 — Durable erasure authority
The system MUST preserve the actual erasure authority across restart and coordinate it across every process that participates in erasure.
- **S02:** GIVEN each supported authority topology, WHEN an instance restarts, THEN its previously committed erasure state is preserved and consistently visible.
- **S02b:** GIVEN an incomplete volume/authority arrangement, WHEN deployment is requested, THEN it is rejected before any destructive provider action.

### R03 — Separate management ingress
Machine management SHALL use an explicitly approved reachable ingress; browser ingress MUST continue stripping privileged management credentials.
- **S03:** GIVEN an enrolled instance, WHEN management health is read, THEN the approved management service receives it; a browser-supplied privileged header never crosses the browser boundary.

### R04 — Directional registration
Registration MUST establish distinct directional credentials, consume challenges once, and reconcile uncertain completion without issuing duplicate authority.
- **S04:** GIVEN a fresh approved instance, WHEN registration completes, THEN each direction authenticates with its intended credential and the challenge is consumed.
- **S04b:** GIVEN a timeout after remote acceptance or a repeated challenge, WHEN registration resumes, THEN retained evidence determines the outcome; no plaintext credential is returned and no second identity is silently created.

### R05 — Current tenant identity contract
Tenant creation SHALL accept exactly one supported administrator identity, require the directory operator binding, and agree with the managed service's request fingerprint.
- **S05:** GIVEN valid external or local identity data, WHEN creation is approved, THEN the intended administrator and directory operator are bound to one tenant.
- **S05b:** GIVEN both/neither identities, changed input under a reused key, or a cross-owner target, WHEN submitted, THEN the operation is rejected without a second tenant or leaked owner evidence.

### R06 — Explicit development lineage
The system MUST reject unsupported schema lineage. It SHALL offer only a clearly labelled disposable-development reset or a separately reviewed export/import transition; neither is automatic.
- **S06:** GIVEN an old re-baselined development database, WHEN upgrade is requested, THEN normal image-only upgrade is blocked and the operator receives the required transition explanation.
- **S06b:** GIVEN data not declared disposable, WHEN a reset is proposed, THEN explicit resource-bound authorization is required and no unrelated volume is touched.
- **S06c — Worst Break invariant:** GIVEN an old approved/queued direct or dedicated provisioning operation, or a managed redeploy, whose current release/lineage is unsupported or unproven, WHEN admission or execution is attempted, THEN no new provider mutation is dispatched, retained resources remain unchanged and a bounded refusal/terminal precondition result identifies the reason. A previous ambiguous effect permits read-only reconciliation, never redispatch. Approval, an arbitrary version string or a stale receipt cannot bypass the current gate.

### R07 — Honest recovery
A recovery success claim MUST mean that the supplied recovery set restored into an isolated destination and its canary data, protected credentials, authority and post-restore operation were verified.
- **S07:** GIVEN a complete supplied backup, WHEN the approved restore-proof lane runs, THEN it restores those bytes, validates paired authorities, and records evidence tied to that backup's digest.
- **S07b:** GIVEN corrupt bytes, unsafe archive paths, a wrong key pair or incompatible lineage, WHEN checked/restored, THEN it fails closed, never prints success, and leaves the original deployment untouched.

### R08 — Truthful convergence
The system SHALL distinguish matching, drifted and unobservable state, and SHALL compare only configuration owned by the current lifecycle phase.
- **S08:** GIVEN a matching observable service, WHEN reconciled, THEN it can reach a matching state; unknown domains cannot be asserted as either success or confirmed drift.
- **S08b:** GIVEN challenge-only configuration already consumed, WHEN steady-state reconciliation runs, THEN it neither reintroduces the challenge nor treats its absence as ordinary drift.

### R09 — Effective provider configuration
Selected storage/mail providers and public/admin origins MUST have effective validated configuration, not merely appear in a preview.
- **S09:** GIVEN local media or S3, supported mail selection and canonical origins, WHEN prepared, THEN effective runtime settings match the selection; unsupported/incomplete combinations fail before submission.

### R10 — Authenticated polling
Read-only operation refresh SHALL run only inside fresh authenticated activity and stop visibly on lost authority. It MUST NOT preserve detached privileged authority.
- **S10:** GIVEN an operation initiated by an authorized user, WHEN a later refresh occurs, THEN its status can update using current authority.
- **S10b:** GIVEN logout, expiry, disposal or revocation, WHEN a refresh arrives, THEN no stale authenticated dispatch occurs and no mutation is replayed.

### R11 — Unambiguous request identity
Different field tuples MUST produce different canonical input bytes; same-key changed input MUST conflict rather than replay a different request.
- **S11:** GIVEN `Alpha\nBeta`/`Gamma` versus `Alpha`/`Beta\nGamma`, WHEN submitted under the same key, THEN the second request conflicts; an identical retry returns the retained result.

### R12 — Reachable fleet selection
Authorized inventory selection SHALL support bounded search/paging beyond the first page without a full-fleet download.
- **S12:** GIVEN more than 100 customers, 50 deployments/connections or 20 instances, WHEN an authorized later target is searched/selected, THEN it is reachable and retains its correct identity across refresh.

### R13 — Enforced release evidence
Required checks MUST be discoverable, nonempty, non-skipped where dependencies are mandatory, and retained against the exact source/contracts/images under review.
- **S13:** GIVEN a change affecting persistence or the UI, WHEN required CI completes, THEN the corresponding existing suite actually ran; missing dependency configuration cannot produce a green mandatory result.
- **S13b:** GIVEN untrusted contribution input, WHEN checks run, THEN no privileged deployment credentials, write token or host authority are exposed to it.

### R14 — Truthful API and navigation contracts
Documented responses, generated contracts and navigation affordances SHALL match runtime behavior, including unavailable authorization, concurrency, replay, caching and pagination.
- **S14:** GIVEN an unavailable authorization service, WHEN an authenticated protected request is evaluated, THEN it returns the documented unavailable problem and offers no mutation link.
- **S14b:** GIVEN an unapproved origin, verb, relation or stale target in a link, WHEN the UI attempts dispatch, THEN dispatch is refused; a protected response is not reusable through a shared cache.
- **S14c:** GIVEN blocked or unproven deployment compatibility, WHEN preview, approval or operation affordances are read, THEN blocked compatibility contributes to the actual approval invariant and provision/redeploy mutation links are unavailable. A direct authorized command still fails closed; wrong-owner probes retain existing non-disclosing results. Restart and read-only reconciliation keep their independent eligibility checks.

### R15 — Actionable forms
Forms SHALL show bounded field-specific errors and one accessible summary, retain safe user input after rejection, and warn before discarding unsaved work.
- **S15:** GIVEN nested validation errors and a dirty form, WHEN submission fails or navigation is requested, THEN relevant fields are identified and unsaved edits are not silently lost.
- **S15b:** GIVEN a redacted secret input or successful save, WHEN revisited/refreshed, THEN no secret is redisplayed and no false dirty warning remains.

### R16 — Predictable page lifecycle
Safe filters and paging MAY be restored from a validated URL; secrets and mutation payloads MUST NOT enter it. Superseded loads MUST NOT replace newer state.
- **S16:** GIVEN rapid filter changes, navigation and an invalid query value, WHEN responses complete out of order, THEN only the newest applicable result is displayed and loading always terminates.

### R17 — Current long-lived authority
Long-lived sessions SHALL revalidate operator authority within the existing configured interval and before privileged actions; reconnect MUST NOT replay actions.
- **S17:** GIVEN revoked operator membership in an open session, WHEN revalidation or a command occurs, THEN access is removed within the configured contract; the API remains authoritative even before the UI refreshes.
- **S17b:** GIVEN the approved authenticated-browser proof lane, WHEN the six main routes are exercised through real login, THEN no bearer/refresh/provider secret appears in browser-visible artifacts and reconnect performs no duplicate write.

### R18 — Day 0 configuration
Operators SHALL prepare a current portable configuration with explicit deployed, prepared, administrator-verified and launched states; preparation is not evidence of activation.
- **S18:** GIVEN a valid initial configuration, WHEN prepared and reviewed, THEN its hash/revision and required verification steps are visible; launch remains unavailable until authority and readiness conditions hold.

### R19 — Reviewed Day 2 change
Configuration changes MUST use preview, revision checking, field ownership, local administrator consent where required, durable receipts and a defined rollback/failure outcome.
- **S19:** GIVEN an approved preview, WHEN applied at its expected revision, THEN only authorized owned fields change and the receipt identifies the result.
- **S19b:** GIVEN a local edit, expired consent or conflicting revision, WHEN apply is retried, THEN it conflicts or re-previews; no remote-owned field is silently overwritten.

### R20 — Scoped setup handoff
Setup assistance SHALL use short-lived, audience- and instance-bound delegation, not forwarding the operator's private login or treating it as Event administrator authority.
- **S20:** GIVEN approved setup access, WHEN handed off, THEN the delegate can perform only its consented setup actions; expiry, reuse or another instance is rejected.

### R21 — Reviewed identity-provider provisioning
Identity-provider changes SHALL follow inspect → plan → approve → apply → reconcile with bounded receipts and least-privileged job-scoped authority.
- **S21:** GIVEN an existing externally owned realm/client, WHEN inspected and planned, THEN changes are visible and unrelated resources are preserved.
- **S21b:** GIVEN drift or uncertain remote acceptance, WHEN resumed, THEN reconciliation precedes another apply; no realm deletion/reimport or administrator token reaches the browser.

### R22 — Coordinated credential rotation
Rotation/revocation MUST coordinate both parties using durable intent, bounded overlap, confirmation and recovery from every ambiguous step.
- **S22:** GIVEN a live directional credential, WHEN rotation completes, THEN the new authority works and old authority is revoked according to the approved overlap contract.
- **S22b:** GIVEN a crash after remote acceptance, WHEN resumed, THEN the result is reconciled without unilateral invalidation or plaintext recovery disclosure.

### R23 — Managed Event backup
Managed backup SHALL inventory primary data, erasure/identity authority, keys/secrets and media, with explicit exclusions, retention, ownership and restore compatibility.
- **S23:** GIVEN an enrolled instance, WHEN backup is approved, THEN the resulting protected manifest identifies actual artifacts and consistency boundaries, not only a primary database dump.
- **S23b:** GIVEN a missing companion authority or denied owner, WHEN completion is assessed, THEN no complete/usable backup is claimed and unauthorized users cannot access artifacts.

### R24 — Controlled fleet upgrade
Upgrade SHALL require a compatible lineage, approved immutable target, completed preflight and backup policy, bounded execution, postflight, and durable evidence.
- **S24:** GIVEN a supported canary target, WHEN upgraded, THEN the exact target and migration/health outcomes are recorded before proceeding to another target.
- **S24b:** GIVEN unsupported lineage or an uncertain/destructive migration result, WHEN requested/resumed, THEN automatic rollout/rollback is blocked; evidence-led forward recovery is offered instead.

### R25 — Deliberate capability coverage
The UI SHALL expose only supported combinations of identity, hosting, storage and authority topology, with bounded richer health and an explicit explanation for unsupported modes.
- **S25:** GIVEN Local/ATProto identity, split/standalone hosting and a supported authority topology, WHEN compatibility is evaluated, THEN the result accurately identifies supported operations; unimplemented managed Keycloak combinations are rejected early rather than advertised.

### R26 — Safe operational insight
Operators SHALL receive a bounded correlation reference, actionable read-only diagnostics and measured alert/performance evidence without secret or unbounded-identity telemetry.
- **S26:** GIVEN a failed workflow, WHEN investigated, THEN the reference joins permitted request/operation/publication evidence and diagnostics cannot mutate the installation.
- **S26b:** GIVEN secret canaries, malicious diagnostic input or a failed collector, WHEN emitted/processed, THEN sensitive values and unbounded labels are absent and application availability remains bounded.

### R27 — Accessible, honest locale support
The private interface SHALL retain its visual identity and support its declared language/direction policy, keyboard navigation, responsive layouts and nonduplicated status announcements.
- **S27:** GIVEN the six main routes at 375/768/1280 widths, reduced motion, forced colors and mixed-direction data, WHEN operated through supported inputs, THEN actions, errors and focus remain usable without lost content.
- **S27b:** GIVEN the initial English-only translated-content scope, WHEN an unsupported UI culture is requested, THEN a documented fallback is used; dates/numbers remain explicit and mixed-direction identifiers remain safe. Do not advertise unimplemented translations.

## 4. Non-Negotiable Constraints

1. Preserve the private/public boundary and provenance. Public Event cannot reference private CP. A pinned OpenAPI/generated-client or approved public wire package is the boundary; **not** an `Explore.Application` project reference.
2. Keep private MVC → MediatR → manual validators → focused ports/repositories. No generic CRUD base controller, service locator, reflection dispatcher, second mediator or direct EF use from handlers/UI.
3. Keep Keycloak/Cerbos/Svix/Coolify and the dedicated migrator. Keep canonical durable Svix publication as the sole outbound publication path. Registration callbacks are not an alternate webhook publisher.
4. Private auth is not Event administrator auth. New delegation uses explicit capabilities, audience/instance/owner binding, expiry, consent and audit. No widening existing registration keys into universal administration.
5. HAL is UI mutation authority. Request and HAL decisions share the closed catalog; wrong-owner/not-found behavior remains non-disclosing. No UI role guessing or hardcoded fallback mutation URLs.
6. Keep opaque protected BFF sessions, server-only tokens, callback origin/return URL validation, antiforgery, no-cookie/no-redirect privileged transports, and protected key/session/credential stores.
7. Domain invariants, transitions, leases, cancellation, redaction and error handling survive reuse/moves. Terminal results and immutable snapshots are not mutated in place.
8. Generated clients/migrations/OpenAPI are generated through their owner tool, reviewed and committed with their owner change. Never hand-edit them to pass a test.
9. Development breaking changes are welcome; aliases, dual parsers and old request support are not. Disposable reset is resource-bound and opt-in; retained data, keys and external realms are not disposable by assumption.
10. Exact scope staging only. Do not absorb unrelated dirty work, reset trees, reformat the repo, remove `.omo/`, start shared AppHosts, or attach existing volumes. Local runtime verification is not part of planning or ordinary phase gates.

## 5. Architecture And Design Decisions

### D01 — Refuse unsupported effects before publishing a supported transport
- **Decision:** P01 adds the smallest shared Application compatibility refusal, initially with no supported release. Use it in preview/approval, existing `EnsureProvisionable` admission and worker paths, and separate redeploy admission/execution/HAL paths. P05 generates a management client from the pinned Event OpenAPI only when replacing the real tenant consumer; retain handwritten ownership, redaction and result mapping behind the existing port.
- **Why:** Today's handwritten body drift already causes a concrete rejection. A version string such as `1.0` alone does not identify body/schema semantics.
- **Alternatives:** referencing `Explore.Application` is easy but violates layering and couples deployment; copying its DTO/codec repeatedly recreates drift; a new universal contracts framework is unnecessary. Use an approved public wire package only for DTOs already intentionally published there.
- **Consequences:** a current-source observation receipt is documentation, not a deploy authorization. Unknown schema, image digest or lineage stays explicitly unknown and rejected. Future support requires all actual source/schema/generator/image/lineage evidence and effective runtime prerequisites. No unused generated client, runtime registry, bypass switch, automatic reset or backward adapter in P01. Preserve import receipts and all durable worker safeguards.
- **Files/layers:** P01 exact Application/test/version-document paths are in tasks. `DeploymentPreviewDocument.HasBlockedSteps` must account for blocked compatibility; `GetManagedEventInstanceQueryHandler` must hide unsupported redeploy alongside command/worker refusal. P05 owns generated transport/project configuration and consumer changes together.

### D02 — Compile role-scoped effective deployment configuration
- **Decision:** Keep `EventStackManifestBuilder` as the compiler but factor only genuinely distinct reviewed jobs: runtime bootstrap, database roles, authority topology, provider settings and ingress. Model validated choices in existing specification/preview types.
- **Why:** The same effective settings must drive preview, deployment, observation and backup inventory.
- **Alternatives:** patching string keys at every consumer multiplies drift; copying Event's full bootstrap runtime creates competing authority. Reuse its documented contracts and fixtures instead.
- **Consequences:** explicit `SecretProvider`; current provider/connection/role names from the pinned source, not this document's guesses; migration/API/UI least privilege; topology includes durable shared erasure authority. Never copy DB secrets into UI environment. Managed Event authority belongs to the managed instance's recovery inventory (P03/P21), **not** `deploy/backup/control-plane-recovery-set.json` or CP's mandatory topology/dependency pins. CP and managed Event have distinct recovery domains per `docs/ARCHITECTURE.md`.
- **Files/layers:** deployment Domain/specification and Application preview, Infrastructure manifest/options/resolver, release/manifest tests, deploy/runbooks.

### D03 — Management is a separate machine boundary
- **Decision:** model canonical public UI origin and approved management origin separately. Allow only validated HTTPS endpoints or explicitly isolated development endpoints, with DNS/private-network policy, bounded redirects disabled and origin binding at registration.
- **Why:** Event's browser BFF correctly strips management keys. Fix topology, not that protection.
- **Alternatives:** forwarding privileged headers through the browser or inferring an arbitrary API host both create confused-deputy/SSRF risks.
- **Consequences:** directional secrets use Event's actual protected registration bundle and durable intents; challenge-only variables have explicit installation/removal ownership. Secret references remain opaque.
- **Files/layers:** registration/deployment contracts, endpoint validation, manifest, Event adapter, domain/HTTP tests, security docs.

### D04 — Reuse durable operations, not a second scheduler
- **Decision:** extend existing operation kinds/steps and add feature-specific immutable approved plans/receipts where necessary. Application owns workflows; Infrastructure only performs provider actions; Persistence owns entities/query semantics.
- **Why:** existing lease/retry/desired-state fencing already solves restart safety.
- **Alternatives:** enqueueing arbitrary provider commands or adding Quartz solely for parity loses invariant ownership and increases operational surface.
- **Consequences:** new workflow state is revisioned, owner-scoped, hash-bound and bounded. An accepted-but-timed-out mutation becomes unknown/pending reconciliation, never blind retry. New persisted state gets explicit EF configuration/generated migrations only when required.
- **Files/layers:** existing `ProvisioningOperation`, feature-specific Application handlers/contracts, repositories/configurations, Infrastructure adapters, worker and invariant tests.

### D05 — Server UI keeps private authority and house components
- **Decision:** adapt Event's fresh inbound JS callback pattern for read-only polling, not its browser transport. Revalidate session authority, retain cancellation/disposal, and render bounded structured errors. Search/page selectors and safe URL codecs live in handwritten UI services.
- **Why:** renderer dispatch is not authentication; component tests cannot establish browser secret absence.
- **Alternatives:** extending the lifetime of captured circuit authority or storing bearer tokens in JS solves symptoms by weakening isolation. A frontend transplant is unnecessary.
- **Consequences:** one active refresh, cancellation/generation fencing, finally-cleared busy state, no replay, `NavigationLock` where dirty input exists, field error path mapping and one live announcer. Retain MudBlazor wrappers and CSS isolation.
- **Files/layers:** host authentication, client pages/components/contracts, Fleet adapter, JS module, Blazor/import-characterization tests.

### D06 — Event owns configuration and administration semantics
- **Decision:** use `ConfigurationManifestV1Alpha2`/published portability contracts, reviewed import sessions and ownership planning. Add public managed capability endpoints only where missing, in Event's existing feature/controller patterns. Private CP holds an approved plan and opaque receipt, not a reimplementation of Event validation or an administrator's session.
- **Why:** local and managed administrators must share one semantic authority and respect field ownership/consent.
- **Alternatives:** importing internal classes or writing config files behind Event's back bypasses authorization and creates split-brain settings; embedding Configurator duplicates an independently shipped product.
- **Consequences:** public counterpart commits are prerequisites to private generated consumption. SetupLive, provider provisioning, rotation, backup and upgrade get separate least-privileged delegations/operations, not one universal “execute” endpoint.
- **Files/layers:** public ConfigurationManifest/Management/ManagedProviderProvisioning/SetupLive owners; private feature-specific ports/handlers/API/UI; policies and receipts.

### D07 — Evidence is a product contract, not green prose
- **Decision:** minimum CP CI uses locked restore, serialized Release build, all nine current suites, non-skipped PostgreSQL/provider lanes, Cerbos checks, deterministic contract generation, security/license checks and retained source/image/contract receipts. Reuse `docs/TESTING.md`, Operations.Tests, `build/Contracts.proj` and `tools/Event.ControlPlane.Boundary`; do not restore deleted shell runners.
- **Why:** scripts and architectural string assertions are not enforcement or recovery proof.
- **Alternatives:** copying all public release-engine/multi-forge machinery is disproportionate; declaring success from a fresh provider fixture is false assurance.
- **Consequences:** untrusted PR jobs have no live secrets. Protected release proof requires the explicit exception recorded in metadata. Actual repository settings are verified with permission, not assumed from files. Existing locked restore paths are retained.
- **Files/layers:** minimal CI orchestration around native test/MSBuild/tool owners, dependency props, exact existing suites, Operations recovery contracts and evidence/runbooks. Operational archive validation does not belong in Application simply to obtain a unit-test project.

### D08 — Maintain versions and private design without parity churn
- **Decision:** update only dependencies needed by these slices, in independently reviewable groups; retain the current private theme as authority. Initial UI translation scope is explicit English with culture-aware formatting and direction-safe identifiers; add no unrequested translation catalogue.
- **Why:** newer public versions are useful comparison data, not a security advisory or a mandate to import every package.
- **Alternatives:** native-CQRS migration, WASM/InteractiveAuto conversion, public theme adoption and a multi-provider database matrix provide no required benefit here.
- **Consequences:** compare ASP.NET/EF `10.0.8`→selected supported patch, Asp.Versioning `8.1`→reviewed `10.x`, FluentValidation `11`→reviewed `12`, MudBlazor `9.4`→reviewed `9.x`, Npgsql EF, bUnit and TUnit. Validate major behavior changes; no blanket suppression import.
- **Files/layers:** central versions/locks, CI warning ratchet, theme/resources, supported culture options and component tests.

### D09 — Concrete public capability design, not assumed existing endpoints
- **Decision:** one Event-administrator-approved delegation binds the CP installation identity, Event instance, owner, explicit action set, resource/field ownership scope, expiry and revocation revision. Registration credentials authenticate the machine relationship only; they cannot mint or widen this delegation. The Event administrator approves it through Event's own authenticated administrator path, with a hash-bound review. Private OAuth/cookies never substitute for this approval. Reuse existing enrollment/consent storage where it represents these semantics; otherwise add an explicit domain grant/configuration and generated migration, with its exact generated filename recorded before staging.
- **Why:** existing public controllers cover portions of the requested features but are not proof that CP has authorized machine access to them. “Generate a client” cannot solve missing consent.
- **Alternatives:** forwarding administrator sessions, expanding `X-Control-Plane-Key`, or implementing a generic remote command executor all violate least privilege. Duplicating existing import/schedule/SetupLive validators is also rejected.
- **Consequences:** expose feature-specific native-CQRS commands/queries behind the existing management authentication plus the new delegated action check. Proposed route families below are new only when no equivalent current operation exists; retain existing routes for complete existing semantics, without legacy aliases. Mutations require expected revision/idempotency and return operation/receipt identity; reads return owner-scoped bounded state. Delegation token material is server-only except an explicitly single-use, narrow browser handoff artifact.

| Public owner / selected contract | Authority and state | Exact reuse boundary |
|---|---|---|
| P17 management configuration preview/apply/receipt, under `api/management/configuration` | action-specific delegation; plan hash, expected configuration revision, ownership/consent receipt and scheduled apply identity | existing instance/tenant import sessions, `ConfigurationManagedOwnershipPlanner`, managed schedules and rollback eligibility; do not create another import engine |
| P18 setup delegation/handoff, under `api/management/setup-handoffs` | administrator-approved setup action scope; instance/audience/nonce/expiry and one-time exchange; explicit revoke | existing `SetupTargetEnrollmentsController` and SetupLive adapters; Configurator remains separate |
| P19 identity-provider inspect/plan/apply/receipt, under `api/management/identity-provider-plans` | approved resource diff/hash, external ownership, job-scoped provisioning authority, expected revision | `ManagedProviderProvisioningController`/feature; preserve existing ensure semantics, add reviewed planning rather than remotely reimporting realms |
| P20 directional rotation intent/confirm/revoke/receipt, under `api/management/credential-rotations` | dedicated rotate delegation, possession proof, old/new credential versions, bounded overlap and durable confirmation | existing ControlPlane registration/credential authority; recovery authority cannot be the unconfirmed new credential alone |
| P21 backup request/status/artifact-manifest, under `api/management/backups` | dedicated backup delegation, consistency point, artifact ACL/expiry, protected references and complete inventory | Event-owned backup/authority contracts; privileged capture adapter stays server-side and artifact bytes do not pass through ordinary UI responses |
| P22 upgrade pre/postflight and execution receipt | existing approved management pre/postflight plus private Coolify operation authority, immutable target and compatible lineage | existing `ManagementController`; no new public generic “run image” operation |

- **Files/layers:** these are backlog design boundaries, not exact executable public packets. Before P17–P21 activation, inventory existing owners plus DI/policy/storage/generated/docs/tests in a separate reviewed public plan. Generate actual change-fragment identities at that time; do not reserve fictitious ULIDs in this triad. Follow Event's native CQRS/scope/release rules and publish each contract before generating its private consumer. Public integration tests belong in `tests/Event.API.IntegrationTests/`.

### D10 — Adversarial Decisions Recorded By CTO Review

| Challenge | Decision / reason |
|---|---|
| Can a red compatibility badge still be approved? | Yes in current source: fix the shared `HasBlockedSteps` invariant and test revision approval, not only preview text. |
| Can an old queue item or dedicated child bypass new admission? | Reuse `EnsureProvisionable` inside existing processor context checks; test pre-existing approved receipts as well as new requests. |
| Does redeploy reach the same fence? | No: add the shared decision at its separate scheduler, worker and HAL query seams; keep owner checks first. |
| What is safely deployable today? | No proven tuple. Refuse the current unverified combinations, state the service impact explicitly and re-enable only with P02–P07/P23 evidence. |
| Must safety refusal abandon an accepted-but-timed-out effect? | No. Preserve lease/cancellation semantics and allow read-only reconciliation; never issue the mutation again to discover its outcome. |
| Does integrity or a source SHA establish recoverability/support? | Neither. Keep separate artifact-integrity, restored-state and deployment-support claims with evidence owners. |
| Why not fix every feature in one workstream? | Twenty-four independent outcomes cannot be one executable packet. Preserve commitments in backlog and activate bounded slices; no public framework transplant. |

## 6. Active Phase And Retained Programme Roadmap

**Only P01 is active.** Its exact path manifest, acceptance and literal commit packet are in tasks. P02–P24 below preserve the original outcomes; their activation/readiness contracts live in the [backlog](../../backlog/event-reference-alignment-follow-ups.md), not unchecked executable phases here. Dependencies describe required capability evidence, not a mandatory twenty-four-step serial chain. Independent fingerprint, UI and CI fixes can be separately activated. No backlog row authorizes editing a public repository or resolves its future generated filenames.

**Verification convention:** after locked restore, `B` means `dotnet build Event.ControlPlane.slnx --configuration Release --no-restore -m:1`. `T(project)` denotes a proposed relevant offline project selection, not an executable future packet. P01 tasks give the exact Red and Green commands, with Red subject to the explicit policy exception. Use `/tmp/opencode` for temporary work. Native generated/provider/recovery checks remain in their existing owners and run only under approved verification policy.

| Phase | Architectural goal and dependencies | Relevant files/layers (E/N) | Exit criteria and phase-end lane | Commit outcome; failure handling |
|---|---|---|---|---|
| **P01 Unsupported-deployment refusal — ACTIVE** | First; refuse unproven provisioning/redeploy before admission and dispatch | E preview contracts/builder, shared access, redeploy handler/processor/HAL query and tests/version docs; N compatibility policy/invariant tests/observation receipt | S06 refusal, S06c/S14c: preview blocks approval; direct/dedicated/stale-queue/redeploy paths cannot mutate. Observed Red then B + selected T(Application.UnitTests), approval-gated | One `fix(compatibility)!` outcome; no supported release claimed, no reset or unused generated transport. |
| **P02 Runtime bootstrap and database roles** | P01; compile current effective role-scoped settings | E manifest/options/preview; E infrastructure manifest tests; N bootstrap contract fixtures | S01: current explicit secret/provider/DB role config; no UI DB credentials. B + T(Infrastructure.IntegrationTests), offline selection | Make supported Event deployments boot with least privilege; invalid preview never reaches Coolify. |
| **P03 Durable authority topology** | P02; correct erasure authority and secret references | E manifest/topology validation/retained-authority tests; managed-instance inventory, never the CP recovery-set contract | S02: selected topology has correct persistence/sharing and explicit provider authority. B + relevant offline Application/Infrastructure selection chosen on activation | Preserve actual erasure authority across restart; reject incomplete topology rather than fallback. |
| **P04 Approved ingress and registration** | P01–P03; separate machine ingress and full directional bundle | E registration handler/endpoint/secret store/manifest; N registration boundary tests | S03/S04: proper endpoint and secret directions, challenge ownership, uncertainty reconciliation, no browser privileged header. B + T(API.IntegrationTests), in-process selection | Complete directional registration through the approved ingress; retain failed intents, never silently re-enrol. |
| **P05 Tenant provisioning contract** | P04 plus published current schema; replace invitation body with current identity and directory binding | E Event adapter, tenant request/validators/UI and tests; N pinned management schema/generator/client integrated with its actual consumer | S05: external/local mutually exclusive; exact public canonical hash and conflict semantics; bounded secret-free response. B + T(Infrastructure.IntegrationTests), offline selection | Create tenants using current Event identity contracts; no old-body compatibility path or unused generated client. |
| **P06 Observable convergence** | P02–P04; domains and phase-owned configuration | E Coolify observation/domain state/preview/reconciler; N observation tests | S08: true match reachable, unknown separate, challenge configuration not reintroduced. B + T(Application.UnitTests) | Report matching, drifted and unobservable deployments accurately; unknown never auto-heals by destructive action. |
| **P07 Effective storage, mail and origins** | P02/P03/P06; selected provider contract and least privilege | E manifest/options/preview/configuration UI; N provider fixture tests | S09: local/S3/mail/origin settings effective and validated; unsupported choice rejected. B + T(Infrastructure.IntegrationTests), offline selection | Make previewed providers effective at runtime; keep failed selections unapplied. |
| **P08 Canonical customer fingerprints** | Independently activatable; replace delimiter encoding in every customer writer | E customer/partner handlers/validators; N canonical fingerprint helper and tests | S11: adversarial newline tuples conflict, identical retries replay; expired development records handled explicitly. B + T(Application.UnitTests) | Prevent different customer requests sharing a replay fingerprint; old development receipts expire/reset explicitly, not via dual hashes. |
| **P09 Circuit polling and authority** | Independently activatable; fresh activity refresh and session authority | E circuit handler/accessor/token handler/deployments page; N JS polling module and focused tests | S10/S17: authority not captured across callbacks, single refresh, bounded revoke latency, disposal and no replay. B + T(Blazor.IntegrationTests) | Keep status refresh authenticated without retaining detached authority; stop refresh on lost authority. |
| **P10 Fleet selectors and lifecycle** | P09; search/paging/URL/load state | E overview/deployments/other selector pages and services; N bounded URL/search helper tests | S12/S16: later targets reachable, latest load wins, busy clears, URL contains only allowlisted safe state. B + T(Migration.CharacterizationTests) | Reach every authorized inventory target without full-fleet downloads; clear stale selection on ownership loss. |
| **P11 Forms and HAL client behavior** | P05/P09/P10; preserve errors, dirty state, complete relation coverage | E adapter/result/error contracts/pages/house components; N form/HAL behavior tests | S14/S15: structured nested errors, summary/focus, navigation warning, every mutation relation validated and dispatched once. B + T(Blazor.IntegrationTests) | Show actionable form errors and prevent silent edit loss; keep failed edits safe and never expose secret values. |
| **P12 HTTP/OpenAPI posture** | P01/P05/P08/P11; inventory runtime and metadata once | E OpenAPI/results/authorization/controllers/contracts; N route posture inventory and handwritten boundary tests | S14: unavailable-auth 503, owner/revision/replay/privacy/limits/cache/paging and generated drift parity. B + T(API.IntegrationTests), in-process selection | Make documented private contracts match runtime decisions; block inconsistent generated output. |
| **P13 Mandatory CI and version maintenance** | Independently activatable; enforce current native checks and targeted upgrades | E `docs/TESTING.md`, Operations.Tests, `build/Contracts.proj`, boundary tool, central props/locks/solution; N minimal CI | S13: all nine suites owned, missing PostgreSQL cannot pass, immutable actions and no PR secrets; no empty/skipped required lane. B + relevant offline selection | Enforce reproducible private checks; separate CI and necessary dependency upgrades, no replacement shell framework. |
| **P14 Honest CP recovery capability** | Current CP recovery contract plus approved isolated runtime lane; distinct from managed Event authority | E Operations.Tests recovery validator/tests and CP backup/runbooks; N supplied-byte restored-state proof in the operational test owner | S07: integrity and semantic compatibility separate; success only from supplied bytes and restored canaries. B + T(Operations.Tests), offline integrity selection only | Complete honest restored-state proof without moving operational archive parsing into Application; runtime execution remains approval-blocked. |
| **P15 Operational insight and diagnostics** | P06/P13/P14; bounded correlation/export privacy, doctor and performance baseline | E telemetry/service defaults/maintenance/UI errors; N doctor checks, operational assets and tests | S26: reference joins durable evidence without cardinality leaks; read-only diagnostics bounded; executable alert/load definitions. B + T(Infrastructure.IntegrationTests), offline selection | Diagnose failures without exposing credentials; separate telemetry and doctor commits, collector failure cannot take down requests. |
| **P16 Day 0 portable configuration** | P01/P07/P12/P13; current manifest preparation and readiness states | N private configuration feature/port/controller/page and contract tests; E deployment state; public published wire schema | S18: deployed/prepared/admin-verified/launched distinct, hash/revision visible, no false launch. B + T(Application.UnitTests) | Prepare portable instance configuration without pretending it is activated; retain draft on rejection. |
| **P17 Reviewed Day 2 changes** | P16; Event-owned import and field ownership via scoped capability | N coordinated public managed import adapter if absent; N private preview/apply/receipt feature; E operation engine/policy | S19: consent/revision/ownership conflicts and ambiguous acceptance handled; rollback eligibility explicit. B + T(Application.UnitTests) | Apply only reviewed owned configuration changes; never overwrite local changes or blind-retry uncertain writes. |
| **P18 Scoped SetupLive handoff** | P16/P17; narrow delegated setup access | N public capability exchange if absent; N private setup handoff feature and UI; E session security docs | S20: owner/audience/instance/expiry/reuse constraints; no private login forwarded; Configurator stays separate. B + T(API.IntegrationTests), in-process selection | Hand off setup with narrowly scoped temporary authority; expired grants require new consent. |
| **P19 Reviewed Keycloak provisioning** | P18; reuse public inspect/plan/apply/reconcile semantics | E public ManagedProviderProvisioning owner; N private identity-provider feature/ports/UI/receipt tests | S21: resource ownership and approved diff enforced, job-scoped credentials, reconciliation after timeout. B + T(Application.UnitTests) | Provision only reviewed identity resources; no realm reset or unrelated client modification. |
| **P20 Coordinated credential rotation** | P04/P17/P18; directional rotate/confirm/revoke protocol | N public scoped rotation adapter if absent; N private credential intent commands/receipts; E protected store/worker | S22: crash and lost-ack transitions tested first, bounded overlap and revocation, no unilateral invalidation. B + T(Application.UnitTests) | Rotate managed credentials without losing the management relationship; reconcile ambiguity before another change. |
| **P21 Managed Event backup** | P03/P14/P17/P18/P20; consistent artifact inventory and delegated capture | N public backup capability if absent; N private backup workflow/receipt/UI; E operations and retention docs | S23: primary/authority/identity/key/media inventory and exclusions, protected artifacts, no false completeness. B + T(Application.UnitTests) | Capture complete managed-instance recovery sets; incomplete capture cannot be labelled restorable. |
| **P22 Controlled fleet upgrades** | P01/P06/P13/P20/P21 and applicable P23 support evidence | E upgrade pre/postflight contracts and durable operation primitives; N reviewed execution workflow/receipt/UI, not an assumed existing upgrade executor | S06/S24: lineage/digest fences and uncertain migration failure path; no unsupported automatic rollback. B + T(Application.UnitTests) | Upgrade supported canary instances with evidence-led recovery; halt rollout on failed postflight. |
| **P23 Explicit supported capability matrix** | Refusal baseline is active P01; positive support review precedes each capability's first dispatch, not the end of P22 | E specifications/preview/health contracts/UI; bounded verified combinations, no generic capability framework | S25: identity/hosting/storage/authority combinations explicit; unsupported managed Keycloak rejected early. B + relevant offline selection | Re-enable only operations backed by compiler/registration/convergence/lineage evidence; unknown disables action. |
| **P24 Accessible private UX and release completion** | P09–P23; declared culture scope, private theme consolidation and trustworthy readiness presentation | E MudTheme/isolated styles/six routes/culture config; N accessibility/component contracts and release readiness view; durable ADR/journal | S17/S27: no duplicate announcers, locale/RTL fallback honest, six routes usable; release readiness remains blocked without required proof. B + T(Migration.CharacterizationTests) | Keep the fleet console accessible and report release readiness honestly; replacement evidence precedes CSS deletion. |

Test project names use the `Event.ControlPlane.` prefix. Only P01 has a current exact execution packet. Backlog activation must recheck the current native test owners and enumerate exact paths/commands; provider-backed portions never run implicitly in an offline selection. Additional policy/generated checks are CI capabilities, not repeated ad hoc phase gates.

## 7. Testing Strategy

- **Ring 1, observed Red invariants:** first specify the Worst Break below against current behavior. Tests must compile and fail at runtime for the intended safety breach before Green; compiler errors, zero discovery and skips are not Red. This needs the explicit narrow policy exception in Section 0. An authored-but-unrun test remains unverified. Follow-ups apply the same principle to identity/ownership, fingerprints, rotation races and restore safety. Use fake time and observable outcomes, not repository-call mirrors.
- **Ring 2, phase gate:** one Release build plus at most one fastest relevant non-browser project test, once after phase implementation. Mixed projects receive an explicit offline selector that must select a nonzero count and exclude provider/AppHost startup. Target under fifteen seconds for the selected test slice; record a slower justified slice rather than claiming the whole solution build meets that budget. No intermediate full matrices.
- **Ring 3, CI capability:** all nine current suites at integration/release, PostgreSQL actual execution/non-skipped assertions, policy checks, deterministic native regeneration, HTTP security contracts and retained results. PostgreSQL only; no imported multi-provider matrix. Follow `docs/TESTING.md`: serialized solution build (`-m:1`) and `--max-parallel-test-modules 1` for the full test solution, or genuinely job-isolated provider resources. A filtered green P01 lane never excuses broken existing success-path/lease tests; inventory and adapt affected fixtures without deleting their invariant coverage.
- **Approval-blocked release proof:** the audit's authenticated real-login browser, supplied-backup restore, real provider/image/migration/drain/metrics isolation, privacy-canary and alert-firing evidence must have a separately approved execution policy. The implementation may create bounded testable harness code/CI definitions, but this plan does not authorize starting them. No green release claim until the conflict in Section 0 is resolved and matching evidence exists.
- **Avoid:** tests that merely inspect raw source/CSS prose, `Received(1)` mirrors of internals, arbitrary getter tests, framework cancellation tests, fake authentication presented as real-browser proof, hardcoded secrets, or tests that pass because all selected cases skipped.

### 7.1 The Worst Break — Stale Approval Mutates Retained Data

**Catastrophe:** a formerly approved provisioning or redeploy job starts a current re-baselined Event image against retained data or the wrong erasure authority. Data is lost or erased data becomes visible again while the console reports an approved deployment. A preview-only warning, a schema hash without image/runtime evidence, or a fence only at enqueue does not prevent this.

**Independently specified invariant:** before any new provider mutation, the current support decision must permit that operation. With today's unproven tuple it must refuse. Start tests from a persisted approved revision/queued operation created before the new guard, not only a newly rejected form. Exercise direct provisioning, dedicated onboarding/child processing and redeploy, including wrong-owner, stale-approval, arbitrary-version and unknown-evidence cases. Assert the actual refusal/terminal precondition state and bounded audit outcome, unchanged retained bindings/data, and no provider mutation at the external boundary. Do not demand incidental repository call counts.

**Uncertainty boundary:** if the previous attempt might already have been accepted, preserve its evidence and allow only the existing read-only reconciliation path; refusal cannot cancel reality or authorize a second mutation. Restart keeps its separate safety contract. Preview approval and HAL results must agree with command/worker refusal. No production test bypass, fake supported registry row, or weakening of lease/cancellation/ownership checks to make historical fixtures green.

**Gate:** retain named runtime Red failures and subsequent nonempty, non-skipped Green results against the same assertions. No production implementation begins until Red policy is resolved and that evidence exists. P01's passing outcome is safe refusal, not deployment, upgrade or restore certification.

## 8. Documentation, Configuration, And Operations Impact

Update the owning docs with each behavior: `docs/API.md`, `ARCHITECTURE.md`, `SECURITY.md`, `MIGRATION.md`, `VERSION_COMPATIBILITY.md`, `PRODUCTION_OPERATIONS.md`, `MANDATORY_STACK_OPERATIONS.md`, `SECRET_ROTATION.md`, `PUBLIC_PRIVATE_BOUNDARY.md`, `DESIGN.md`, root README/AGENTS where stage descriptions are stale. Keep historical import hashes; add a separate current upstream observation/compatibility receipt. The obsolete generated-client path in the README is corrected, not silently relabelled as original provenance.

Configuration impact includes role-scoped database/secret selection, separate public and management origins, current erasure topology and volumes, current storage/mail keys, registration secret bundle references, lifecycle-owned temporary values, delegation settings, culture allowlist and protected backup locations. Exact upstream key names are copied from the pinned schema/source fixtures, never guessed from framework defaults.

Deployment impact includes Coolify manifest/observation, five-image topology, migration-before-API/BFF ordering, protected stores, backup contract, OTLP/internal `9090`, minimal CI and release evidence. Public counterpart changes must update Event's public/internal documentation registries and retain independent self-hosting. Local CP release docs cannot assert that those public contracts already shipped.

### 8.1 Release, Changelog, And Phase Commit Strategy

This private repo has no inspected public release scope registry/change-fragment engine. Do not invent one or claim `ReleaseInputPolicy` runs here. Use concrete private scopes and Conventional Commits. P01's packet in tasks has literal path-limited inspection/stage/commit commands and complete metadata. Breaking changes use `!` and a `BREAKING CHANGE:` trailer plus owning documentation. Internal work uses `Changelog: skip` with a reason. Future public packets follow the public registry/change-fragment policy only after their own activation review.

P13 CI/dependency work and P15 telemetry/doctor work must each split into separate atomic outcomes when activated. Future generated EF/lock paths must be enumerated then, not guessed now. `git commit --only` limits paths, not ownership of mixed hunks: stop until every staged file is task-owned or safely reconciled. No current user hunk is silently captured and no commit is executed during this review.

## 9. Islamic Value-Sensitive Design & Moral Boundaries

Review [the report](../../../islamic-value-sensitive-design/workstreams/i-vsd-event-reference-alignment.md), input `ERA-2026-10-16-r1`. Its historical `current`/`plan-aligned` metadata does **not** apply to r2: this triad records `stale`/`refresh-required`. Preserve the report's substantive findings; refresh its scope/task mapping before implementation. All findings remain open. No scholarly/legal/product certification is claimed.

| IDs | Provider-controlled concern / status | Scenario and task mapping | Disposition |
|---|---|---|---|
| IVSD-F001 → IVSD-M001 | Entrusted data/authority loss; open | Active S06c/P01.1–P01.3; backlog S02/S07/S23/S24 at P03/P14/P21/P22 | Refusal mitigates exposure; does not complete durability/recovery |
| IVSD-F002 → IVSD-M002 | Unauthorized administration/secret exposure; open | Active wrong-owner refusal P01.1; backlog S03–S05/S13b/S17/S20–S22 at P04/P05/P09/P13/P18–P20 | Keep least authority; full consent/credential work deferred explicitly |
| IVSD-F003 → IVSD-M003 | False recovery/convergence/compliance assurances; open | Active S14c/P01.1–P01.3; backlog S07/S08/S13/S18/S25/S26 at P06/P13/P14/P16/P23/P15 | Safe refusal is not successful deployment or restore |
| IVSD-F004 → IVSD-M004 | Silent local ownership override/lock-in; open | Active retained-resource invariant S06c; backlog S06/S19/S21/S23 at P17/P19/P21/P22 | Refusal adds no destructive reset or authority expansion |
| IVSD-F005 → IVSD-M005 | Exclusion or inaccessible security-critical UI; open | Backlog S12/S15–S17/S27 at P10/P11/P24 | Required follow-up; current slice adds no new UI framework |
| IVSD-F006 → IVSD-M006 | Overcollection or indefinite sensitive artifacts; open | Active bounded refusal receipt P01.3; backlog S13b/S22/S23/S26 at P13/P15/P20/P21 | No secrets in active evidence; retention/export review remains required |

Payments, lending, religious rulings, ranking/moderation and AI decisions are not introduced by this workstream. Existing commercial facts are not redesigned. Changes in those domains require new review and qualified escalation; this report does not settle licensing or scholarly questions.

## 10. Security, Authorization, Privacy, And Abuse

Trust boundaries are browser↔private BFF, BFF↔private API, CP↔Coolify/Keycloak/Cerbos/Svix, and CP↔public Event. Keep per-owner repository queries, server-derived actor/tenant identity, opaque secrets and no body-supplied authority. Validate management origins and outbound targets against SSRF/DNS rebinding/redirect policies. Cross-owner object probes remain non-disclosing.

Every new write needs catalogued policy/HAL semantics, bounded input, rate/time limits, idempotency/revision fences, audited approval, cancellation and uncertainty handling. Every new delegation is capability-specific, short-lived, audience/instance/owner-bound and revocable; browser setup grants are not machine management keys. Provisioning admin credentials are job-scoped and never ordinary operation data. Secret rotation must not destroy the last working credential on an unconfirmed acknowledgement.

No secret in previews, problems, URLs, browser storage, support exports, telemetry labels, CI logs or unencrypted receipts. Protected artifacts have explicit access/retention/deletion ownership. External identities/local subjects and directory operators are validated at the Event authority boundary. Administrative rollback/reset requires a specific approved target, never a global prune.

## 11. Multi-Tenancy, Federation, Localization, Accessibility, Product

| Concern | Classification | Contract |
|---|---|---|
| Multi-tenancy/ownership | Applicable | owner-scoped reads and commands, tenant provisioning identity, field ownership and non-disclosure |
| Federation/ATProto | Applicable, bounded | expose supported identity/capability choices; no federation-engine rewrite or custody migration |
| Localization | Applicable | explicit English translated-content scope, documented culture fallback, explicit formatting and safe bidi isolation; no false multilingual promise |
| Accessibility | Applicable | `DESIGN.md`, WCAG 2.2 AA target, keyboard/focus/errors/status/responsive/preferences; approval-blocked real-browser proof remains visible |
| Self-hosting/portability | Applicable | public backend stays standalone; manifest/export/backup paths preserve local authority and consent |
| Ticketing/payments/AI/editor | Not Applicable | no domain feature transplant; no new moral/financial decision surface |
| Configurator | Applicable boundary | separate product; reuse public schemas/live backend contracts, not embedded tooling |

The six primary route targets are `/admin/instance`, `/admin/instance/customers`, `/admin/instance/fleet`, `/admin/instance/connections`, `/admin/instance/deployments` and `/admin/instance/webhooks`. Include the existing customer-detail route as a related navigation/dirty-form case and extend coverage to each newly introduced managed-capability page. Do not interpret “six” as permission to leave new controls untested.

## 12. Observability And Operations

Reuse existing request/operation/provider/Svix telemetry. Add bounded correlation references to failures and support views; identifiers belong in permitted trace/audit fields, not metric labels. Adapt Event's privacy-export tests to CP routes rather than copy its event-resource URL rules. Check the entire exporter output, not just logger annotations. Metrics must not contain customer IDs, URLs, tokens or exception text.

Operational assets cover backlog/lease age, ambiguous provider outcomes, failed cleanup, authority freshness, restore readiness, credential rotation age, outbox/publication lag and dependency health with bounded labels. Existing dashboard/alert catalogue is retained; add executable definitions and evidence fields. A benchmark/load baseline measures representative inventory/polling/authorization and queue fairness before proposing optimizations. No performance regression or secret leak is asserted without measured evidence.

The maintenance doctor is read-only, bounded by deadlines, returns redacted structured findings and cannot run recovery or mutate realms/volumes. Keep offline last-owner recovery as a separate explicitly privileged command.

## 13. Migration And Compatibility Plan

This workstream is development-only: replace invalid DTOs/settings/routes and regenerate dependents together. No dual schema readers, old payload adapter, obsolete environment fallback or long-lived compatibility version. Retire stale development idempotency/registration records explicitly by approved reset/expiry; do not hide fingerprint encoding changes behind a second hash.

**Active breaking behavior:** remove the unconditional `Compatible` conclusion for a bare Event version/mode and the implicit permission for unverified provision/redeploy. Old approvals/queued work cannot grandfather unsupported mutations. No legacy toggle, allow-unknown switch, dual validator or environment fallback is added. P01 changes no schema, deletes no resources and offers no reset endpoint. P02/P03 remove obsolete bootstrap/erasure keys; P05 removes the old invitation wire body; P08 replaces newline fingerprint encoding; P09 removes detached polling authority when each follow-up is activated.

Database changes are generated from Domain/EF model changes, reviewed for data loss, and applied only by the dedicated migrator with existing advisory lock/order. Add a populated rollback/refusal invariant when the change can destroy data; existing tests are preserved. An Event migration rebaseline is **not** a normal EF incremental upgrade. Default is rejection; a disposable reset needs a resource-bound receipt; a retained-data export/import is separately reviewed before use.

Deployment order: publish public counterpart schema/capability → pin receipt/client → compatible private migration → private API/worker → BFF/UI → approved Event canary → evidence-led rollout. Secrets/keys/authorities/backups move consistently, never independently reset. Do not automatically downgrade a database or restore over a live source as “rollback”.

## 14. Risk Register

| Rank / severity | Finding and failure | Minimum complete mitigation | Gate / owner |
|---|---|---|---|
| 1 — Critical | Stale approval or separate redeploy path launches an unproven/re-baselined image against retained authority/data | Shared refusal at preview, admission and execution; blocked compatibility actually prevents approval; preserve uncertain-effect reconciliation | Observed Worst Break Red→Green, P01.1–P01.3; positive support stays blocked |
| 2 — Critical | Wrong erasure persistence or recovery-domain mixing loses authority despite healthy CP backup | Correct managed topology and distinct managed recovery inventory; prove restart/restoration with supplied bytes | Backlog P03/P14/P21; never add managed authority to CP recovery-set contract |
| 3 — Critical | New delegation/ingress silently confers another owner's administrative authority | Approved machine origin, connection-time SSRF policy, action-scoped Event consent and owner-first checks | P04/P17–P20 public prerequisite review; no registration-key widening |
| 4 — High | A lost acknowledgement causes duplicate mutation or destroys the last working credential | Existing durable intent/lease/revision fencing; reconcile before another effect; bounded credential overlap | P01 non-regression, then P04/P17/P20 |
| 5 — High | Fake Red, all-skipped tests or integrity checks are presented as runtime safety | Explicit Red-policy resolution, named non-skipped results, separate integrity/restore evidence | Active approval gate; P13/P14/P24 release gates |
| 6 — High | Current unproven releases become deployable through an invented receipt/allow flag | Empty supported set initially; explicit operator-impact notice; re-enable only with actual tuple and effective runtime proofs | P01.3 compatibility docs; P02–P07/P23 activation |
| 7 — High | Path-limited commit still captures pre-existing user hunks | Reconcile full-file ownership, inspect exact index/diff, no broad staging | P01.0/P01.C; stop on mixed ownership |
| 8 — High | Stale I-VSD mappings hide deferred moral obligations | Mark r1 inapplicable to r2; refresh all six open findings before implementation | P01.0, report owner |
| 9 — High | Twenty-four phases or speculative public packets appear execution-ready | One active outcome; all other requirements persisted with trigger/owner/acceptance; new exact packets on activation | Backlog readiness gate; P08/P09/P13 may ship independently |
| 10 — Medium | Generic standards or stale graph/source hashes are mistaken for current proof | Source-check callers, date evidence, distinguish unknowns and unavailable Tavily research | Context evidence ledger; each activation inventory |

## 15. Active Done Versus Programme Done

**Active P01 done:** S06c/S14c and unsupported-transition refusal pass observed Red→Green; preview approval, provision admission/execution, dedicated onboarding and redeploy/HAL agree. No new provider mutation escapes the refusal, retained state and prior uncertain-effect evidence survive, and existing restart/read reconciliation invariants remain covered. Compatibility docs explain the intentional provisioning/redeploy unavailability and precise re-enablement prerequisites. I-VSD is refreshed, the approved exact commit is task-owned, and no unrelated/public files change. This is a safety correction, not “Event alignment complete.”

All A01–A20 and previous A.1–D.2 mappings have implemented acceptance evidence, not only edited prose. Supported current deployments have effective configuration, durable authority, successful directional registration, truthful observation and current tenant creation. Adversarial canonicalization, identity/owner/consent/rotation races fail safely. Later-page targets are reachable; polling, validation and dirty forms work without widening authority.

**Programme done:** all nine current suites are enforced with real required dependency execution, native contract regeneration is deterministic, receipts match, dependency changes are justified, and public/private graphs remain independent. Activated slices retain their approved Red/Green evidence and task-owned commits. Historical counts do not count as fresh proof. Backlog graduation never counts as implementation completion.

Full release readiness additionally requires explicit resolution of the runtime-proof policy and retained matching restore/browser/provider/image/privacy evidence. Until then the product readiness view and task ledger say **blocked**, even if all ordinary phase checks pass. No declaration of recoverability from checksums alone.

## 16. Implementation Agent Contract — Keep Dev Docs Current

Read context/tasks and only the current plan section on resume. Start the first dependency-satisfied unchecked task; do not reload unchanged documents after every edit. Graph callers/impact before changing signatures; inspect existing house patterns before adding helpers. Batch checkbox changes at logical milestones. Update context on pause/blocker/handoff; update this plan only for scope/design/order/acceptance/risk/validation changes.

Do not launch browsers, services, AppHosts, containers or shared-volume operations during ordinary verification. Do not run generators in the user tree merely as an audit check. Resolve the explicit Red-policy exception, then record failing runtime invariants before Green and the phase's single build/test gate afterward. Record unrelated shared-tree failures separately and never relabel failures green. Activate backlog work only through a newly reviewed bounded packet.

Verification and commit are separate tasks. Use the approved packet unchanged while truthful; a material divergence requires a recorded override, revised exact path manifest, and the conventional-commit skill. No blind staging, unrelated hunk capture or requirement that the user's entire dirty tree be clean. Require the **task-owned** diff/index to be accounted for. Execution topology is decided with the user/harness, not imposed by creating a branch during planning.

Re-evaluate I-VSD on changes to authority, consent, deletion, ownership, collection/retention, accessibility or mapped mitigations. Graduated ADRs/lessons/backlog must be persisted with their owning product slice. Do not call planning approval, CTO review, moral alignment or a source-contract assertion implementation proof.

## 17. Progress Reporting Contract

```text
Implemented: outcome, important responsibilities and control/data flow
Verified: exact commands/results and evidence limits
Remaining: incomplete/blocked/deferred outcomes
Next: next dependency-satisfied slice
Docs updated: tasks reconciled; context/plan updated or unchanged with reason
```

## 18. Potential Risks & Unknowns

The hardest part is not UI reuse: it is maintaining **one consented, durable authority relationship** across private CP, independently administered Event, Keycloak, Coolify and protected recovery artifacts when a process crashes after remote acceptance. Current Event contracts are not all published management capabilities, and a source SHA is not proof of a deployable image. Keep public capability publication, explicit delegation, immutable receipts and ambiguous-outcome reconciliation ahead of convenience features. The unresolved runtime-proof restriction must be settled before anyone can honestly call this complete.

<!-- ABOUTME: Provides the restart point and evidence limits for the current Event alignment workstream. -->
<!-- ABOUTME: Preserves completed July work and distinguishes it from the unimplemented October re-baseline. -->

# Event Reference Alignment — Context

Last Updated: 2026-10-18 Europe/Brussels

## Quick Resume

- **Status:** CTO-refined, **Split Applied**, `ERA-2026-10-18-r2`; 0/1 active phase complete. P02–P24 remain required [backlog outcomes](../../backlog/event-reference-alignment-follow-ups.md), not completed work.
- **Start here:** [tasks](event-reference-alignment-tasks.md), then P01 of the [plan](event-reference-alignment-plan.md). Implement nothing until approval and task-owned execution ownership are established.
- **Current objective:** P01 safely refuses unproven provision/redeploy through preview, admission and execution. No deployable tuple is currently proven, so initial support is empty; this intentionally disables those new mutations until reviewed re-enablement. All twenty findings and eleven unfinished tasks remain programme commitments. Development breaking changes are allowed; compatibility aliases are not wanted.
- **Architecture:** keep private MVC/MediatR/manual validators/focused repositories, mandatory Keycloak/Cerbos/Svix/Coolify/migrator, protected Interactive Server BFF, handwritten adapter/HAL decisions and house MudBlazor UI. Public Event keeps its own native CQRS patterns and independent self-hosting.
- **Important boundary:** CP operator OAuth is not Event administrator authority. New public management capabilities require explicit scoped delegation/consent and a pinned schema; never reference `Explore.Application` privately or forward privileged credentials through the browser.
- **I-VSD report:** [provider-responsibility review](../../../islamic-value-sensitive-design/workstreams/i-vsd-event-reference-alignment.md), input r1. Status for r2: `stale`, disposition `refresh-required` because scope/task mappings and initial refusal-only behavior changed. The report's historical `current`/`plan-aligned` label is not current approval of r2; all six findings remain open.
- **CTO review:** Applied & Aligned (2026-10-18). **User implementation approval:** Awaiting approval. Review alignment is conditional planning readiness, not implementation evidence.

## Original Request And Resolved Scope

The user requested three documents under `dev/active/<task>/`, following `/home/amir/ISLAMU/Github/Event/.agents/skills/implementation-plan/`, implementing **all** audit recommendations with current web research, maintainable Clean Architecture in the API and existing UI patterns, without backward compatibility because the product is in development.

The existing `event-reference-alignment` workstream already covers the same boundary, so it was re-baselined rather than duplicated. The folder remains exactly the context/plan/tasks triad. The skill-required I-VSD report and backlog receipt live outside it. No implementation was requested in this planning turn.

The 2026-10-18 user request explicitly asks for the public Event `senior-cto-feedback` skill, senior CTO review and improvement of this plan, Tavily MCP research and Context7 MCP documentation, maintainable enterprise-quality architecture and no backward compatibility. The requested skill requires in-place refinement and right-sizing when multiple intents, excessive phases and independently shippable backend work are present. All apply here; P01 is active and all twenty-three follow-ups are persisted, not silently abandoned.

Resolved choices: safety refusal before supported deployment; preserve completed foundation and durable operations; generate the public management transport with its real P05 tenant consumer rather than an unused P01 artifact; keep Configurator separate; PostgreSQL only; English translated-content scope with honest fallback/formatting/RTL-safe data; no full public frontend/CI/framework transplant. A future disposable reset requires explicit resource-bound approval; P01 introduces no reset or data deletion.

**CTO scorecard (design, /5):** completeness 3→4, correctness 2→4, coherence 2→4. Exact callers, approval bypass, Worst Break, native tooling and recovery ownership are now captured; implementation/runtime proof, public capability packets and I-VSD refresh remain gates. See plan Sections 0.1, 5/D10, 7.1 and 14 for durable reasoning and ranked findings.

## Approval Blockers And Safe Next Action

1. **I-VSD refresh:** update r1 applicability/task mapping for the split and refusal impact before implementation; keep all six findings open until evidence closes them. This review does not alter the user's existing report or fabricate renewed approval.
2. **Observed-Red conflict:** CTO guidance requires a failing runtime invariant before production changes while ordinary phase guidance permits only end-of-phase commands. Proposed explicit exception: one selected offline Red invocation before Green, then one end-of-phase Release build/selected project test. Obtain approval; author-only tests cannot satisfy Red.
3. **Execution context and approval:** private main contains extensive unrelated work. Reconcile whole-file/hunk ownership before the literal commit packet—`--only` does not isolate mixed hunks. Obtain implementation approval, do not switch/reset/discard state. Planning creates no branches, worktrees or commits.
4. **Publication:** P01 records source/schema/lineage observations and unknowns, not invented supported images. No positive support before actual tuple plus compiler/authority/registration/convergence evidence at P02–P07/P23. Public administration designs need their own reviewed/published prerequisites.
5. **Programme runtime proof:** actual supplied-backup restore, provider/image and authenticated-browser proof still need separate execution permission. No fresh fixture, checksum or component test substitutes for this evidence. It does not authorize runtime work in the planning review.

Next action: P01.0 readiness/approval reconciliation. Once resolved, P01.1 observes the Worst Break refusal tests failing, P01.2 integrates the shared guard and P01.3 preserves coverage/documents re-enablement. P01 completion means safe refusal, not working deployments or programme release readiness.

## Repository And Evidence Baseline (Historical 2026-10-16)

| Item | Observed baseline | Meaning / limit |
|---|---|---|
| Private root / branch / HEAD | `/home/amir/ISLAMU/Github/Event-Control-Plane`, `main`, `707d0bdc2d25264d1b7b83b61f902282870f57d8` | Current working tree, not HEAD alone, was audited. |
| Private pre-existing changes | 126 tracked files, about 8,701 inserted / 1,437 deleted lines, plus untracked work | User-owned state; planning is not authorization to stage or discard it. |
| Public root / branch / HEAD | `/home/amir/ISLAMU/Github/Event`, `develop`, `ac6e6a123c1ab9b32c16ab00e50e813bea29272f` | Clean at inspection; no fetch/pull or remote freshness claim. |
| Active triad | Existing tracked files; not ignored | Public skill's ignored-ledger assumption does not match CP. Do not untrack/change `.gitignore` incidentally; no planning commit was made. |
| Structural graph | CP 813 files; Event 9,191 files; snapshots matched inspected commits | Navigation only; heuristic risk labels are not findings. |
| Diagnostics | C#/Razor unavailable/partial | Roslyn/Razor language servers missing; no clean compilation claim. |
| Generated contracts | Three generated artifacts matched their receipt on 2026-10-16 | Not rehashed during CTO review; byte integrity is not regeneration or runtime compatibility. |
| Builds/tests/services | None run for this audit/planning session | Historical passes are not a current baseline. |
| Local CI | No `.github`/`.ci` observed before planning | External CI/rules were not inspected; future workflow files are new planned work. |

The inspection used nonmutating `git status`, `git rev-parse`, `git diff --shortstat`, `git ls-files`, `git check-ignore` and `sha256sum`, plus graph/indexed/read tools. Exact significant results:

```text
git -C /home/amir/ISLAMU/Github/Event status --porcelain=v1 --untracked-files=normal
  → empty at the audit baseline
git -C /home/amir/ISLAMU/Github/Event rev-parse HEAD
  → ac6e6a123c1ab9b32c16ab00e50e813bea29272f
git rev-parse HEAD
  → 707d0bdc2d25264d1b7b83b61f902282870f57d8
git diff --shortstat
  → 126 files changed, 8701 insertions(+), 1437 deletions(-), before planning
git ls-files -- dev/active .gitignore
  → the original three active documents and .gitignore are tracked
git check-ignore -v dev/active/event-reference-alignment/event-reference-alignment-plan.md
  → no ignore match
```

Historical matching generated SHA-256 values (2026-10-16, not reverified on 2026-10-18):
- Private OpenAPI: `2fb08898c34d177b0883248a9be2673ed559cabe26642f38e08393973c52c29d`.
- Private generated API client: `626baa354ce13fd5acab8f46bb10eb164f9ba628de7803b8c8bb6b0a86f4a6bc`.
- Generated Coolify client: `b06ffe439a33b1f0d522f951e2c9236e3f8bce58de912f33330cec13737bdb01`.

The old generated-contract shell script is deleted in the current working tree. Follow `docs/TESTING.md`: `build/Contracts.proj` is explicit regeneration, Operations `GeneratedContractTests` generates twice into temporary directories, and `tools/Event.ControlPlane.Boundary` owns boundary checks. Nine suites now exist, including Operations.Tests; CredentialCrashHarness is a support executable. Do not restore shell runners or run generators merely to audit the user tree.

### CTO Review Baseline (2026-10-18)

- Same private/public HEADs and branches as above; public status clean at review start. Private pre-existing tracked diff had **153 files, 10,114 insertions and 2,712 deletions**, plus untracked native tooling and other user work. This supersedes the earlier dirty-tree size, not its historical evidence.
- Code-review-graph snapshot dated 2026-10-16: 813 files/7,904 nodes/135,774 edges, stale relative to dirty bytes. Used minimal context/impact for navigation, then AFT callers and actual source for active decisions. Heuristic test gaps are not proven findings.
- Before-edit status, unrelated binary diff and untracked hashes saved under `/tmp/opencode/event-reference-cto-review/`; public status separately captured. Triad checkpoint: `before-cto-event-alignment-20261018`. These are review preservation aids, not product backups.
- Native future gates: locked restore; `dotnet build Event.ControlPlane.slnx --configuration Release --no-restore -m:1`; selected TUnit project test with direct `--treenode-filter`. Full solution test uses `--max-parallel-test-modules 1`. Exact active commands are in tasks; none was run by this review.
- Markdown diagnostics have no authoritative producer here; AFT inspection is partial/unknown, not a clean compile or document-validation claim. Required review checks are scoped whitespace, Markdown targets/paths and unchanged unrelated/public state.

## Current Findings To Keep In Mind

- Current Event needs explicit secret authority, correct role-separated database configuration and the real erasure authority topology. An unrelated media mount does not preserve erasure state.
- Event's UI BFF correctly strips privileged management headers. Use a separate approved machine ingress; do not weaken the browser boundary.
- Registration needs both directional secrets, not only the challenge token. Current tenant DTO needs external-or-local administrator identity plus directory operator; the old invitation body is rejected.
- Coolify domain observation currently makes matching state indeterminate. Lifecycle-owned challenge settings must not become permanent drift.
- Delimiter-joined customer fingerprints are ambiguous for valid newline-bearing fields. Fix shared canonical input, not SHA-256 itself.
- Deployment polling inherits a circuit activity revoked when the originating event returns. Preserve authority isolation; enter fresh authenticated read activity instead.
- Some selectors stop at 20/50/100 entries. Some form errors lose their paths and never render. Existing disposal/HAL/security measures are valuable and should remain.
- Current native `RecoverySetTests` validate supplied-artifact integrity, not restore or schema compatibility. Missing `CONTROL_PLANE_RECOVERY_SET` explicitly skips the supplied-set test. A manual restore procedure exists; real PostgreSQL tests can also skip without configured dependencies. Never claim restored-state proof from either skip or an unrelated fresh fixture.
- Existing Svix/provider telemetry and the alert/runbook catalogue are substantial. Add export/privacy/operational proof, not duplicate instrumentation.
- Event's development migration rebaseline cannot be safely crossed by ordinary image replacement. CP currently reads upgrade pre/postflight; it does not yet execute managed Event upgrades.
- `DeploymentPreviewDocument.HasBlockedSteps` ignores blocked compatibility rows; revision approval trusts that flag. P01 fixes the shared invariant as well as preview wording.
- `ActivePartnerDeploymentAccess.EnsureProvisionable` is already shared by direct provisioning admission/worker and dedicated onboarding admission/worker. Redeploy instead needs its separate scheduler, worker and `GetManagedEventInstanceQueryHandler` affordance fenced. Keep owner checks and current locked state; an old receipt cannot authorize new unsupported effects.
- **Worst Break:** stale approved/queued work mutates retained data/erasure authority with an unproven re-baselined image. P01's independent Red invariant must fail on current behavior, then verify terminal refusal/no new provider effect and unchanged retained state. Previously uncertain effects still require read-only reconciliation; restart remains independently eligible.
- Managed Event erasure authority does **not** belong in CP's backup set/topology/mandatory dependency pins. P03/P21 own managed authority; P14 owns CP recovery. Operational archive validation remains in native Operations.Tests/tools, not Application.

## Historical Completion And Evidence (Do Not Reinterpret As Current)

The previous July workstream recorded Phase 0, the mandatory-provider foundation and Phase S complete. Phase S replaced 17 functional endpoint extension files with version-neutral MVC and completed 20 structural tasks while retaining CQRS/MediatR, manual validation and focused repositories/adapters.

Historical recorded checks: Architecture **100/100**, Application **133/133**, API **87/87**, Infrastructure **50 passed** with external Coolify opt-in skipped, Cerbos **217/217**, deterministic generated contracts, serialized provider/full-AppHost checks **2/2**, Release build with **0 warnings**. Historical EF/provider hashes were recorded unchanged. These are July records, not checks rerun in October.

Preserve `.omo/evidence/`, including `.omo/evidence/task-1-control-plane-structure-mvc-alignment.txt` through task 20; do not clean orchestration state. The old eleven pending A.1–D.2 items are absorbed into the plan's Section 2.5 mapping. Previously written recovery completion claims are superseded by the source-backed October finding, not preserved as proof.

## Research And Design Pointers

Plan Section 2.4 retains 2026-10-16 historical sources and adds dated CTO research. **Tavily MCP was called twice, but both queries failed with HTTP 432 / usage limit; there are no usable Tavily results.** Context7 supplied current Microsoft EF migration and TUnit filtering documentation. Anysearch supplied official PostgreSQL backup-verification and OWASP SSRF evidence; AWS retry guidance was only a search excerpt because extraction returned a cookie shell. Each limit is recorded in the plan. No external implementation code was copied, and generic guidance never certifies Event's actual contract/lineage.

## Handoff / Session History

- **2026-10-16 — Audit:** read current public and private source, graph relationships and release material; reported twenty prioritized findings and reuse boundaries. No source edits/builds/services/generators.
- **2026-10-16 — Planning intake:** read requested skill/resources, existing tracked triad, private architecture/design, relevant public intents/rules and I-VSD contracts. Preserved existing workstream and identified the runtime-proof policy conflict explicitly.
- **2026-10-16 — Safety checkpoint:** `before-event-alignment-plan-rebaseline-20261016` stores the previous three active files. This is recovery for planning edits, not a repository backup or permission to restore product state.
- **2026-10-16 — Re-baseline:** replaced the active triad with revision `ERA-2026-10-16-r1`, preserving historical completion/evidence, mapping all twenty findings and old tasks, and adding the required external provider-responsibility review. Product implementation remains unstarted; approval and validation policy are pending.
- **2026-10-16 — Document verification:** checked section structure, all A01–A20/old-task mappings, P01–P24 task/commit packets, scenario/I-VSD references, local Markdown links and existing owning paths. `git diff --check -- dev/active/event-reference-alignment` passed. The new-report `git diff --no-index --check /dev/null ...` returned the expected difference status `1` with no whitespace diagnostics. The task directory contains exactly three documents; scoped status contains only those edits and the new external report; public Event remained clean at its recorded SHA. `aft_inspect` has no Markdown diagnostic producer and therefore returned partial/unknown, not a clean validation claim. No .NET/runtime commands or product edits occurred.
- **2026-10-18 — Senior CTO refinement:** applied the requested skill/resources in place; source-checked preview/approval/direct/dedicated/redeploy boundaries, native testing and recovery ownership. Added scorecard/adversarial decisions/ranked risks and explicit Worst Break; narrowed active work to one refusal outcome with twenty-three required backlog follow-ups. Replaced speculative public/generated packets with activation contracts, literal active commit commands and genuine Red-before-Green sequencing subject to policy approval. Marked I-VSD stale and preserved the existing report. No product implementation or public changes authorized.
- **2026-10-18 — Review verification:** scoped `git diff --check` and new-backlog whitespace checks passed. Checked local Markdown targets, every active existing owner/caller path and all three proposed-path collision checks; the active directory still contains exactly the triad. Compared unrelated tracked binary diff to the before-edit baseline and verified every pre-existing untracked file's SHA-256: unchanged, including the I-VSD report and native tooling. Public status remained clean at the recorded SHA; index remained unchanged. Only this triad and the new backlog receipt were edited. AFT returned partial/unknown Markdown diagnostics; no compilation/test/runtime claim is made.

## Knowledge Graduation Destinations

The CTO skill's explicit right-sizing rule graduates required P02–P24 work to [event-reference-alignment-follow-ups.md](../../backlog/event-reference-alignment-follow-ups.md), with each owner/trigger/acceptance and all original mappings. Deferral is visible and does not mark a recommendation complete. P24 still owns proposed `docs/internal/adr/ADR-001-event-management-boundary.md`, `docs/internal/adr/ADR-002-managed-authority-and-recovery.md` and `dev/_journal/domains/control-plane-integration.md`, subject to current conventions on activation. Detailed design remains in plan, executable active acceptance/packet in tasks, and this file is the resume/evidence ledger.

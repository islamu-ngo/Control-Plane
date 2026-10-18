<!-- ABOUTME: Owns the single active unsupported-deployment safety slice and its exact execution packet. -->
<!-- ABOUTME: Retains programme obligations through the named backlog rather than speculative executable phases. -->

# Event Reference Alignment — Task Checklist

Last Updated: 2026-10-18 Europe/Brussels

## Status Summary

- **Revision / verdict:** `ERA-2026-10-18-r2`; **Split Applied**.
- **CTO review:** Applied & Aligned (2026-10-18). **User implementation approval:** Awaiting approval.
- **Active progress:** 0/1 phase complete, P01 unsupported-deployment refusal. Product implementation has not started.
- **Programme progress:** P02–P24 are required [backlog outcomes](../../backlog/event-reference-alignment-follow-ups.md), not completed or executable from this checklist. All twenty audit findings and eleven former unfinished tasks remain mapped in plan Section 2.5 and the backlog.
- **I-VSD:** [r1 report](../../../islamic-value-sensitive-design/workstreams/i-vsd-event-reference-alignment.md) is `stale` / `refresh-required` for r2. All six findings remain open. Scope/task remapping is not renewed moral approval.
- **Blocking gates:** refresh I-VSD; resolve the observed-Red versus phase-end-only policy conflict; obtain implementation approval; reconcile dirty-file ownership. Real restore/provider/browser permission remains a separate programme release gate.
- **Evidence limit:** this CTO review edits planning documents only. No build/test/generator/service/commit was run as implementation verification.

## Maintenance And Execution Rules

Read [context](event-reference-alignment-context.md), this checklist and the relevant [plan](event-reference-alignment-plan.md) section on resume. Keep completion evidence here and update context at meaningful pauses. A safety checkpoint is not ownership of unrelated work. Public Event and `.omo/` state must remain untouched by P01.

P01 is one coherent breaking safety correction: **refuse unproven provision/redeploy at preview, admission and execution**. It does not implement a working deployment, migration/reset, registry service, schema parser, client generator or new managed API. No proven supported tuple exists today, so the initial support set is empty. State this operator impact honestly. Re-enablement needs the backlog's P02–P07/P23 evidence, not an override flag.

**Red policy:** the supplied CTO skill demands a real failing invariant before Green, but also limits ordinary verification to phase-end commands. Proposed exception is exactly one selected offline Red invocation, followed by one ordinary end-of-phase Release build and selected project test. Obtain explicit acceptance before either implementation or Red execution. Do not relabel author-only tests, compilation errors, skips or empty discovery as observed Red. This exception does not authorize browsers, containers, providers, restore or shared-volume operations.

**Exact-path ownership:** E = existing owner; N = proposed file. The manifest below is an allowlist, not permission to capture all current hunks in an E file. `git commit --only` still captures the selected files' content, including unrelated hunks if not reconciled. Stop on mixed ownership; establish a safe task-owned context without resetting or discarding user work. Record any necessary newly discovered caller/fixture path in the manifest and full literal packet **before editing it**. No wildcard staging, guessed migrations, new branch during planning or automatic public changes.

## P01 — Unsupported-Deployment Refusal

**Depends on:** P01.0 approval/readiness. **Scenarios:** S06 unsupported-transition refusal, S06c Worst Break, S14c approval/HAL parity. S06b reset and original S14 authorization-service 503 are not implemented here; they remain P22/P12.

### Exact Owned Manifest

| # | Kind | Path | Responsibility |
|---|---|---|---|
| 1 | N | `src/Event.ControlPlane.Application/Features/Deployments/EventCompatibilityPolicy.cs` | Small shared refusal decision; no generic registry, configuration toggle or positive production support row |
| 2 | E | `src/Event.ControlPlane.Application/Features/Deployments/DeploymentPreviewContracts.cs` | Blocked compatibility contributes to actual `HasBlockedSteps` |
| 3 | E | `src/Event.ControlPlane.Application/Features/Deployments/EventDeploymentPreviewBuilder.cs` | Replace unconditional release/mode compatibility; explain bounded refusal |
| 4 | E | `src/Event.ControlPlane.Application/Features/Deployments/ActivePartnerDeploymentAccess.cs` | Shared `EnsureProvisionable`/`CanProvision` guard reused by direct and dedicated admission/processing |
| 5 | E | `src/Event.ControlPlane.Application/Features/Operations/ManagedInstanceOperationFeature.cs` | Redeploy-only scheduling refusal, including current transaction-bound eligibility; keep owner checks and replay semantics |
| 6 | E | `src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.ManagedInstance.cs` | Refuse new redeploy dispatch; preserve already-accepted-effect read-only reconciliation |
| 7 | E | `src/Event.ControlPlane.Application/Features/ManagedInstances/Handlers/Queries/GetManagedEventInstanceQueryHandler.cs` | Redeploy affordance agrees with command/worker refusal; restart remains separately checked |
| 8 | N | `tests/Event.ControlPlane.Application.UnitTests/EventCompatibilityPolicyTests.cs` | Meaningful admission/worker/preview invariant cases through existing behavior, not a copied decision-table implementation |
| 9 | E | `tests/Event.ControlPlane.Application.UnitTests/EventDeploymentPreviewTests.cs` | Blocked compatibility cannot be approved; preview explains unavailable support |
| 10 | E | `tests/Event.ControlPlane.Application.UnitTests/ClientOnboardingFeatureTests.cs` | Dedicated preview/admission cannot bypass current refusal |
| 11 | E | `tests/Event.ControlPlane.Application.UnitTests/DedicatedOnboardingExecutionTests.cs` | Previously queued dedicated intent/child cannot dispatch unsupported mutation |
| 12 | E | `tests/Event.ControlPlane.Application.UnitTests/ManagedEventInstanceFeatureTests.cs` | Redeploy schedule/worker/HAL refusal, owner isolation, restart/reconciliation non-regression |
| 13 | E | `tests/Event.ControlPlane.Application.UnitTests/LatestDeploymentProvisioningOperationTests.cs` | Direct/internal operation identity/readback remains truthful while unsupported execution is refused |
| 14 | E | `docs/VERSION_COMPATIBILITY.md` | Deliberate service restriction, unknown evidence and precise support re-enablement gates |
| 15 | N | `docs/provenance/event-management-reference.json` | Observed public source/schema/lineage facts only; absent/unverified image/schema fields explicit, not a deploy authorization |

### Callers And Boundaries Already Verified

These existing consumers need acceptance coverage, not duplicate policy implementations or automatic edits:

- `Features/Deployments/Handlers/EventDeploymentRevisionCommandHandler.cs` copies preview `HasBlockedSteps` into the domain revision and calls `CanProvision`. `Domain/Deployments/EventDeploymentRevision.cs` already rejects approval of blocked revisions. Test this complete boundary; do not create another compatibility enum.
- `Features/Operations/Handlers/Commands/ProvisionApprovedRevisionCommandHandler.cs` calls `EnsureProvisionable` before and inside its transaction. Idempotent replay may return its retained result, but cannot authorize a new effect.
- `Features/Operations/ProvisioningOperationProcessor.cs` calls `EnsureProvisionable` in `LoadContextAsync` before the provider step, using existing terminal precondition handling.
- `Features/Onboarding/ClientOnboardingFeature.cs` checks dedicated preview/current preview; `Features/Operations/ProvisioningOperationProcessor.Onboarding.cs` checks `LoadDedicatedContextAsync` and creates a durable internal provision child. Both rely on the shared guard; test parent and child, including old receipts.
- Redeploy schedules and dispatches through separate paths named in manifest entries 5–7. Its existing reconciliation branch precedes new mutation dispatch; do not fence away evidence reconciliation for a previously ambiguous attempt.
- Prefix the `Features/` paths above with `src/Event.ControlPlane.Application/`; the domain path is under `src/Event.ControlPlane.Domain/`. Recheck indexed callers before editing if the current tree differs from this review.

### Tasks And Closure Assertions

- [ ] **P01.0 — Establish execution readiness.** Refresh the existing I-VSD report for r2 (all six findings remain explicit), record user implementation approval and the narrow observed-Red policy decision, reconcile full-file ownership and confirm manifest paths/new-name collisions. Preserve public HEAD/status and unrelated private bytes. Inventory every affected fixture before modifying shared refusal; no production bypass or fake supported row to rescue tests. If this materially expands beyond one safety outcome, refine scope/packet before editing.
- [ ] **P01.1 — Red: observe the Worst Break refusal failing.** Author compiling behavior tests against current preview/approval, scheduling and worker entry points, without first adding the production guard. Start a case from an already approved revision/queued operation rather than relying on a form rejection. Cover direct provisioning, dedicated onboarding and its internal child, queued redeploy, arbitrary/unknown release evidence, wrong-owner non-disclosure and unsupported HAL eligibility. Assert refusal/terminal precondition, unchanged retained state and no external mutation; preserve accepted-but-uncertain reconciliation and existing restart behavior. Mark only genuinely offline cases `Category("EventCompatibilityRefusal")`. After approved Red execution, retain named runtime failures showing current unsafe behavior; tests that already pass are useful baseline safeguards, not the Red evidence.
- [ ] **P01.2 — Green: integrate the shared refusal at all seams.** Add the smallest shared Application decision with no initially supported tuple. Connect preview and the actual approval invariant, existing `EnsureProvisionable` admission/worker consumers, separate redeploy scheduling/dispatch and query eligibility. Keep owner-before-policy non-disclosure, locked current-state checks, idempotent replay, lease/desired-state fencing, cancellation, audit and uncertain-effect reconciliation. No frontend-only block, silent retry, worker replacement, new API/schema or public dependency. Closure requires S06c/S14c across every named path, not just a unit-tested helper.
- [ ] **P01.3 — Refactor, document and reconcile coverage.** Remove obsolete unconditional compatibility conclusions and duplicate decision logic. Adapt affected fixture assumptions while retaining real lease/retry/registration/reconciliation invariants; never delete those tests to make refusal green. Extend the literal manifest for any necessary fixture owner before editing. Record observed source/schema/lineage and explicit unavailable image evidence without invented digest values; preserve historical import notices/receipts. Update compatibility docs with the intentional provision/redeploy restriction and re-enablement requirements. Receipt data contains no secrets and is not loaded as a new production authorization mechanism.
- [ ] **P01.V — Verify the approved phase lane once.** Run the locked restore/build/selected Green commands below; check actual named passed/non-skipped results, all new adversarial assertions, preserved restart/reconciliation coverage and no phase-attributable build failure. Compare selected cases to P01.1 so none disappeared. Inspect affected-suite CI results where available; do not describe a filtered lane as all nine suites passing. Required runtime programme proof stays blocked. Run scoped whitespace/path checks and confirm the public repo/unrelated private state remain unchanged.
- [ ] **P01.C — Commit one truthful atomic packet.** Only after approval, Green evidence and reconciled ownership, run the exact packet below, inspect the staged diff and final commit, and account for all task-owned files. Update progress/evidence without falsely completing P02–P24. No commit is performed by this CTO planning review.

### Worst Break Acceptance Matrix

| Boundary | Adversarial setup | Observable required result |
|---|---|---|
| Preview → revision approval | Compatibility row blocked while ordinary plan steps are otherwise allowed | Actual revision approval refused; bounded reason, not just a badge |
| Direct admission | Authorized caller submits current unproven version | No new provision scheduled; owner checks retain non-disclosing behavior |
| Direct worker | Persisted approved revision and queued operation predate guard | Existing terminal precondition/refusal evidence; no new provider mutation or retained-resource change |
| Dedicated workflow | Old dedicated receipt and separately persisted internal child | Both parent mutation path and child execution refused; identifiers/receipts remain truthful |
| Redeploy | Direct scheduling and old queued job bypass normal provision seam | Command and worker refuse before new effect; HAL redeploy unavailable |
| Uncertain previous effect | Prior mutation may have succeeded before lost acknowledgement | Existing evidence retained; read-only reconciliation allowed; no repeat mutation |
| Independent actions | Otherwise eligible restart and provider read reconciliation | Existing authority/incident/cancellation checks still decide behavior; no blanket shutdown |

### Verification Commands (Future Execution Only)

Use [docs/TESTING.md](../../../docs/TESTING.md) as the native runner authority. No provider/AppHost/browser/process-launching cases may carry the selection category. Record exact discovered/passed/failed/skipped case counts and assertion names; `--minimum-expected-tests 1` alone is not evidence that required cases ran.

**Preparation and observed Red, only after P01.0 policy approval:**

```bash
TMPDIR=/tmp/opencode dotnet restore Event.ControlPlane.slnx --locked-mode
TMPDIR=/tmp/opencode dotnet test --project tests/Event.ControlPlane.Application.UnitTests/Event.ControlPlane.Application.UnitTests.csproj --configuration Release --no-restore --treenode-filter '/*/*/*/*[Category=EventCompatibilityRefusal]' --minimum-expected-tests 1
```

The Red command may compile the selected project so the runtime invariant can actually fail. This is the explicit exception to phase-end-only verification, not hidden extra verification. Record the expected assertion failures before production edits. Do not rerun the whole solution as a Red loop or proceed from a compiler/provider-startup failure.

**Ordinary Green gate, once after P01.2–P01.3:**

```bash
TMPDIR=/tmp/opencode dotnet build Event.ControlPlane.slnx --configuration Release --no-restore -m:1
TMPDIR=/tmp/opencode dotnet test --project tests/Event.ControlPlane.Application.UnitTests/Event.ControlPlane.Application.UnitTests.csproj --configuration Release --no-build --treenode-filter '/*/*/*/*[Category=EventCompatibilityRefusal]' --minimum-expected-tests 1
```

The serial solution build follows the current aliased-reference build constraint. Failed checks require fixing and rerunning the affected gate, not relabelling failure as completion. Full nine-suite, policy, generated-contract and provider checks remain native CI responsibilities; all mandatory cases must actually execute before programme release.

### Planned Commit Contract P01

- **Type & Scope:** `fix(compatibility)!`
- **Title:** `refuse unproven Event provisioning and redeploy`
- **Description:** `Apply one fail-closed support decision to preview approval, direct and dedicated provisioning, queued execution and redeploy affordances. Preserve owner isolation, restart safety and read-only reconciliation of uncertain effects.`
- **Changelog treatment:** private operator-impact correction; describe deliberate provisioning/redeploy unavailability and support prerequisites in `docs/VERSION_COMPATIBILITY.md`. No private release engine or public fragment is invented.
- **Required trailer:** `BREAKING CHANGE: Unproven Event provisioning and redeploy are refused, including previously approved queued work. Re-enable only after verified runtime and lineage support; no legacy bypass is provided.`
- **Paths:** exactly the fifteen manifest files below; no active triad, unrelated user hunks or generated outputs.
- **Message override:** Not overridden. Any material divergence requires an explicit reason, revised full packet and ownership check before execution.

Commands run at the private repository root **only in a reconciled task-owned context**. Use the same literal list for inspection, staging and commit. An unexpected staged file or mixed-ownership hunk blocks execution.

```bash
git status --short -- src/Event.ControlPlane.Application/Features/Deployments/EventCompatibilityPolicy.cs src/Event.ControlPlane.Application/Features/Deployments/DeploymentPreviewContracts.cs src/Event.ControlPlane.Application/Features/Deployments/EventDeploymentPreviewBuilder.cs src/Event.ControlPlane.Application/Features/Deployments/ActivePartnerDeploymentAccess.cs src/Event.ControlPlane.Application/Features/Operations/ManagedInstanceOperationFeature.cs src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.ManagedInstance.cs src/Event.ControlPlane.Application/Features/ManagedInstances/Handlers/Queries/GetManagedEventInstanceQueryHandler.cs tests/Event.ControlPlane.Application.UnitTests/EventCompatibilityPolicyTests.cs tests/Event.ControlPlane.Application.UnitTests/EventDeploymentPreviewTests.cs tests/Event.ControlPlane.Application.UnitTests/ClientOnboardingFeatureTests.cs tests/Event.ControlPlane.Application.UnitTests/DedicatedOnboardingExecutionTests.cs tests/Event.ControlPlane.Application.UnitTests/ManagedEventInstanceFeatureTests.cs tests/Event.ControlPlane.Application.UnitTests/LatestDeploymentProvisioningOperationTests.cs docs/VERSION_COMPATIBILITY.md docs/provenance/event-management-reference.json
git diff -- src/Event.ControlPlane.Application/Features/Deployments/EventCompatibilityPolicy.cs src/Event.ControlPlane.Application/Features/Deployments/DeploymentPreviewContracts.cs src/Event.ControlPlane.Application/Features/Deployments/EventDeploymentPreviewBuilder.cs src/Event.ControlPlane.Application/Features/Deployments/ActivePartnerDeploymentAccess.cs src/Event.ControlPlane.Application/Features/Operations/ManagedInstanceOperationFeature.cs src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.ManagedInstance.cs src/Event.ControlPlane.Application/Features/ManagedInstances/Handlers/Queries/GetManagedEventInstanceQueryHandler.cs tests/Event.ControlPlane.Application.UnitTests/EventCompatibilityPolicyTests.cs tests/Event.ControlPlane.Application.UnitTests/EventDeploymentPreviewTests.cs tests/Event.ControlPlane.Application.UnitTests/ClientOnboardingFeatureTests.cs tests/Event.ControlPlane.Application.UnitTests/DedicatedOnboardingExecutionTests.cs tests/Event.ControlPlane.Application.UnitTests/ManagedEventInstanceFeatureTests.cs tests/Event.ControlPlane.Application.UnitTests/LatestDeploymentProvisioningOperationTests.cs docs/VERSION_COMPATIBILITY.md docs/provenance/event-management-reference.json
git diff --cached --name-status
git add -- src/Event.ControlPlane.Application/Features/Deployments/EventCompatibilityPolicy.cs src/Event.ControlPlane.Application/Features/Deployments/DeploymentPreviewContracts.cs src/Event.ControlPlane.Application/Features/Deployments/EventDeploymentPreviewBuilder.cs src/Event.ControlPlane.Application/Features/Deployments/ActivePartnerDeploymentAccess.cs src/Event.ControlPlane.Application/Features/Operations/ManagedInstanceOperationFeature.cs src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.ManagedInstance.cs src/Event.ControlPlane.Application/Features/ManagedInstances/Handlers/Queries/GetManagedEventInstanceQueryHandler.cs tests/Event.ControlPlane.Application.UnitTests/EventCompatibilityPolicyTests.cs tests/Event.ControlPlane.Application.UnitTests/EventDeploymentPreviewTests.cs tests/Event.ControlPlane.Application.UnitTests/ClientOnboardingFeatureTests.cs tests/Event.ControlPlane.Application.UnitTests/DedicatedOnboardingExecutionTests.cs tests/Event.ControlPlane.Application.UnitTests/ManagedEventInstanceFeatureTests.cs tests/Event.ControlPlane.Application.UnitTests/LatestDeploymentProvisioningOperationTests.cs docs/VERSION_COMPATIBILITY.md docs/provenance/event-management-reference.json
git diff --cached --check
git diff --cached
git commit --only -m "fix(compatibility)!: refuse unproven Event provisioning and redeploy" -m "Apply one fail-closed support decision to preview approval, direct and dedicated provisioning, queued execution and redeploy affordances. Preserve owner isolation, restart safety and read-only reconciliation of uncertain effects." -m "BREAKING CHANGE: Unproven Event provisioning and redeploy are refused, including previously approved queued work. Re-enable only after verified runtime and lineage support; no legacy bypass is provided." -- src/Event.ControlPlane.Application/Features/Deployments/EventCompatibilityPolicy.cs src/Event.ControlPlane.Application/Features/Deployments/DeploymentPreviewContracts.cs src/Event.ControlPlane.Application/Features/Deployments/EventDeploymentPreviewBuilder.cs src/Event.ControlPlane.Application/Features/Deployments/ActivePartnerDeploymentAccess.cs src/Event.ControlPlane.Application/Features/Operations/ManagedInstanceOperationFeature.cs src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.ManagedInstance.cs src/Event.ControlPlane.Application/Features/ManagedInstances/Handlers/Queries/GetManagedEventInstanceQueryHandler.cs tests/Event.ControlPlane.Application.UnitTests/EventCompatibilityPolicyTests.cs tests/Event.ControlPlane.Application.UnitTests/EventDeploymentPreviewTests.cs tests/Event.ControlPlane.Application.UnitTests/ClientOnboardingFeatureTests.cs tests/Event.ControlPlane.Application.UnitTests/DedicatedOnboardingExecutionTests.cs tests/Event.ControlPlane.Application.UnitTests/ManagedEventInstanceFeatureTests.cs tests/Event.ControlPlane.Application.UnitTests/LatestDeploymentProvisioningOperationTests.cs docs/VERSION_COMPATIBILITY.md docs/provenance/event-management-reference.json
git show --stat --oneline HEAD
git status --short
```

`git diff` does not display untracked-file contents: read both proposed source/test files and the new receipt before staging, then review their full staged content. The final whole-tree status is a preservation check, not a demand to clean unrelated state. Independently reconcile planning-ledger changes under their own documentation ownership; do not sweep them into this product packet.

## Deferred Work And Evidence Handoff

P02–P24, the public prerequisite designs, dependency maintenance, runtime proof, accessible UI and ADR/journal graduation live in the [required follow-ups](../../backlog/event-reference-alignment-follow-ups.md). Their prior speculative exact-path packets and fabricated future fragment identities are withdrawn, not treated as delivered work. Each gets a new current-source manifest and commit contract when activated.

Record at P01 handoff: changed behavior and control flow; observed Red/Green commands and case counts; source/receipt evidence limits; I-VSD/approval state; task-owned commit/diff; public/unrelated-state preservation; remaining programme blockers; next separately approved backlog outcome. Safe refusal is the active completion claim—successful deployment, full alignment and release readiness require their own evidence.

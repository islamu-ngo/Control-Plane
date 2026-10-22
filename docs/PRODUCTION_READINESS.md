<!-- ABOUTME: Defines candidate evidence identity, trust boundaries and production readiness limits. -->
<!-- ABOUTME: Keeps native code checks separate from actual qualification and human admission. -->

# Candidate evidence and production readiness

Production is **NO-GO**. The candidate-evidence checks grant no runtime authority. The existing compatibility policy continues to refuse production mutations. See [ADR-001](internal/adr/ADR-001-production-admission-and-recovery.md), the [required follow-ups](../dev/backlog/event-control-plane-production-readiness-follow-ups.md), [production operations](PRODUCTION_OPERATIONS.md) and [public/private boundary](PUBLIC_PRIVATE_BOUNDARY.md).

## Identity and input format

[Required checks](../deploy/release/required-checks.json) is trusted source policy, loaded from the reviewed checkout, never from the evidence directory. It inventories all nine test assemblies, required test methods, explicit external opt-ins, the JavaScript self-check, the private boundary command, and Q01–Q08. Parameterized executions retain unique native test/execution IDs. Additional discovered executions must pass; a missing required method, duplicate ID, unknown check, unexplained skip, failed process or empty run fails validation. The downstream candidate verifier is excluded from its own input inventory.

[Candidate declaration](../deploy/compatibility/event-candidate.json) is deliberately incomplete. Schema v1 contains `schemaVersion`, `controlPlaneCommit`, `eventCommit`, `managementSchemaSha256`, `images`, `locksSha256`, `configurationSha256`, `policySha256`, `controlPlaneMigration`, and `eventMigration`. Images have exactly `name`, `indexDigest`, `platformDigest`; a complete candidate requires the four names `api`, `bff`, `event`, `migrator`, immutable OCI index/platform SHA-256 digests and both migration lineages. Unverified fields remain null/empty, never invented. Hashes are lowercase hexadecimal; source commits are full 40-character Git identities. No secret or low-entropy secret hash belongs here.

The supplied directory contains `candidate.json`, `receipt.json`, and the reports referenced by that receipt. Neither manifest hashes itself. `candidateSha256` hashes the exact candidate file bytes, so whitespace changes invalidate dependent evidence. Schema/configuration/policy/image/source changes require new dependent evidence. Evidence documentation does not rebuild or relabel the executable candidate.

Receipt schema v1 has exactly `schemaVersion`, `candidateSha256`, `producer`, `reports`, `qualifications`. Producer fields are `repository`, `workflow`, `ref`, `sha`, `runId`, `runAttempt`, `environment`. Every report has `id`, `path`, `sha256`, `exitCode`, `startedAt`, `completedAt`. Reports must match the trusted inventory exactly; qualifications may be absent and remain pending. Process timestamps are UTC, ordered and no later than validation time. A zero exit code is necessary but not sufficient.

The validator reads native TRX definitions/results/entries and per-case outcomes. It cross-checks assembly, method, execution ID, display identity, required methods, run/case times, all native counters and process result. It does not parse console summaries. DTDs/external entities are prohibited. Attachments, scripts and archive references in reports are never opened or executed. Command reports have exactly `schemaVersion`, `id`, `candidateSha256`, `exitCode`, `cases`, `passed`; they describe successful execution of the fixed native workflow command, not arbitrary executable content from the receipt.

JSON uses strict UTF-8 without a BOM, depth at most 32, required constructor fields, exact case-sensitive property names and no duplicate/unknown fields. Native TRX may retain its reporter's UTF-8 BOM. Inputs must be nonempty regular files beneath the supplied absolute root, with no symlink in the root's ancestry or report path, traversal, absolute path, drive/URL syntax or device input. Each JSON manifest is at most 1 MiB, each TRX 64 MiB, all reports 1 GiB, at most 32 reports and 250,000 case records total. Bounds reject rather than truncate. Inputs must be immutable during validation; the same-run workflow owns a fresh directory, and the parser never executes supplied code. Diagnostics contain only a bounded check ID and fixed reason, not raw bodies, paths or secrets.

## Producer and qualification trust

The expected producer comes independently from the trusted job. Its fixed origin is `islamu-ngo/Event-Control-Plane/.github/workflows/control-plane-candidate.yml@refs/heads/main`, repository `islamu-ngo/Event-Control-Plane`, ref `refs/heads/main`, environment `control-plane-qualification`, exact reviewed SHA, run ID and attempt. Receipt JSON cannot redefine these values. PR artifacts and other run/attempt/environment receipts are rejected.

Integrity is not proof that a restore occurred. A qualification must additionally match an independently trusted issuer's digest and contain `candidateSha256`, `kind: operational`, `observedAt`, `expiresAt`. It must be current and bound to these exact bytes. The production supplied-input adapter accepts **no external qualification issuer yet**; R14B must establish issuer/access/retention trust before any such evidence can be admitted. Pure parser tests inject synthetic trusted digests only to exercise the positive path. They are never release evidence. An `approved` flag in submitted JSON is an error.

A successful assessment reports `codeChecksComplete`, exact native counts, `pending` IDs and `readyForHumanAdmission`. Code checks can pass with specifically inventoried external opt-ins skipped, but those skips are pending and prevent readiness. Missing Q02/Q05 always prevents readiness. Even the pure validator's synthetic ready-for-human-admission outcome grants no runtime permission: R14A owns the same-policy isolated qualification boundary, and R14B alone owns protected production admission.

## Required independent evidence

No actual owner assignment or qualified sign-off is supplied by this change. The roles below remain responsibilities to assign; every row is pending until candidate-bound observations and accountable decisions exist.

| ID | Required producer/input | Accountable role; required slice |
|---|---|---|
| Q01 | Actual fresh/retained bootstrap, migrations and positive/negative effective privilege probes | Platform/Event/database; R02/R04/R14B |
| Q02 | Restore pre-erasure application bytes against later independent erasure authority; pre-traffic canaries and missing/stale-authority refusal | Data/recovery/Event; R05/R12A/R14B |
| Q03 | Real distinct-origin registration, onboarding, provider convergence, lost acknowledgement and ownership | Application/infrastructure/Event; R06/R07/R08/R14B |
| Q04 | Controlled transport attacks and both-direction renewal/revocation/crash qualification | Security/both maintainers; R06/R09A/R09B/R14B |
| Q05 | Actual captured CP bytes restored into new isolated resources with independent wrapping custody, authority reconciliation and measured RPO/RTO | Recovery/security/data; R03/R09/R12A/R14B |
| Q06 | Actual identity/MFA/Cerbos/proxy and accessible authenticated browser/circuit flows | Identity/security/accessibility; R10/R11/R14B |
| Q07 | Measured load/soak, bounded service resources and delivered/acknowledged alerts/incidents | Service/operations; R13/R14B |
| Q08 | Immutable candidate, dependency/SBOM/advisory/license review, observed CI settings, privacy/service/source-offer decisions | Release/security/privacy/maintainer/qualified adviser; R00/R12B/R14B |

All nineteen finding/mitigation pairs remain open in the [I-VSD review](../islamic-value-sensitive-design/workstreams/i-vsd-event-control-plane-production-readiness.md). No rights grant, legal clearance, moral certification, source-offer approval or stakeholder consent is inferred from CI.

## Verification and research

The P1 worst-break test was compiled and failed at its intended assertion before implementation (one failed, zero passed/skipped). The implemented validator then passed 45 synthetic cases, including altered candidate bytes, required-case absence, forged totals, hostile XML/JSON/paths, producer mismatch, stale recovery and complete synthetic evidence. These are parser results, not actual recovery. The exact SDK 10.0.301 was installed outside the repository; locked restore and a serialized Release solution build passed without dependency changes.

Primary guidance refreshed on 2026-10-22: [Microsoft Testing Platform report options](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-extensions-test-reports), [GitHub secure use](https://docs.github.com/en/actions/reference/security/secure-use) and [workflow dependency lockfiles](https://docs.github.com/en/actions/concepts/security/workflow-dependency-lockfiles). Installed TUnit 1.33.0/MTP 2.2.1 help confirms `--report-trx`, `--report-trx-filename`, `--results-directory`. Newer reporter filename placeholders are not assumed. Firecrawl and web search supplied primary sources; Anysearch/Context7 MCP tools were unavailable in this session.

## Trusted workflow and supplied-input use

[Candidate workflow](../.github/workflows/control-plane-candidate.yml) is manually dispatched with the reviewed full `expected_sha`. Before candidate checkout, a separate origin job verifies repository/workflow/ref/SHA and a protected ref, and reads the qualification environment's required reviewers, self-review prevention and protected-branch policy. That job alone has `actions: read` for the documented environment endpoint; the code job has `contents: read` only. Environment approval, complete required-check settings, administrator bypass controls, reviewer suitability and independent Q08 proof remain separate requirements. This change does not configure them. Private-repository reviewer controls also depend on the GitHub plan.

The native job checks a clean exact checkout, performs locked restore and one serialized Release build, collects fresh per-suite TRX/process results and command evidence, and runs required supplied-input validation. The existing contract check can rebuild API dependencies; Operations checks therefore execute copied built test/harness assemblies in an isolated same-commit source worktree. Their contract-generation output never rebuilds candidate binaries. Nested restores remain locked. No images are published or rebuilt, no production secret is supplied, and no PR/cross-run artifact is imported. The verifier's own report is downstream and excluded from its receipt.

The workflow derives CP source, lock-inventory and Cerbos-policy byte identities. Unavailable Event source/schema/images, approved effective configuration and migration lineages remain incomplete. It assembles JSON using native workflow tooling and emits an explicit non-admitting result. External PostgreSQL/Coolify/supplied-recovery opt-ins remain pending when absent; actual Q01–Q08 and owner decisions are never synthesized. Supplied-input validation accepts no externally issued Q-proof until R14B establishes producer trust.

The trusted job provides the absolute directory and independent GitHub/qualification metadata, then runs:

```sh
CONTROL_PLANE_REQUIRE_CANDIDATE_EVIDENCE=true dotnet test --project tests/Event.ControlPlane.Operations.Tests/Event.ControlPlane.Operations.Tests.csproj --configuration Release --no-build --treenode-filter '/*/*/CandidateEvidenceTests/*' --minimum-expected-tests 1
```

`CONTROL_PLANE_CANDIDATE_EVIDENCE` selects the actual directory. Missing input fails in required mode. Optional local invocation skips explicitly and proves nothing; when selected alone with `--minimum-expected-tests 1`, the native runner reports zero executed tests (exit 8). Required missing-input invocation was observed to fail with exit 2. Changing producer metadata or actual report bytes rejects supplied input rather than falling back to fixtures.

Observed repository settings on 2026-10-22: GitHub's protection endpoint returned **Branch not protected** for `main`; qualification environment lookup returned **404**. The workflows have not been pushed or remotely executed. Candidate execution therefore remains blocked until real owners configure and verify the controls. Existing unrelated prerequisite source changes must also be integrated into a clean reviewed candidate; these commits do not absorb them.

Local verification: each phase's serialized Release solution build passed with zero warnings/errors; native TRX options were checked against the installed runner; actionlint 1.7.12 passed both workflows; PowerShell 7.6.8 parsed every workflow block and exercised native XML case lookup. Final validator/adapter gate: **72 passed, zero failed/skipped**. Native execution floors exclude only explicitly optional methods; the strict validator still requires all inventoried case records, retaining permitted skips as pending. Real native reporter tests cover passing cases and an explicit skipped external case, alongside hostile synthetic evidence. No full provider matrix, browser flow, actual restore, load/soak or remote enforcement pass is claimed.

Action tags and full SHAs were verified against their official repositories: checkout v7.0.1, setup-dotnet v6.0.0, setup-node v7.1.0, upload-artifact v7.0.2 (Node 24 action runtimes). No new package or runtime dependency was added. [GitHub's environment API contract](https://docs.github.com/en/rest/deployments/environments#get-an-environment) establishes the read permission and returned review/branch-policy fields; omitted controls are not inferred.

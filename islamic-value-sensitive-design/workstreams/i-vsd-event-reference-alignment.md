<!-- ABOUTME: Records provider-controlled trust, ownership, consent, recovery and accessibility concerns for Event alignment. -->
<!-- ABOUTME: Provides a scoped planning review without claiming religious, legal, security or runtime certification. -->

# I-VSD — Event Reference Alignment

Last Updated: 2026-10-19 Europe/Brussels

## Review Metadata

- **Mode:** implementation review with bounded offline evidence; programme/runtime evidence incomplete.
- **Subject:** private Event Control Plane deployment and managed-administration alignment with current public Event.
- **Workstream:** `event-reference-alignment`.
- **Report kind:** workstream provider-responsibility review.
- **Report status:** `current`.
- **Disposition:** `plan-aligned`.
- **Reviewed input revision:** `ERA-2026-10-18-r3`; supersedes r1 mapping after the r2 split and full-programme approval.
- **Evidence cutoff:** 2026-10-19; local source, native compilation/tests and attempted provider verification, not a proven deployed installation or supplied-byte restore.
- **Supersedes:** none; historical technical work remains evidence of its own time, not this review's validation.
- **Review owner:** implementation owner; user approved full implementation, observed Red/Green and isolated disposable runtime checks. No staging/commits/pushes, production or retained-volume mutation/reset. Approval does not close findings.
- **Plan:** [implementation plan](../../dev/active/event-reference-alignment/event-reference-alignment-plan.md).
- **Tasks:** [execution ledger](../../dev/active/event-reference-alignment/event-reference-alignment-tasks.md).
- **Context:** [resume/evidence record](../../dev/active/event-reference-alignment/event-reference-alignment-context.md).

## Executive Summary

This product administers installations and authority that other people depend on. The material provider decisions are whether it preserves entrusted records and erasure authority, grants only consented administration, represents uncertain operations honestly, respects local ownership, protects sensitive evidence, and remains usable for authorized operators.

The plan maps these concerns to observable requirements and named implementation tasks. Its design disposition is **plan-aligned**, not “passed”: all six findings remain open until their implementation evidence exists. A documented checksum or independent provider fixture cannot establish recoverability. A private operator login cannot establish another installation's administrator consent. Preserving those distinctions is part of honest stewardship, not merely technical polish.

## Scope

Included: generated deployment bootstrap/authority topology, machine ingress and registration, tenant identity binding, idempotency, durable managed configuration/setup/provider/rotation/backup/upgrade workflows, CI/recovery evidence, privacy-safe observability, retention, accessible operator controls and portability.

Excluded: religious rulings, certification, licensing adjudication, commercial revenue terms, public event/ticket/payment behavior, lending, recommendation/ranking/moderation, AI decision systems, federation custody redesign and the separate Configurator product. This review does not infer those domains' acceptability from their absence here.

## Claim Boundary

This is a provider-controlled design/engineering review using trust (`amanah`), prevention of harm, justice/fairness, truthful representation, privacy/dignity and accountable consent as lenses. It is not a fatwa, legal opinion, security audit certification, proof of production readiness or declaration that the system is religiously compliant. Claims are bounded by inspected source and the active verification ledger. Native tests and isolated provider startup attempts ran; the full runtime gate failed/had skips. No successful deployed-installation, authenticated-browser, supplied-byte backup-restore or repository-settings proof exists.

Partial mitigations now have offline evidence: P01 prevents unsupported effects while preserving readback; P08 removes ambiguous customer fingerprints; P02 narrows static database credential ownership; P09 enters fresh inbound read activity; P10 makes bounded later-page targets reachable and rejects stale selector completions; P12 documents real authorization-dependency failures; P13 corrects verification fixtures and two vulnerable dependency pins. These do not close any of the six broader findings. The remaining programme work includes unimplemented capabilities, not only missing external inputs.

## Findings

### IVSD-F001 — Entrusted data and authority can be lost independently

- **Status / severity:** Open / Critical.
- **Claim:** Current deployment/backup assumptions can omit the real durable erasure authority or cross incompatible development migration lineage. Primary database integrity alone cannot preserve all entrusted state.
- **Principle / domain:** amanah, prevention of harm; data/identity authority and recovery.
- **Affected stakeholders:** installation owners, tenants, people whose data or erasure state is held, operators relying on backups.
- **Provider-controlled decision:** compile explicit supported authority topology and paired persistent inventory; refuse unsupported lineage and destructive reset without resource-bound authorization.
- **Evidence and validation:** private manifest builder uses obsolete erasure settings; Event's current topology is explicit and may default embedded. Native Operations `RecoverySetTests` prove artifact integrity, not actual restoration. Source findings, not an observed data-loss incident.
- **Mitigation:** IVSD-M001; S02/S06/S07/S23/S24; P01 partial refusal; P03/P14/P21/P22 retain authority, recovery and upgrade obligations. Managed Event recovery is distinct from CP recovery.
- **Owner / next validation:** deployment/recovery owner; prove topology and semantic backup contracts, then restore supplied bytes into isolated disposable targets. Missing backup input remains a blocker; no retained-volume reset is authorized.
- **Escalation:** user approval for any destructive target/reset; incident/data-protection expertise if real entrusted data is affected. No scholarly ruling asserted.

The relevant harm is silent loss of an authority that looks ancillary to the main database. Honest default rejection is preferable to a convenient image upgrade or “successful” backup that cannot preserve obligations attached to the data.

### IVSD-F002 — Administration must not exceed the entrusted scope

- **Status / severity:** Open / Critical.
- **Claim:** Conflating CP admission with Event administrator authority, passing management credentials through browser ingress, or broadening registration keys would grant power without a valid local authority relationship.
- **Principle / domain:** amanah, justice, accountable consent; authorization and delegation.
- **Affected stakeholders:** local administrators, tenants, directory identities, infrastructure owners and operators.
- **Provider-controlled decision:** separate machine ingress, retain browser sanitization, use directional credentials and explicit capability/audience/instance/owner/expiry/consent binding. Preserve wrong-owner non-disclosure and current long-lived authority.
- **Evidence and validation:** Event strips privileged browser headers; current registration/tenant DTOs still differ. P09 replaced detached polling with inbound read callbacks and passed component/module/protected-session tests; real browser proof is missing. API still fails closed; no demonstrated authorization bypass is claimed.
- **Mitigation:** IVSD-M002; S03–S05/S13b/S17/S20–S22; P04/P05/P09/P13/P17–P20 with current-source activation manifests.
- **Owner / next validation:** security/Application owner; negative owner/audience/replay/expiry/identity cases, crash-boundary rotation tests and explicit public capability publication.
- **Escalation:** security review before expanding any privileged capability; installation-owner consent before changing external identity resources.

Delegation must be narrow even when both products share an owner today. The system is intended to manage independently administered instances, so convenience cannot stand in for accountable permission.

### IVSD-F003 — Operational success must mean what it says

- **Status / severity:** Open / High.
- **Claim:** Reporting recovery or convergence without the relevant evidence invites operators to rely on a false assurance. Preparation, provider acceptance, matching state and actual readiness are different claims.
- **Principle / domain:** truthfulness, amanah; product claims, evidence and uncertainty.
- **Affected stakeholders:** operators, customers making deployment decisions, incident responders.
- **Provider-controlled decision:** distinct matching/drifted/unobservable and deployed/prepared/admin-verified/launched states; source/digest-bound proof; explicit blocked/unknown status; no certification-style badge.
- **Evidence and validation:** native recovery integrity tests do not establish supplied-set restoration; domains always add indeterminate observation. Existing operations docs acknowledge unexecuted release drills.
- **Mitigation:** IVSD-M003; S07/S08/S13/S18/S25/S26; P01 partial refusal with empty support set; P06/P13/P14/P15/P16/P23/P24 retain runtime evidence obligations.
- **Owner / next validation:** operations/UI/CI owner; assertions reject unrelated artifacts, missing evidence and empty/skipped suites, with truthful rendered status.
- **Escalation:** resolve skill/runtime-proof policy before any readiness claim; user explicitly approves any reduction in required proof.

Unknown is a useful product result, not a defect to hide with optimism. Implementation permission is now granted, but missing or failed runtime evidence cannot be “completed” through offline parser tests.

### IVSD-F004 — Local ownership and exit must remain meaningful

- **Status / severity:** Open / High.
- **Claim:** Remote configuration/provider/upgrade changes can override local decisions or create lock-in unless field ownership, portable records and consent survive failure and retry.
- **Principle / domain:** justice, non-coercion, amanah; ownership, portability and autonomy.
- **Affected stakeholders:** self-hosting administrators, infrastructure owners, tenants and future maintainers.
- **Provider-controlled decision:** Event-owned reviewed import semantics, expected revisions, explicit local consent, inspect/plan/apply/reconcile, portable manifests and complete recovery inventory. Never delete/reimport externally owned realms as repair.
- **Evidence and validation:** current public Event has portability/import/ownership planning patterns; new private orchestration is a proposed feature, not current proven support.
- **Mitigation:** IVSD-M004; S06/S19/S21/S23; P17/P19/P21/P22.
- **Owner / next validation:** managed-configuration/provider owner; conflicting local change, expired consent, stale preview and externally owned resource tests.
- **Escalation:** local administrator approval for ownership transfer or destructive resources; architecture review if independent self-hosting is weakened.

Portability does not require copying private product logic into public Event. It requires that public installations keep their own usable configuration, authority and backend semantics without a dependency on the private service.

### IVSD-F005 — Security-critical controls must be reachable and usable

- **Status / severity:** Open / High.
- **Claim:** First-page-only selection, lost validation paths, silent dirty navigation and inaccessible status/focus can prevent legitimate operators from controlling the correct target or understanding a rejection.
- **Principle / domain:** justice/fairness, prevention of harm, dignity; accessibility and operator agency.
- **Affected stakeholders:** keyboard/screen-reader users, operators with large fleets, mixed-direction identity users and people working through errors.
- **Provider-controlled decision:** bounded searchable paging, structured error association, safe input retention, unsaved-work warnings, honest locale fallback and existing house component accessibility.
- **Evidence and validation:** P10's shared selectors now reach beyond the former 20/50/100 limits with bounded reads and identity/cancellation/disposal fences; 12 selected cases and 91 characterization cases passed without skips. URL state and remaining page-level load behavior are unfinished. The adapter still flattens field paths and the UI ignores that collection. Browser/a11y conformance was not tested.
- **Mitigation:** IVSD-M005; S12/S15–S17/S27; P10/P11/P24.
- **Owner / next validation:** UI/accessibility owner; rendered behavior first, then separately approved real-browser/layout/assistive evidence. No claim of WCAG conformance from source review.
- **Escalation:** accessibility specialist/user feedback where behavior is ambiguous; explicit scope review before advertising translations or unsupported modes.

These are not cosmetic preferences. An inaccessible or unreachable control affects whose authority can practically be exercised, especially during recovery and revocation.

### IVSD-F006 — Diagnostic evidence must not become a second sensitive database

- **Status / severity:** Open / High.
- **Claim:** Traces, support exports, CI artifacts and backup/rotation receipts can disclose secrets or retain identities indefinitely if evidence collection is unbounded.
- **Principle / domain:** privacy/dignity, amanah, proportionality; collection, retention and operational insight.
- **Affected stakeholders:** identifiable users, administrators, credential owners, operators and incident responders.
- **Provider-controlled decision:** bounded interaction references, low-cardinality metrics, exporter-level canaries, least-privileged CI, explicit artifact access/retention/deletion, job-scoped provisioning credentials and read-only diagnostics.
- **Evidence and validation:** current provider telemetry already excludes URI/header/body/exception details and Svix instrumentation is substantial. No current secret leak is asserted. New workflows introduce additional evidence stores needing deliberate limits.
- **Mitigation:** IVSD-M006; S13b/S22/S23/S26; P13/P15/P20/P21.
- **Owner / next validation:** observability/security/recovery owner; whole exporter output and artifact ACL/retention tests, redacted doctor failure paths and sink-failure bounds.
- **Escalation:** privacy/security review when adding categories of personal data or retention beyond the approved operational need.

Masking a secret in console output is not equivalent to preventing its collection. Evidence should establish the necessary outcome without accumulating reusable authority or unnecessary identity history.

## Recommendations

| Mitigation | Required provider action | Acceptance boundary |
|---|---|---|
| IVSD-M001 | Preserve paired authorities and refuse unsupported/destructive transitions | actual supplied-set restore proof required before recoverability claim; offline safety contracts do not suffice |
| IVSD-M002 | Narrow directional/scoped authority and consent | owner/audience/instance/replay/expiry/identity/crash-boundary negatives pass |
| IVSD-M003 | Keep uncertainty and evidence provenance visible | no green success from missing, unrelated, skipped or preparation-only evidence |
| IVSD-M004 | Preserve local ownership and public portability | preview/revision/consent conflicts reject without overwrite or lock-in |
| IVSD-M005 | Make legitimate controls/error recovery usable | late-page reachability, field/error/focus/dirty-state behavior; separate browser proof remains blocked |
| IVSD-M006 | Minimize and protect operational evidence | secret-free bounded exports, protected artifacts, explicit retention and nonmutating diagnostics |

All mitigations are accepted **for implementation**, not validated as implemented. There is no accepted permanent harm or silent deferral in this review.

## Stakeholders

Local installation administrators retain authority over their configuration and external resources. CP operators need dependable, least-privileged control and accurate failure states. Tenants and data subjects need identity/data/erasure obligations preserved. Infrastructure and secret-authority owners need scoped access and revocation. Accessibility users need equivalent control. Maintainers/incident responders need evidence without inherited secret exposure. Public self-hosters need independent operation rather than a hidden private-service dependency.

## I-VSD Principles And Domains

Applicable: amanah/stewardship (F001–F004/F006), truthful representation (F003), prevention of harm (F001/F002/F005), justice and accountable consent (F002/F004/F005), privacy/dignity and proportionality (F006). These principles support concrete engineering choices; they do not establish a standalone religious ruling.

Not introduced: finance/payment terms, religious-content rulings, AI classification/recommendation, moderation/ranking, biomedical decisions. Reopen review if any becomes part of the implementation scope. No principle is used to override an individual's legitimate ownership or justify undisclosed monitoring.

## Validation Gaps

At this review refresh no product verification result is claimed. Roslyn/Razor diagnostics were unavailable; July test counts are historical. User resolved the Red/runtime permission conflict. Fresh non-skipped tests and actual provider/browser/image/exporter/alert/supplied-set restore evidence remain necessary; approval supplies none of it.

## Escalation Needed

User approved the programme and isolated verification; destructive retained-resource actions remain excluded. Security/installation authority: review new delegation/rotation/destructive operations before capability publication. Privacy/accessibility expertise: validate expanded evidence categories or complex assistive behavior. Qualified scholarly/legal review only for genuine disputed decisions; no licensing ruling or ownership certification is made.

## Evidence Reviewed

The plan's evidence log contains exact source locators: private manifest/bootstrap, registration/tenant adapter, canonical hashing, circuit polling, forms/selectors, API metadata, recovery scripts/test orchestration, current telemetry and production runbook; current Event secret/topology/managed DTO/BFF sanitization/configuration/ownership/provider/migration-lineage material. Reviewed public HEAD `ac6e6a123c1ab9b32c16ab00e50e813bea29272f`; private HEAD `707d0bdc2d25264d1b7b83b61f902282870f57d8` plus existing working-tree changes.

Official research is linked in plan Section 2.4: Microsoft Blazor, PostgreSQL, EF Core, GitHub workflow security, OWASP, WCAG and RFC guidance. It informs design and evidence expectations, not a claim that defaults or every example are appropriate for this private product. No third-party implementation code was copied.

## Missing Evidence

Task-owned implementation commits, exact new public capability schemas/receipts, usable published image tuple, fresh nonempty/non-skipped tests, actual provider/browser/restored-set evidence, artifact ACL/retention results, approved destructive reset record if used, and user/CTO approval. Every missing item is either an owning task prerequisite or an explicit execution blocker; none is inferred from a clean source tree.

## Context Inventory

**Product:** private fleet administration of public independently self-hostable Event. **Authority:** human CP operators, local Event administrators, scoped machine credentials, external provider/secret authorities. **Data:** owner/identity bindings, configuration plans, revisions/hashes, protected credentials, backup artifacts and bounded operational receipts. **Flows:** preview/approve/execute/reconcile, setup handoff, tenant creation, rotation, backup/upgrade and diagnosis. **Harms:** lost authority/data, overbroad privilege, false readiness, ownership override, exclusion, evidence leakage. **Constraints:** existing Clean Architecture/private UI patterns, provenance, no backward shims, no incidental deletion or public-to-private dependency.

## Common Overlooked Failures And Outcomes

- A database restores but its authority/keys do not: refuse usability/completeness claims rather than call it restored.
- A remote mutation succeeds before acknowledgement is lost: retain unknown/reconciling state rather than create a second tenant/key/resource.
- A prepared config is not administrator-verified/launched: expose the distinction and keep launch unavailable.
- A revoked operator remains in a long circuit: refresh authority and preserve authoritative API denial, never cache a privileged browser token.
- A local field is changed after preview: invalidate/re-preview instead of “repairing” it remotely.
- An accessibility or large-fleet user cannot reach the correct target: searchable paging, explicit identity and actionable errors are safety controls.
- A telemetry collector/CI artifact receives a secret: prevent collection at the boundary; masking a screen is insufficient.

## Review Lifecycle

Created 2026-10-16 for r1; refreshed 2026-10-18 for r3 activation. `current` means it reviews `ERA-2026-10-18-r3`; `plan-aligned` means material findings retain scenario/task mappings and explicit validation limits. All six findings remain open; refusal is not recovery/support/consent/accessibility certification.

Mark stale and refresh when scope, authority, consent, deletion, ownership, data collection/retention, accessibility policy or a mapped mitigation changes. On implementation evidence, update each finding individually with observed outcome/limits; do not erase its stable ID. Retain supersession history. Before release, reconcile all open findings and the runtime-proof blocker against actual source-bound evidence.

## Planning Handoff

Proceed through approved dependency-ready P01–P24 slices beginning with P01 refusal. Carry F001–F006/M001–M006 into implementation and update each only from its own evidence. The provider must not claim entrusted state is recoverable or privileged UI safe without actual corresponding evidence. No staging, commits/pushes or live-volume reset are authorized.

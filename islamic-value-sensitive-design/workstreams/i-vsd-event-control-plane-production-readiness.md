# Event Control Plane Production Readiness — Planning I-VSD Review

Last Updated: 2026-10-22 Europe/Brussels

## Review Metadata

- Mode: planning
- Subject: Event Control Plane deployment-v1 production readiness
- Workstream: event-control-plane-production-readiness
- Report kind: implementation-planning
- Report status: current (technical mapping revalidation only)
- Disposition: plan-aligned; all findings open
- Evidence cutoff: 2026-10-22
- Reviewed input: workstream triad revision `ECP-PR-2026-10-22-r1`, private HEAD `784e95f8de796d35872919d94fefdbd418e94ce5` plus the existing working tree, and public HEAD `ac6e6a123c1ab9b32c16ab00e50e813bea29272f`; source and planning evidence are distinguished below.
- Supersedes: none. The [production-readiness audit](../consultations/i-vsd-event-control-plane-production-readiness-audit.md) and [reference-alignment review](i-vsd-event-reference-alignment.md) retain their separate identities.

## Executive Summary

**Historical CTO revision notice (2026-10-22; mapping invalidation superseded by the r2 revalidation below):** this report's substantive review remains bound to `ECP-PR-2026-10-22-r1`. The triad is now `ECP-PR-2026-10-22-r2`: candidate evidence/CI is the active slice, required runtime obligations moved to an explicit backlog, isolated qualification policy moves earlier, and obsolete development-state compatibility work is removed. Task/mitigation mappings changed. Revalidate against r2 plan Section 9 and the required backlog before dependent implementation; do not treat the historical alignment statements below as current approval. All findings remain open; this notice is status invalidation, not a replacement moral or production review.

The proposed plan addresses the audit's nineteen findings while retaining its NO-GO decision until candidate-specific evidence exists. Operators should eventually be able to provision one verified Event combination, renew its authority, and recover entrusted state without reviving erased data or repeating an uncertain remote mutation. Correct implementation alone does not establish that the deployed service meets those duties.

The user confirmed the narrow first release during planning: invite-only, with one API/BFF hosting arrangement and one supported Event combination. The concrete design selects MultiTenant provisioning/onboarding; existing SingleTenant-only dedicated fulfillment stays unavailable. Broader administration, automatic upgrades, integrated backup orchestration, and high availability remain separate roadmap obligations. This prioritization does not cancel previously approved reference-alignment work or claim that a read-only console fulfills deployment v1.

Findings below retain the audit's `IVSD-F101`–`IVSD-F119` and `IVSD-M101`–`IVSD-M119` identities by explicit reference. They are inherited findings, not a second independent audit or newly numbered defects. All remain open. Planning alignment means that the plan assigns their mitigations, scenarios, and release gates; it does not supply stakeholder consent, production results, legal clearance, or religious certification.

## Scope

Included: source-bound deployment compatibility; database and secret authority; machine transport and registration; tenant identity; operation convergence; credential renewal; BFF authority and retention; operator accessibility; recovery, telemetry, CI, data responsibilities, and licensing release decisions.

Excluded: execution in this planning session; new product modules; payments or religious financial claims; broad managed administration; direct private access to Event business databases; changing the public product's independent self-hostability; re-creating the deleted reference-alignment plans.

## Claim Boundary

Evidence levels follow the audit: D = design/documentary; I = implementation traceability; S = stakeholder validation; O = operational validation; Q = qualified judgment. This session adds D/I evidence and primary-source research. It runs no product build, test, provider, browser, restore, or production action. An existing test file is not an observed pass. Accountable roles are responsibilities to assign, not invented approvals by named people.

## Findings

### IVSD-F101 / IVSD-M101 — Admit only a proved deployment combination

The compatibility policy currently refuses every provision/redeploy. Preserving that refusal protects customers from an unsupported deployment promise: Sidq and Amanah require observed outcomes to match advertised capability. The provider controls admission, including stale queued work. The plan proposes a closed compatibility record, revalidation at dispatch, and a separate production-admission decision. **Critical; confirmed refusal plus missing proof; open; D/I.** CTO/release owner must obtain startup, registration, authority, convergence, and recovery receipts for one exact tuple before admission. Scope expansion requires renewed review.

### IVSD-F102 / IVSD-M102 — Restrict the Control Plane database identity

The long-running API receives the PostgreSQL bootstrap identity. A compromise could exceed ordinary application rights. Amanah and La Darar require separate bootstrap, migration, and runtime authority with positive and negative privilege probes. **High; configuration defect; open; I.** Platform/security owns the grant contract and fresh/retained database verification; a startup problem must never be resolved by granting the API superuser rights.

### IVSD-F103 / IVSD-M103 — Create the managed Event runtime role safely

Separate names currently do not create the runtime login that the generated stack needs. Promise-keeping and Ihsan require a repeatable bootstrap owned by the selected deployment contract, including grants on subsequently migrated objects. **High; implementation gap; open; I.** Platform and public Event maintainers own bootstrap evidence. Public contract changes remain independent public contributions, with no private dependency introduced.

### IVSD-F104 / IVSD-M104 — Keep erased data erased after recovery

The private manifest emits obsolete authority settings while public Event binds `PrivacyErasure:Authority`. People whose information was erased cannot repair an incorrectly restored authority. Rights of People and La Darar require the selected external PostgreSQL authority to remain independently retained, correctly shared by participating processes, and replayed before traffic. **Critical; source-contract mismatch; open; I.** The data owner and Event maintainer must prove a pre-erasure application-backup restore against later authority state. Retention promises require privacy review; missing authority cannot cause fallback.

### IVSD-F105 / IVSD-M105 — Approve browser and machine destinations separately

Registration couples management origin to public origin; outbound checks do not establish the socket's destination. Entrusted credentials must reach only their approved receiver. Amanah requires separate origins and connection-time policy covering DNS, IPv4/IPv6, redirects, ports, and TLS. **High; authority-boundary gap; open; I.** Security/network owners approve legitimate private destinations and adversarial transport evidence. A blanket ban on all private targets would also harm legitimate self-hosters.

### IVSD-F106 / IVSD-M106 — Assign tenant authority using the current contract

The obsolete invitation body can fail or misrepresent who receives tenant authority. Adl and Amanah require exactly one supported administrator identity, a separate directory operator, owner checks, and stable replay semantics. **High; DTO mismatch; open; I.** Application/Event owners must prove the chosen external-identity path and reject unsupported local/invitation choices honestly. No administrator consent is inferred from machine registration.

### IVSD-F107 / IVSD-M107 — Distinguish success, drift, and missing observation

Unconditional indeterminate domain evidence prevents truthful completion. Operators need to know whether state is wrong or merely unobservable. Sidq requires reachable fully matching evidence and a distinct unavailable result; an uncertain dispatch must not be retried blindly. **High; confirmed control-flow defect; open; I.** Infrastructure owns provider contract/readback evidence, including removal of consumed bootstrap-only variables. Unsupported domain readback blocks that capability instead of being relabelled success.

### IVSD-F108 / IVSD-M108 — Separate wrapping-key custody from recovery bytes

File persistence does not itself encrypt Data Protection keys at rest. Credential/session holders depend on a boundary that backup readers cannot bypass merely by copying ciphertext and readable keys together. Amanah and avoiding Tajassus support certificate-based wrapping with separate custody for this hosting model. **High; configuration gap; open; D/I.** Security owns key rotation, missing-key refusal, and decrypt-after-restore evidence. Host compromise remains a residual risk; wrapping is not a claim to defeat an authorized compromised process.

### IVSD-F109 / IVSD-M109 — Renew both credential directions without losing authority

Public Event currently offers direct single-sided replacement, not an evidenced two-party renewal protocol. Long-lived customers need safe expiry and incident containment. Promise-keeping and La Darar require durable prepare/confirm/retire states, bounded overlap, proof of possession, crash reconciliation, and immediate compromise containment. **High; missing lifecycle; open; D/I.** Security and both maintainers own a public neutral protocol and private orchestration. A speculative manual sequence cannot close this finding. Public contribution and protocol review are implementation gates.

### IVSD-F110 / IVSD-M110 — Restore actual entrusted state

Checksums can prove that unusable bytes were copied correctly. Amanah requires restoring actual captured CP state into new isolated resources and recovering credentials, file intents, accepted operations, and publication identity. **Critical; missing operational evidence; open; D/I.** Recovery/data owners must measure RPO/RTO and separately qualify managed Event recovery. Original volumes and authority must remain untouched; restoring an older application database cannot revoke later erasure facts.

### IVSD-F111 / IVSD-M111 — Bind release claims to tested artifacts

There is no demonstrated complete enforced candidate gate. Sidq and Ihsan require exact toolchain/lock/schema/policy/image identities, non-skipped required tests, and protected promotion. **High; reproducibility/evidence gap; open; D/I.** Release/repository owners must prove both workflow behavior and actual required-check configuration. Passing a pull-request lane cannot substitute for privileged candidate qualification.

### IVSD-F112 / IVSD-M112 — Maintain the effective dependency set

Digest pinning freezes vulnerable bytes as readily as safe bytes. Amanah requires current package, OS-image, runtime, identity-provider, and license review against the actual candidate. **High; maintenance/evidence gap, not an asserted exploitable CVE; open; D/I.** Dependency/security owners must resolve applicable serious findings or record bounded exceptions with expiry. No version or exploit applicability is invented by this plan.

### IVSD-F113 / IVSD-M113 — Prove current operator authority

Existing fail-closed Cerbos and protected BFF patterns are strengths. Adl requires verifying them with the real realm, MFA policy, proxy, support scope, and active circuits, including denial during outages and last-owner recovery. **High; operational proof gap; open; I.** Identity/security owners obtain real-provider and browser evidence; no cached-allow or role-based UI substitute is accepted.

### IVSD-F114 / IVSD-M114 — Operate within measured service limits

Telemetry declarations do not establish delivered alerts or a responder. Promise-keeping and La Darar require measured queue/circuit/resource limits, end-to-end deadlines, privacy-safe exports, and exercised incident ownership. **High; operational proof gap; open; D/I.** Service owner approves service hours and measured targets. Proposed load/RPO/RTO figures remain qualification targets until measured and accepted.

### IVSD-F115 / IVSD-M115 — Make correction and uncertain outcomes usable

Flattened nested errors can prevent operators, especially assistive-technology users, from correcting sensitive forms. Adl and Ihsan require field-linked errors, a bounded accessible summary, safe retained input, and no replay after reconnect. **High; presentation defect plus missing browser proof; open; I.** UI/accessibility owners qualify the critical routes with representative keyboard and assistive use. WCAG 2.2 AA is the test target, not an asserted conformance certificate.

### IVSD-F116 / IVSD-M116 — Assign personal-data and incident duties

The provider controls collection, recipients, support exports, backups, and retention. Rights of People and avoiding Tajassus require a store-by-store register and workable rights/offboarding/incident procedures. **High; missing responsibility evidence, not a finding of illegality; open; D/I.** Privacy/service owners obtain stakeholder and qualified advice before admission. Religious affiliation sensitivity is assessed from actual data, not inferred for every record from the product name.

### IVSD-F117 / IVSD-M117 — Respect contributor and source rights

The repository's privacy does not establish proprietary rights in imported AGPL source. Amanah and Adl require preserved provenance/notices and candidate-specific licensing/source-offer disposition. **High; documented rights context requiring qualified interpretation; open; D/I.** Maintainer/counsel decides obligations and release mechanism; this report grants no rights and offers no relicensing decision.

### IVSD-F118 / IVSD-M118 — Bound abandoned-session retention safely

Expired ticket and lock paths can accumulate. Data minimization and Ihsan require bounded cleanup without unlinking a live lock and enabling concurrent refresh on another inode. **Medium; lifecycle gap; open; I.** BFF owner proves expiry/revocation/refresh races and disk bounds. The proposed plan fixes this rather than carrying an indefinite small-v1 exception.

### IVSD-F119 / IVSD-M119 — Keep operational instructions truthful

Obsolete authority vocabulary and links to deleted plans can mislead an incident responder. Sidq requires correcting owning runbooks alongside the behavior and distinguishing historic proof from candidate results. **Medium; confirmed drift, dangerous instructions release-blocking; open; D/I.** Documentation/release owners validate affected paths and commands. Existing deleted planning files are preserved as deleted; durable references replace fragile active-plan links.

## Recommendations

Preserve the existing layers, MediatR handlers, manual validators, entity-returning repositories, durable operation/lease records, transactional outbox, protected file intents, and HAL affordances. Change their contracts where the audit demonstrates a gap. Avoid a new workflow engine, shared abstraction package, broad provider matrix, or parallel legacy contract.

Use explicit launch gates for stakeholder, operational, and legal evidence. Ordinary implementation verification remains small; final candidate qualification must include real providers, actual restore bytes, and authenticated browser use. Reject compatibility bypasses, invented manual renewal, blanket runtime privilege, exactly-once webhook claims, and documentation-only recovery approval.

## Stakeholders

Partners/customers need truthful capabilities and support. Data subjects need confidential handling and erasure that survives restore. Tenant administrators need explicit authority and consent. Operators, including disabled users, need understandable corrections and uncertain-state handling. Responders need safe diagnostics and recoverable keys. Contributors/public self-hosters need preserved rights and independent builds. Provider owners need bounded authority and agreed network destinations.

Representation and sign-off have not been obtained by this planning session. Assign actual accountable people through the release record; role labels alone do not close a gate.

## I-VSD Principles And Domains

Strategic: a bounded honest service promise. Design: independent authority and accessible decisions. Technical: fail-closed contracts and durable intent. Operational: recoverability, revocation, observability, and patching. Governance: data, licensing, and incident accountability. Evaluation: candidate-bound proof and explicit invalidation. Amanah, Sidq, Adl, La Darar, Rights of People, avoiding Tajassus, promise-keeping, and Ihsan connect these domains to the concrete harms described above. No domain receives a production Pass here.

## Validation Gaps

No fresh-stack, retained-state, real-provider, authenticated-browser, actual restore, alert-delivery, load/soak, stakeholder, legal, or scholarly validation occurred. The audit's historical test totals are not new planning-session results. The graph's zero additional impact result was insufficient; source searches established the cross-layer blast radius.

## Escalation Needed

- Before dependent implementation: public maintainer agreement on a neutral renewal protocol and contributor prerequisites; any material change to the proposed deployment combination or responsibility model.
- Before release: named service/security/recovery/privacy owners, accepted operating envelope, actual source/license disposition, provider agreements where applicable, and independent go/no-go evidence.
- Qualified scholars only if a concrete religious-legal question arises. No such ruling is a prerequisite to writing this technical plan.

## Evidence Reviewed

- [Original readiness audit](../consultations/i-vsd-event-control-plane-production-readiness-audit.md), all nineteen findings, release recommendations, and evidence limitations.
- [Alignment follow-ups](../../dev/backlog/event-reference-alignment-follow-ups.md), including previously approved broader work and current partial completion.
- [Architecture](../../docs/ARCHITECTURE.md), [testing](../../docs/TESTING.md), [production operations](../../docs/PRODUCTION_OPERATIONS.md), [version compatibility](../../docs/VERSION_COMPATIBILITY.md), and [public/private boundary](../../docs/PUBLIC_PRIVATE_BOUNDARY.md).
- Current compatibility, stack builder, domain registration, provider observation, tenant DTO/adapter, Data Protection, BFF, recovery, and test owners recorded in the plan's evidence table.
- Public management DTOs, erasure topology/migration contract, and credential rotation handlers at the named public revision, inspected read-only.
- Primary Microsoft, PostgreSQL, OWASP, GitHub, Google SRE, W3C, Svix, and GNU sources recorded with retrieval date and implementation consequences in the plan's research register.
- `git ls-remote` matched both named branch heads on 2026-10-22. Both existing worktrees contain unrelated changes; remote equality is not a clean-tree attestation.
- Revalidated completed [plan](../../dev/active/event-control-plane-production-readiness/event-control-plane-production-readiness-plan.md), [tasks](../../dev/active/event-control-plane-production-readiness/event-control-plane-production-readiness-tasks.md), and [context](../../dev/active/event-control-plane-production-readiness/event-control-plane-production-readiness-context.md) at revision `ECP-PR-2026-10-22-r1`: 14 phases, 45 implementation tasks, 23 behavioral scenarios and all 19 inherited finding/mitigation pairs mapped. Planning link/whitespace and preservation checks passed; operational results remain absent.

## Missing Evidence

The complete candidate dossier, production inputs, actual recovery bytes, approved wrapping-key custody, live provider qualifications, branch-protection proof, measured capacity, and human/legal release decisions remain absent. No credential values or recovery material were accessed for planning.

## Context Inventory

Planning authority: requested public implementation-plan skill, private `AGENTS.md`, and RTK command guidance. Private repository conventions override public product assumptions: PostgreSQL-only CP persistence, private authorization on reads, current MediatR architecture, current branch, and existing test projects. Public rules apply directly to future public companion changes. The plan records adaptations rather than inventing projects or changing Git topology.

## Common Overlooked Failures And Outcomes

Rechecking eligibility only at preview misses stale queued work. A successful remote call with a lost response is not safe to repeat. Deleting a refresh-lock pathname while another process holds its inode can create two locks. A matching database dump with the wrong wrapping key cannot restore credentials. Renewed credentials must not become valid again from old backups after revocation. Provider masks are not evidence that secret values match. An image rebuild after qualification creates a different candidate. All are explicit plan scenarios or release stop conditions.

## Review Lifecycle

| Date | Previous | New | Trigger | Evidence |
|---|---|---|---|---|
| 2026-10-22 | none | draft / ready-for-planning | Shared evidence packet assembled | Audit plus current source and primary guidance |
| 2026-10-22 | draft / ready-for-planning | current / plan-aligned | Narrow scope confirmed; completed triad revalidated against every inherited finding/mitigation | `ECP-PR-2026-10-22-r1`; plan Section 9 and task acceptance/gates |
| 2026-10-22 | current / plan-aligned (r1) | stale / revalidation-required | CTO split active candidate-evidence/CI from required runtime work, changed mitigation owners and qualification/development-state sequencing | `ECP-PR-2026-10-22-r2`; plan Sections 0/9/14 and required follow-up backlog; no substantive reapproval claimed |

| 2026-10-22 | stale / revalidation-required (r2 mappings) | current / technical mappings revalidated | User requested implementation; reviewed all nineteen active/backlog mappings and qualification ordering before P1 | r2 Sections 5.11–5.12/9, required backlog and ADR-001; findings remain open |

## Planning Handoff

- Workstream: event-control-plane-production-readiness
- Status: current / r2 technical mappings revalidated; original source observations retain r1 evidence limits
- Reviewed input: completed triad `ECP-PR-2026-10-22-r1`, with the source evidence and limits listed above
- Findings and mitigations: inherited `IVSD-F101`–`IVSD-F119` → `IVSD-M101`–`IVSD-M119`
- Required plan mappings: every pair maps in plan Section 9 to named behavioral scenarios, tasks, and release evidence.
- Mapping validation: r1 had all `IVSD-F101`–`IVSD-F119` / `IVSD-M101`–`IVSD-M119` mapped. r2 technical review revalidated every pair with new active/backlog owners; no finding is marked resolved. CTO technical revisions are Applied & Aligned (2026-10-22), without granting I-VSD, implementation or deployment approval.
- Escalations required before: dependent public implementation and production release, as above.
- Refresh triggers: tuple/provider/topology change; altered consent/authority/retention; new browser secret exposure; changed renewal or recovery protocol; material task/mitigation rewrite; new source/schema/image/policy revision.

## r2 technical mapping revalidation — 2026-10-22

Revalidated the active r2 triad, plan Sections 5.11–5.12/9, required follow-up backlog and ADR-001 before P1 implementation. All nineteen F101–F119/M101–M119 pairs retain their harm, stakeholders and downstream closure obligations in the Section 9 table. P1–P3 contribute evidence integrity only; they cannot establish runtime recovery, current authority or admission. R14A precedes live qualification with the same environment/resource-bound policy; R14B alone owns admission. Removing obsolete development compatibility does not authorize resetting unknown/shared state or weaken post-launch recovery. Public renewal remains independently owned R09A before R09B.

This technical revalidation supersedes the stale r2 mapping notice, not the original source observations or their freshness limits. No finding is closed, no stakeholder/qualified judgment is supplied and production remains NO-GO. Implementation is now explicitly requested by the user; deployment is not authorized.

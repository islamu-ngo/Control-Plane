<!-- ABOUTME: Evidence-bound CTO and I-VSD audit of the first production Event Control Plane release. -->
<!-- ABOUTME: Separates verified implementation defects, missing operational proof, and safely deferred scope. -->

# Event Control Plane — Production Readiness And First-v1 CTO Audit

Last Updated: 2026-10-19 Europe/Brussels

**What this repo does:** Event Control Plane is the private operator console and API for managing partners, customers, Event instances, deployment operations, and outbound product webhooks. It combines an Interactive Server Blazor back end for the browser, a .NET API, PostgreSQL, durable workers, and integrations with Keycloak, Cerbos, Coolify, Svix, and public Event management contracts.

**Assumed load and duty of care:** An invite-only, operator-managed production service handling real partner/customer information, not an internal demonstration. For planning only, size the first qualification exercise for 10 simultaneous operators, 100 registered instances, and 1,000 customer records, with concurrent operations and provider outages; these are proposed test inputs, not measured capacity or an approved sales limit.

## Review Metadata

- Mode: standalone
- Subject: Event Control Plane
- Workstream: none; this audit informs, but does not replace, the reference-alignment programme
- Report kind: production-readiness-audit
- Report status: current
- Disposition: changes-required
- Evidence cutoff: 2026-10-19
- Reviewed input: private commit `784e95f8de796d35872919d94fefdbd418e94ce5` **plus the existing dirty working tree**, including untracked implementation files; public Event commit `ac6e6a123c1ab9b32c16ab00e50e813bea29272f`, clean when inspected
- Reviewed-tree fingerprint: `f48c980d080179788dc718075c52233dede7daaca786b87e124b34d4281b5442`; definition in Evidence Reviewed
- Supersedes: none; the [reference-alignment I-VSD review](../workstreams/i-vsd-event-reference-alignment.md) has a different report identity and remains separate

“Current” means this report matches the named evidence snapshot. It does **not** mean production approved, operationally validated, legally compliant, or religiously certified. Owner names below are accountable **roles to assign**, not people whose acceptance has been obtained.

## Executive Summary

### Decision: NO-GO for the agreed production v1

The repository has substantial, sensible engineering. It is not an empty prototype. Authentication boundaries, centralized fail-closed authorization, durable operations, explicit uncertain-effect handling, protected server-side sessions, and provider ownership boundaries are good foundations.

However, the core deployment product cannot currently deliver its promise: new Event provisioning and redeploy are deliberately refused because **there is no supported source/schema/immutable-image/migration/runtime tuple**. That refusal is correct. Removing it would expose unresolved database bootstrap, privacy-authority, registration, contract, and convergence problems rather than make the product ready.

There are also launch blockers independent of provisioning. The supplied production Compose deployment gives the long-running API the PostgreSQL bootstrap superuser identity. Recovery instructions and checksum tests do not establish that a real backup can be restored. No complete, pinned, non-skipped release gate, authenticated browser qualification, deployed alert exercise, or production capacity result was established in this review. Data Protection key persistence is configured without an explicit independent key-encryption mechanism. Licensing and personal-data operating responsibilities need accountable decisions before real users are admitted.

**Recommended minimum:** Ship one verified deployment combination, one bounded operator service model, one tested recovery path, and one evidence-bearing release pipeline. Defer broad managed administration, automatic upgrades, integrated backup orchestration, multiple provider combinations, and multi-replica hosting until their separate safety contracts work. Keep all unsupported mutations visibly unavailable.

An intentionally read-only inventory product could be a separate release decision. It would still need the applicable identity, database, secret, privacy, licensing, backup, browser, and operating gates. It would not satisfy the current deployment-v1 promise and must not be relabelled as doing so.

### Most important decisions

| Decision | Recommendation | Accountable role |
|---|---|---|
| First supported Event combination | Choose exactly one supported identity/hosting/storage/mail/authority combination; pin its images and source contract | CTO + Event maintainer |
| Deployment authority | Separate browser and machine origins; approve explicit egress destinations and least-privilege database identities | Security + platform lead |
| Safety of entrusted data | Prove authority durability and recovery from actual captured bytes before admission | Data owner + platform lead |
| First service envelope | Start with one API/BFF host arrangement and documented interruption behavior; no unproven high-availability claim | Service owner |
| Legal/product boundary | Obtain AGPL/source-offer and personal-data responsibility decisions; do not invent private ownership rights | Maintainer + qualified counsel |
| Release authorization | Require the gate dossier in Recommendations, not a percentage-complete estimate | Release owner + CTO |

### What was actually verified

| Check | Observed result | Meaning and limit |
|---|---|---|
| Exact pinned SDK restore | Blocked: SDK `10.0.301` is absent; only `10.0.302` is installed and roll-forward is disabled | Environment cannot execute the declared release toolchain; not proof that pinned CI fails |
| Supplemental locked solution restore through installed SDK DLL | Failed `NU1004`: Blazor implicit framework-assets dependency requested `10.0.10`, lock records `10.0.9` | Do not change locks merely to make this audit green; this is not a successful solution restore |
| Supplemental Application build/test | Build: 0 warnings/errors; **226 passed, 0 failed, 0 skipped** | Useful local behavior evidence, under the available SDK/runtime, not the full release gate |
| Supplemental Infrastructure build/test | Build: 0 warnings/errors; **82 passed, 0 failed, 1 skipped** of 83 | The real external Coolify probe was explicitly skipped because endpoint/token/team inputs were absent |
| JavaScript operation-refresh tests | **6 passed, 0 failed, 0 skipped** | Single-flight/cancellation/disposal module behavior, not authenticated browser/circuit proof |
| Public/private boundary tool | Passed; public sibling HEAD and literal status unchanged | Scoped architectural/source-boundary evidence, not licensing clearance |
| NuGet advisory query | 22 projects returned no reported vulnerable packages from the configured NuGet source | Not a container/OS/provider scan; no assurance against unpublished issues or incorrect image identity |
| AFT diagnostics | Partial; C# language server unavailable, some parsing incomplete | Do not interpret the displayed zero error count as a clean full compile |
| Docker/provider/browser/restore exercises | Not executed; configured Docker Desktop daemon socket is absent | No claim of successful startup, actual restore, real-provider recovery, or deployed UX |

The result is **not production ready**, with high confidence in that decision. There is insufficient evidence to calculate a credible launch date, uptime promise, or readiness percentage.

### Foundations to preserve, not rewrite

| Strength inspected | Why it matters | Boundary of this positive evidence |
|---|---|---|
| Closed authorization catalog, resource facts and Cerbos-only allow decision | Missing classification/context, wrong actor kind and unavailable policy do not become implicit permission | Source path inspected; candidate provider/ownership matrix still required [E15] |
| Explicit transaction ownership and unknown-commit outcome | Nested/concurrent work is refused; a commit exception is not casually treated as “nothing happened” | Correct pattern to retain; crash/recovery qualification remains necessary [E22] |
| Durable operations, leases, attempts and read-only reconciliation | An abandoned/ambiguous remote effect is not blindly retried | Preserve through contract fixes; supported completion evidence is incomplete [E03/E09/E22] |
| Protected server-side BFF ticket/token store, PKCE and opaque secure cookie | Browser does not need a private API bearer token or provider administrator session | Key custody and real circuit/revocation behavior still need proof [E10/E15/E20] |
| File-intent coordination and audited registration transaction | Protected-file/database association is treated as a crash-consistency problem, not a casual write order | Actual paired restore and credential lifecycle remain open [E06/E11/E12] |
| One-shot migrations, additive provider setup and private management metrics | Runtime workers do not need to become schema installers or replace externally owned providers | Runtime privilege, deployed topology and operating evidence still need correction/validation [E02/E16/E22] |
| Locked dependencies, generated-contract owner and public/private boundary tool | The repository already has the right owners for reproducibility and independent public self-hosting | Required CI/artifact/license decisions remain open [E01/E13/E19] |

## Scope

### Included

- Risk-based repository-wide review of architecture, entry points, deployment configuration, central package pins, operations/security/testing documentation, tests, and the active alignment backlog.
- Deep review of privileged paths: actor authorization, database transactions/migrations, deployment admission and dispatch, manifests, registration, protected credentials/sessions, provider readback, outbound HTTP, webhook retention/idempotency, and selected operator forms.
- Read-only comparison with current local public Event DTOs and privacy-authority configuration. The public checkout was not modified or imported.
- External primary-source research through **Anysearch MCP**, and documentation verification through **Context7** for ASP.NET Core Data Protection, EF Core production migrations, and Blazor/SignalR hosting.
- I-VSD review using the requested local [I-VSD skill](../../../Event/.agents/skills/i-vsd/SKILL.md), its report/evidence/context/governance resources, and the agreed production baseline.

### Excluded and protected

No implementation, deployment, production access, provider reconfiguration, live migration, retained-volume operation, secret inspection, staging, commit, push, or destructive recovery action was authorized or performed for this audit. Existing dirty source, deleted planning documents, and orchestration state were preserved. Ignored local build/test artifacts were produced by the stated checks.

This was not a file-by-file verification of every generated line, a penetration test, a complete public Event audit, a vendor infrastructure audit, or a review of unavailable organization/branch-protection settings. Existing test names and runbooks are evidence of intent until the relevant behavior is executed.

### System and trust boundaries

| Boundary | Main assets/authority | Failure that matters | Evidence/readiness |
|---|---|---|---|
| Browser → Blazor BFF | Opaque session, interactive circuit, operator input | Stale authority, token disclosure, replay, misleading action result | Strong server-side design; deployed browser proof missing |
| BFF/API → Keycloak/private operator/Cerbos | Identity, enrollment, roles, owner/resource facts, policy | One partner acts on another; disabled operator retains authority; outage becomes allow | Fail-closed application pipeline inspected; full real-provider release matrix not established |
| API/workers → PostgreSQL/protected files | Receipts, operations, audit, provider credentials | Overprivileged compromise, lost commit knowledge, DB/file split after crash/restore | Transaction/intent patterns exist; runtime DB privilege and recovery gates remain |
| API/workers → Coolify | Infrastructure-changing token and service identity | Wrong target, credential sent to wrong origin, duplicate destructive effect | Protected adapter and durable steps exist; egress/readback/completion gaps remain |
| CP ↔ managed Event | Directional credentials, registration, administration | Browser origin mistaken for machine API; obsolete body; broken rotation | Current contract mismatch and unsupported tuple |
| Event runtime → application/erasure/media state | Personal data and evidence of prior erasure | Restoring old data resurrects erased information | Current manifest disagrees with public authority contract |
| Outbox → Svix → consumer | Canonical event identity and payload | Duplicate effects, uncontrolled retry, excess retention | At-least-once delivery must remain explicit; not exactly-once |
| Operator → backup/telemetry/support | Recovery keys, evidence bundles, logs | Backup exists but cannot decrypt; secrets copied into support artifacts | Written inventory and telemetry exist; actual restore/export/privacy proof absent |

### Capability assessment

| Capability | Current classification | v1 decision |
|---|---|---|
| Partner/customer inventory and current CRUD | Implemented with local test coverage; not deployed-qualified | Include after access/browser/release gates |
| Operator enrollment/bootstrap/support | Substantial implementation; high-consequence runtime gate unproven here | Include only with provider/MFA/revocation/recovery evidence |
| New Event deployment/redeploy, including queued work | Intentionally disabled by compatibility policy | Enable one proven tuple only |
| Existing-instance reads/restart | Separate safety paths retained | Qualify explicitly; not automatically safe because provisioning is blocked |
| Registration and tenant onboarding | Implemented paths with current public-contract gaps | Repair and prove the chosen flow before use |
| Product webhooks | Durable Svix publication design | Include only with failure/replay/retention and consumer expectations documented |
| Managed configuration/delegation/provider provisioning/handoff | Broader alignment programme, not complete v1 evidence | Defer unless explicitly sold as launch functionality |
| Coordinated credential rotation | Not implemented as a two-party workflow | Need a proven supported lifecycle, possibly bounded manual procedure, before credentials age out |
| Managed Event backups/automatic upgrades | CP read evidence is not end-to-end execution | Defer UI automation; retain an external, owned, tested backup/maintenance procedure |
| High availability/multiple BFF replicas | Not qualified | Do not promise; avoid new distributed infrastructure for first launch |

## Claim Boundary

Findings distinguish **confirmed implementation**, **release-evidence gap**, **provider/infrastructure decision**, and **legal/governance question**. Severity describes consequence at the agreed production scope, not a CVSS score or proof that an exploit occurred. A launch blocker can be missing proof rather than a demonstrated software fault.

Validation levels used below:

- **D — design/documentary:** source contracts, configuration intent, primary guidance, or a documented gap.
- **I — implementation traceability:** an inspected code path and its callers/configuration; targeted executed tests strengthen only their exercised scope.
- **S — stakeholder validation:** accountable owner/user confirmation; not obtained by this audit beyond the user's release-baseline agreement.
- **O — operational validation:** an observed deployed/disposable-system exercise using the actual candidate artifacts and relevant data; absent for the release-critical drills.
- **Q — qualified judgment:** legal or scholarly interpretation; this audit does not supply it.

“Missing” means not present in the inspected tracked artifacts or not supplied/observed; it does not assert that an organization has no external process. Evidence is bounded to local source: the public observation itself says remote freshness was not verified. HTTP origin controls, key protection, and consent must be evaluated against the actual hosting boundary, not only configuration strings.

## Findings

### Must fix before the applicable first-v1 capability is admitted

All findings are **open**. IDs `IVSD-F101`–`IVSD-F119` are local to this audit and deliberately avoid confusing the existing workstream's six `IVSD-F001`–`IVSD-F006` findings. Mitigation IDs stay stable when plans or owners change.

### 1. No verified Event release can currently be provisioned — IVSD-F101

**Severity: Critical launch blocker. Claim: confirmed refusal plus missing compatibility evidence.**

- **What this is:** The principal product path creates or changes managed Event deployments. `EventCompatibilityPolicy.Evaluate()` currently always returns `event_compatibility_unproven`; the observation manifest contains an empty `supportedTuples` list. [E03]
- **Problem:** Direct, dedicated, queued/child provision and redeploy paths reach this gate. A deployment-v1 launch would offer an outcome the implementation intentionally cannot deliver; weakening the gate would put customers onto unresolved contracts.
- **Fix — IVSD-M101:** Keep refusal intact. Select one tuple tying public source, management schema, immutable images, migration lineage, effective configuration, startup, authority durability, registration, and convergence to successful evidence; admit only that tuple.
- **If we skip it:** Customers either cannot use the advertised core feature or become the first uncontrolled integration experiment.

**Acceptance:** Prove fresh startup and relevant retained-state transition on the exact tuple, then test supported admission, unsupported rejection, stale queued work, and readback after an uncertain prior dispatch. A source SHA, string `v1`, image tag, or generated schema alone is insufficient. Validation now: **D/I**, not O. Programme trace: P01/P23 and P02–P07 prerequisites.

### 2. The production API uses PostgreSQL's bootstrap superuser — IVSD-F102

**Severity: High security defect. Claim: confirmed deployment configuration.**

- **What this is:** `compose.production.yaml:51–53` initializes PostgreSQL with `CONTROL_PLANE_POSTGRES_USER`; lines 170 and 216 give that same identity to the migrator and long-running API. [E02]
- **Problem:** The official PostgreSQL image creates `POSTGRES_USER` as a superuser. A compromised API therefore has cluster-level authority, rather than only the application data rights it needs; merely choosing a different username does not change that behavior. [R05]
- **Fix — IVSD-M102:** Create a separate runtime login and schema-scoped grants, keep bootstrap/schema rights out of the API, and provide distinct migration/runtime connection settings. Retain the existing one-shot migration architecture.
- **If we skip it:** One application compromise can alter roles/schema or destroy data beyond its ordinary business authority.

**Acceptance:** On fresh and upgraded test databases, the API completes ordinary operations/advisory locks but cannot create roles, access unrelated schemas, or perform application DDL; migration still succeeds with the separate identity. Do not fix this by granting runtime superuser after a startup error. Validation: **I**, supported by primary provider/EF guidance, not a live privilege probe. [R02]

### 3. Managed Event role separation stops before role creation — IVSD-F103

**Severity: High functional/security blocker, contained by finding 1. Claim: confirmed manifest gap.**

- **What this is:** The Event manifest now correctly distinguishes runtime and migrator names/passwords and rejects equal values. It initializes PostgreSQL using the migrator identity, but emits no bootstrap step creating and granting the separate runtime identity. [E04]
- **Problem:** On a fresh database, the API is configured to authenticate as a role that the generated stack has not created. The existing operations documentation itself acknowledges the unproven bootstrap.
- **Fix — IVSD-M103:** Implement one idempotent, bounded role/schema bootstrap owned by the selected deployment contract, or use a separately provisioned database whose required grants are verified before dispatch. Keep the runtime/migrator split and fail incomplete preparation.
- **If we skip it:** Fresh Event instances fail startup, or an operator “fixes” them by collapsing back to a privileged shared login.

**Acceptance:** Start the actual generated stack on an empty volume, observe migration and API readiness, inspect runtime effective privileges, and repeat without resetting retained state. Credential values must not appear in fixtures, receipts, or logs. Validation: **I**, not O. Programme trace: P02.

### 4. Retained-erasure settings no longer address the public authority contract — IVSD-F104

**Severity: Critical data-protection blocker, contained for new provisioning by finding 1. Claim: confirmed source-contract mismatch; runtime outcome unverified.**

- **What this is:** The manifest emits `LocationPrivacy__ErasureDurability__Mode` and `ConnectionStrings__LocationPrivacyAuthority`, while current public Event binds `PrivacyErasure:Authority`, with topology values `EmbeddedSqlite`, `ExternalDatabase`, and `CoLocated`. [E04/E05]
- **Problem:** The generated separate authority PostgreSQL service is not connected through the current contract. Public Event defaults to embedded authority, while the generated API persistence shown is media-only; this does not establish a durable shared API/migrator authority. The obsolete key may be ignored rather than rejected, so a clean configuration parse is not assurance.
- **Fix — IVSD-M104:** Map one current authority topology exactly, mount/provision the authority for every participating process, and verify its independent retention/restore policy. Remove the obsolete manifest/runbook vocabulary once the supported contract replaces it.
- **If we skip it:** An operator can believe erasure survives restore when it does not; previously erased personal information may reappear after recovery.

**Acceptance:** Erase a canary, preserve the authority, restore an application backup from before erasure, and prove pre-traffic replay prevents resurrection; also test authority missing/unavailable, process restart, and backup incompleteness. Do not claim that every old key triggers public Event's explicit legacy-key exception: that exception names a different prefix. Validation: **I**, not O. Programme trace: P03/P21; existing workstream F001.

### 5. Machine management is coupled to the browser origin, without connection-time egress policy — IVSD-F105

**Severity: High authority-boundary defect. Claim: confirmed endpoint model and incomplete transport enforcement.**

- **What this is:** Registration derives `/api/management/` from `PublicEndpoint`; `ManagedEventInstance.Register` requires the same host and port. The browser endpoint and privileged machine endpoint therefore cannot be approved independently. [E06]
- **Problem:** A browser/BFF origin is not necessarily the machine API and may intentionally strip privileged headers. Reviewed outbound endpoint checks reject malformed URLs and redirects but do not bind approved destinations to resolved IPs at connection time; a permitted-looking operator-supplied endpoint remains a privileged network/credential destination.
- **Fix — IVSD-M105:** Introduce explicit approved public and management origins across domain/DTO/persistence/registration/client/tests. Enforce HTTPS, destination/port policy, DNS/IP validation at connection, and no redirects; allow legitimate private targets only through an explicit deployment allowlist, not a blanket private-network ban. [R07]
- **If we skip it:** Registration can target the wrong surface, or a privileged connector can reach an unintended service and send credentials there.

**Acceptance:** Test separate BFF/API origins, denied loopback/link-local/metadata targets, IPv4/IPv6 and DNS rebinding, allowed private provider destinations, wrong-host certificates, redirects, lost registration acknowledgement, single-use challenge consumption, and cleanup. No SSRF exploitation was performed or established. Validation: **I**, not O. Programme trace: P04.

### 6. Tenant onboarding still speaks an obsolete administrator contract — IVSD-F106

**Severity: High functional/authority blocker. Claim: confirmed private/public DTO mismatch.**

- **What this is:** The private Event management adapter normalizes an external-identity-or-`Invitation` administrator. Current public `ManagedTenantAdministratorDto` instead accepts exactly one external or local identity; the request also has a separate directory-operator identity. [E07/E08]
- **Problem:** Public DTOs disallow unmapped JSON members. The invitation branch cannot be accepted as the current administrator contract, and successful external-identity cases do not prove local/directory semantics.
- **Fix — IVSD-M106:** Consume one reviewed current contract, remove the obsolete invitation branch, preserve Event's authority/ownership checks, and update validation/UI/request hashing/replay/error handling together. Verify effective storage/mail/identity settings for the chosen tuple rather than enabling every advertised option.
- **If we skip it:** Customer onboarding fails late or assigns administrative responsibility differently from what the operator approved.

**Acceptance:** Exercise external and local cases actually supported at launch, invalid both/neither, directory-operator requirements, owner mismatch, identical replay and conflicting replay against a real candidate Event API. Generate a client only if its real consumer is adopted; no unused generated layer is needed. Validation: **I**, not O. Programme trace: P05/P07.

### 7. Deployment readback cannot report a fully matching provider state — IVSD-F107

**Severity: High completion blocker. Claim: confirmed control-flow consequence.**

- **What this is:** `CoolifyClient.Observation.cs:146` unconditionally adds `ServiceDomainsIndeterminate`. `CoolifyServiceStateObservation.MatchesDesiredState` requires no indeterminate evidence and zero drift codes; deployment `ReconcileObservedStateAsync` completes only when that property is true. [E09]
- **Problem:** Even otherwise identical service/placement/Compose/environment evidence cannot complete that deployment reconciliation path. Its caller maps the non-match to an `observed_state_drift` conflict, mixing unavailable evidence with actual wrong state.
- **Fix — IVSD-M107:** Use supported domain readback or model the unobservable component explicitly without asserting full convergence. Define lifecycle-specific expected environment so consumed registration-only variables are neither restored nor permanently counted as steady-state drift.
- **If we skip it:** Operations can remain failed/unfinishable despite successful provider work, encouraging unsafe retries or false manual success claims.

**Acceptance:** Demonstrate a reachable matching state, a real drift state, and an unavailable/indeterminate state with different outcomes; test consumed challenge variables and ensure uncertainty never repeats a provider mutation. This finding concerns the deployment/provider path, not every managed-instance reconciliation implementation. Validation: **I**. Programme trace: P06.

### 8. Persisted protection keys lack an explicit independent encryption boundary — IVSD-F108

**Severity: High secret-protection gap. Claim: confirmed application configuration; host protection unknown.**

- **What this is:** API and BFF persist ASP.NET Core Data Protection keys to files. No explicit certificate/KMS key-encryption configuration was found in the reviewed registration paths; protected credentials and sessions depend on these key rings. [E10]
- **Problem:** Microsoft documents that explicitly selecting a key repository disables automatic encryption at rest. File permissions are useful, but copying readable key-ring and ciphertext backups together can make the “protected” payloads recoverable by the same unauthorized reader. [R03]
- **Fix — IVSD-M108:** Add one supported independent wrapping-key mechanism, with restricted access and recoverable key identity, or demonstrate an equivalent independently controlled storage/backup boundary and approve its threat model. Keep keys out of images and ordinary support exports.
- **If we skip it:** Theft of a recovery set or host-readable key directory can disclose connector credentials and server-held sessions.

**Acceptance:** Inspect persisted XML for the expected encryption descriptor, restore/decrypt using the separately controlled wrapping key, fail closed without it, and test rotation/recovery without losing existing required credentials. Disk encryption alone does not protect against a process already allowed to read the mounted files; explicitly record that residual risk. Validation: **I/D**, host assurance missing.

### 9. Directional credentials have no proven supported renewal lifecycle — IVSD-F109

**Severity: High service-continuity/authority gap. Claim: documented missing coordinated workflow.**

- **What this is:** Registration establishes two distinct credential directions. The runbook explicitly says coordinated two-direction rotation is not implemented and warns that single-sided public rotation breaks trust. [E11]
- **Problem:** Real credentials expire, leak, or must be revoked. “Restore an old consistent backup” is not a normal renewal strategy and cannot be assumed safe after revocation or external provider changes.
- **Fix — IVSD-M109:** Before onboarding long-lived integrations, prove a supported two-party intent/confirm/revoke path or a bounded, explicitly owned manual re-registration/renewal procedure that preserves the last working authority until the new one is confirmed. Disable any UI promise of automated rotation until implemented.
- **If we skip it:** A predictable expiry or urgent secret incident becomes an unplanned outage or pressures an operator into unsafe authority replacement.

**Acceptance:** Exercise expiry lead time, compromised-key containment, bounded overlap, both directions, lost acknowledgement/crash, confirmation failure, and old-key revocation. A manual alternative is acceptable only with public Event support, bounded outage/ownership, and evidence—not a speculative sequence of API calls. Validation: **D/I**, not O. Programme trace: P20.

### 10. Recovery-set validation is not proof of recovery — IVSD-F110

**Severity: Critical release-evidence gap. Claim: explicit documentary/test limitation.**

- **What this is:** The recovery contract inventories PostgreSQL, API keys/credentials, BFF keys/sessions, policy artifacts, and release evidence. Current tests verify supplied-set structure/checksums and hostile paths; the runbook states they do not prove usable SQL/archives or an actual restore. [E12]
- **Problem:** A database dump can pass checksums yet be unusable, paired with the wrong keys, or inconsistent with file intents and accepted operations. No supplied recovery bytes were restored during this audit; a fresh fixture is not a substitute.
- **Fix — IVSD-M110:** Restore an actual captured, approved recovery set into isolated new resources, validate input digests and release compatibility, and exercise data/credential/operation canaries. Keep CP recovery separate from managed Event recovery and retained-erasure authority.
- **If we skip it:** The first real disaster may reveal that customer data, authority, or accepted work cannot be recovered together.

**Acceptance:** Prove canary records, protected credential decryption, policy identity, private operator state, file-intent recovery, outbox identity, and post-restore operation; measure RPO/RTO. Deliberately invalidate BFF sessions if that is the documented choice. Never attach source volumes or run destructive runbook commands against retained state for a test. Validation: **D/I**, no O. Programme trace: P14/P21.

### 11. There is no demonstrated reproducible, enforced release candidate — IVSD-F111

**Severity: High release-integrity blocker. Claim: observed gate failures and missing tracked automation/evidence.**

- **What this is:** Locked dependencies, deterministic contracts, nine native suites, image digests, and a boundary tool are defined. No tracked GitHub/GitLab/Azure/Jenkins pipeline was found by `git ls-files`; externally hosted pipelines and required-check settings were not available. [E01/E13]
- **Problem:** The pinned SDK cannot run in this environment, supplemental solution restore fails, real Coolify is skipped, and no full non-skipped release result exists here. Compose application images are locally built/tagged, which is not evidence of the immutable artifact that would be deployed.
- **Fix — IVSD-M111:** Create or identify one minimal trusted pipeline using the exact toolchain, all owned suites and required provider cases, deterministic generation checks, boundary/license/security checks, then build/push once and deploy those exact image digests. Protect secrets from untrusted PRs and verify required checks with authorized access.
- **If we skip it:** The tested source, generated contracts, deployed binaries, and rollback candidate may all differ while the release appears “green.”

**Acceptance:** Retain commit/dirty-state prohibition, source/schema hashes, SDK, policy version, test totals/skips, image manifest/platform digests, SBOM, scan results, and approvals in one release receipt. A skipped required provider case blocks promotion; optional experiments may skip if explicitly outside the supported matrix. Validation: **D/I**, not O. Programme trace: P13.

### 12. Security pins need a current advisory and effective-image review — IVSD-F112

**Severity: High maintenance/evidence gap. Claim: verified age/current guidance, not a proven exploitable CVE.**

- **What this is:** Central ASP.NET/EF packages are pinned to `10.0.8`, the installed runtime used here is `10.0.10`, and Keycloak is pinned to `26.5.2`. Microsoft lists .NET `10.0.13` as the current supported patch on its October 13 policy update; later Keycloak releases document security fixes. [E14/R01/R06]
- **Problem:** A successful NuGet advisory query does not assess OS layers, provider images, Keycloak, or the actual ASP.NET digest. A digest freezes bytes, including any old defects; it does not prove current security support.
- **Fix — IVSD-M112:** Resolve the effective versions in every selected image/package, review authoritative affected-version advisories, apply supported security updates in coherent slices, regenerate locks through the owner, and requalify behavior. Record exceptions with owner and expiry rather than blanket suppression.
- **If we skip it:** Known upstream fixes can remain absent from the production identity or runtime boundary without anyone consciously accepting the exposure.

**Acceptance:** Candidate-specific inventory and current NuGet/container/provider/license results, with justified disposition of every applicable serious issue. Do not claim a later Keycloak CVE affects `26.5.2` until its affected-version range is verified; no such exploit applicability was established here. Validation: **D/I**, no deployed scan. Programme trace: P13-dependencies.

### 13. Identity and authorization need candidate-specific, real-provider proof — IVSD-F113

**Severity: High security release-evidence gap. Claim: positive implementation with incomplete operational validation.**

- **What this is:** `AuthorizationBehavior` requires one catalog classification and resource contributor, loads ownership facts, and permits only Cerbos `Allow`; unavailable decisions fail closed. The BFF uses code+PKCE, an opaque cookie, protected server-held tokens, and current-authority checks. [E15]
- **Problem:** These strong mechanisms are not proof that the deployed realm/client/MFA/proxy/policy setup enforces them together. The additive Keycloak provisioner does not itself establish user MFA policy; a real production administrator may otherwise authenticate more weakly than the intended contract.
- **Fix — IVSD-M113:** Keep the architecture and qualify the exact candidate with real Keycloak, PostgreSQL, and Cerbos. Enforce operator MFA at the identity provider and test authority changes across active HTTP requests and live circuits.
- **If we skip it:** A misconfigured identity or policy deployment can undermine correct application checks, or lock legitimate owners out without a working recovery route.

**Acceptance:** Wrong partner/customer/instance IDs; disabled/pending operator; support scope/expiry; stale policy; Cerbos/Keycloak outage; session revocation/logout; refresh race; bootstrap proof expiry/single use; first/last-owner concurrency; offline last-owner recovery; trusted-proxy spoofing; antiforgery. Assert both denial and recovery without cached-allow/local fallback. Validation: **I**, not complete O. Programme trace: P04/P09/P12/P13/P24.

### 14. Instrumentation exists, but the service has no demonstrated operating envelope — IVSD-F114

**Severity: High operating-evidence gap. Claim: missing exercised alerts, capacity, and incident evidence.**

- **What this is:** Existing meters, traces, health checks, dependency gates, internal metrics port, and a documented alert catalogue provide a good starting point. API rate limits and timeouts are bounded, but rate partitions are process-local. [E16]
- **Problem:** A catalogue is not a firing alert with a responder. No measured fleet/circuit/queue capacity, failure export, resource budget, or end-to-end incident exercise was established; Blazor circuits also require a deliberate proxy/affinity strategy if replicas are added. [R04/R09]
- **Fix — IVSD-M114:** Reuse instrumentation, deploy a small alert/dashboard set with named responders, measure one explicit service envelope, and document interruption/backpressure behavior. Start single-host where appropriate instead of adding Kubernetes, Redis, or a second queue without a demonstrated need.
- **If we skip it:** Stuck leases, ambiguous effects, credential expiry, stale authority, outbox backlog, or a full disk may remain invisible until customers report them.

**Acceptance:** Trigger dependency/queue/lease/cleanup/credential/backup alerts and receive them; test collector failure and secret canaries in actual exported evidence; run outage/recovery and load/soak cases. Include a slow-response-body test: Event management uses `ResponseHeadersRead`, so its `HttpClient.Timeout` alone must not be assumed to bound subsequent body reads; enforce a total deadline if caller cancellation does not supply it. Validation: **D/I**, not O. Programme trace: P15.

### 15. Operator safety and accessibility are not yet release-qualified — IVSD-F115

**Severity: High user-safety/evidence gap. Claim: confirmed error-presentation loss plus missing browser validation.**

- **What this is:** The adapter flattens structured validation paths into an error-string list; the selected customer form displays the generic problem message rather than rendering those field errors. Existing P09/P10 work adds useful bounded refresh and later-page selector behavior. [E17]
- **Problem:** An operator cannot reliably locate the invalid nested field from generic feedback. Component/JavaScript tests do not prove real login, keyboard focus, screen-reader announcements, token absence, revocation, reconnect behavior, or prevention of repeated mutation in a live circuit.
- **Fix — IVSD-M115:** Preserve field paths through the result contract and house form components, provide a bounded accessible summary/focus target, retain safe failed input, and guard dirty navigation. Qualify the supported critical routes in an authenticated browser before adding more screens.
- **If we skip it:** People, especially keyboard/screen-reader users, can be blocked from correcting sensitive operations or mistake uncertain work for a safely repeatable action.

**Acceptance:** Customer create/detail, deployment preview/approval, operation result, registration/credential containment, enrollment and incident recovery flows; expired session mid-operation; reconnect without mutation replay; later-page selection; out-of-order requests; keyboard/focus/status/error behavior at 375/768/1280 widths. Use WCAG 2.2 AA as a test target, not an unearned conformance claim. [R10] Validation: **I**, not browser O/S. Programme trace: P09–P11/P24.

### 16. Personal-data, evidence-retention, and incident duties need an owned launch decision — IVSD-F116

**Severity: High governance/data-risk gap. Claim: missing scope-specific responsibility evidence, not a legal violation finding.**

- **What this is:** Partners, operators, customer references, audit trails, webhook payloads, support exports, backups, and Event-linked information create distinct data stores and recipients. Webhook terminal-payload retention is implemented at 30 days; that is not a policy for every store. [E18]
- **Problem:** No complete launch-specific data inventory, retention/deletion matrix, controller/processor allocation, incident contact/notice procedure, or stakeholder-approved service terms was supplied. Religious affiliation may be revealed by some data, but the product's name alone does not establish that every record is special-category data. [R12]
- **Fix — IVSD-M116:** Name an accountable privacy/service owner, map actual data and recipients, minimize collection, define lawful purposes and retention for each store, and obtain qualified applicability/contract advice. Ensure backup restoration, immutable audit needs, erasure authority, and support evidence do not contradict the stated deletion promise.
- **If we skip it:** People may face undisclosed disclosure, indefinite retention, unusable rights requests, or a mishandled security incident involving sensitive associations.

**Acceptance:** Reviewed data-flow/retention register, processor/provider agreements where applicable, notice/rights/offboarding procedure, support-export redaction test, and a breach tabletop. If GDPR applies, counsel must distinguish regulator-notification duties from communication to individuals; no universal “notify everybody in 72 hours” rule is assumed. Validation: **D/I** with **S/Q** outstanding. Programme trace: P15/P21; workstream F006.

### 17. The private/public business boundary needs an AGPL release decision — IVSD-F117

**Severity: High legal/product launch blocker. Claim: confirmed provenance/license context; legal scope requires counsel.**

- **What this is:** Imported public Control Plane source originates under AGPL-3.0-or-later. The agent contract explicitly says a technical move into a private repository does not establish proprietary ownership or relicensing. [E01/E19]
- **Problem:** A private repository is not itself a licensing violation, but neither is it permission to treat imported code as exclusively proprietary. AGPL section 13 addresses corresponding-source offers to remote users of a modified covered program; what constitutes covered/combined work and the required offer must be assessed for this release. [R11]
- **Fix — IVSD-M117:** Preserve notices/provenance, inventory covered files and dependencies, and obtain a written release disposition: obligations met, valid alternative rights obtained, or a separately reviewed replacement boundary. Keep the public product independently self-hostable.
- **If we skip it:** The first deployment can create an avoidable source-availability dispute, incompatible product promises, or unfair appropriation of contributor work.

**Acceptance:** Maintainer/counsel sign-off tied to the actual candidate, notices and source-offer mechanism where required, dependency-license inventory, and public/private boundary result. This audit grants no license, assigns no contributor rights, and does not recommend hiding, deleting notices, or inventing private terms. Validation: **D/I**, **Q** outstanding.

### Should fix; explicitly disposition before launch

### 18. Abandoned session files have no bounded cleanup lifecycle — IVSD-F118

**Severity: Medium resource/data-retention defect. Claim: confirmed file lifecycle in reviewed code.**

- **What this is:** `ProtectedTicketStore` removes expired tickets when retrieved. Refresh leases create `*.refresh.lock` files with `OpenOrCreate`; disposal closes the stream but does not remove the pathname. No scheduled ticket-store sweep was found. [E20]
- **Problem:** Expired sessions never revisited and historical lock files can accumulate across successive logins. This is unlikely to be the first small invite-only outage, but an absolute cookie lifetime is not a disk-retention limit.
- **Fix — IVSD-M118:** Add one bounded, ownership-safe expiry sweep with disk/age metrics, or a documented external maintenance task using the same safe locking contract. Preserve revocation safety and do not unlink a live lock in a way that allows two independent locks on different inodes.
- **If we skip it:** Disk and backup size grow with historical sessions, and expired protected material stays longer than users or operators expect.

**Acceptance:** Fake-time test for abandoned expiry, concurrent refresh and cleanup, revoked tombstone recovery, bounded batches, and large-directory behavior. An explicitly time-bounded small-v1 exception needs an owner, disk alert, expiry date, and cleanup procedure. Validation: **I**; no observed disk exhaustion.

### 19. Operations and planning documents contradict the current executable boundary — IVSD-F119

**Severity: Medium assurance/maintenance defect; dangerous instructions are launch-blocking. Claim: confirmed documentary drift.**

- **What this is:** `ARCHITECTURE.md:127` describes shell recovery validators/drills that are not the native test ownership described in current TESTING/PRODUCTION_OPERATIONS. Authority documentation still names the obsolete configuration. Backlog and prior I-VSD links reference planning files deleted in the pre-existing working tree. [E21]
- **Problem:** A responder cannot distinguish an executed recovery gate from a historic plan, and a future maintainer can reintroduce obsolete configuration by following authoritative-looking prose. Updating a date does not repair evidence lineage.
- **Fix — IVSD-M119:** Reconcile the affected owning pages only: current native commands, supported capability/refusal matrix, actual proof state, and durable decision links. Preserve the user's deleted planning work; do not recreate or overwrite it merely to make links pass.
- **If we skip it:** Operators spend incident time chasing nonexistent commands or act on an untrue recovery/authority promise.

**Acceptance:** All touched links/commands checked, no unsupported assurance language, owner/date/revision on release decisions, and separation of historical evidence from candidate results. Documentation that directs a destructive or incorrect operation must be corrected before admission even if broader cleanup is deferred. Validation: **D/I**. Programme trace: P24.

### I-VSD accountability and mitigation register

Every row has lifecycle **open**. Evidence and validation limits are in its numbered finding. “Provider decision” identifies what the service provider can change; responsibility is not shifted to an end user or a framework vendor. The owner must obtain the finding's acceptance evidence before changing its lifecycle.

| Finding → mitigation | Principle / domain | Affected stakeholder and provider-controlled decision | Accountable owner / next validation | Escalation boundary |
|---|---|---|---|---|
| F101 → M101 | Sidq, Amanah / strategic, evaluation | Partner/customer: what deployments the service claims to support | CTO + release owner / one complete tuple receipt | Product-scope agreement; no bypass accepted |
| F102 → M102 | Amanah, La Darar / technical | All stored-data subjects: runtime database privilege | Platform + security / actual positive and negative privilege probes | Security owner for residual infrastructure risk |
| F103 → M103 | Ihsan, promise-keeping / technical | Customer/operator: fresh role bootstrap and effective runtime credentials | Platform + Event maintainer / empty-volume startup | Public contract owner if bootstrap prerequisite changes |
| F104 → M104 | Rights of People, La Darar / technical, operational | Erased-data subjects: authority topology and restore order | Data owner + Event maintainer / pre-erasure-backup canary | Privacy/counsel for deletion and retention promises |
| F105 → M105 | Amanah, limited authority / design, technical | Operators and other network tenants: machine origin/egress trust | Security + API owner / adversarial endpoint and registration tests | Hosting/network owner approves legitimate private destinations |
| F106 → M106 | Adl, Amanah / design, technical | Tenant administrators: who receives authority | Event + CP application owners / current DTO/owner/replay cases | Stakeholder consent for actual administrator/directory choice |
| F107 → M107 | Sidq, Ihsan / technical, evaluation | Operator/customer: what counts as observed success | Infrastructure owner / reachable match, drift, unavailable cases | Provider contract owner where evidence is unavailable |
| F108 → M108 | Amanah, avoiding Tajassus / technical, operational | Credential/session holders: independent key and backup access | Security + platform / encrypted-key restore and denial | Security owner approves threat model and emergency access |
| F109 → M109 | Promise-keeping, La Darar / operational | Customer/operator: credential renewal and revocation | Security + Event maintainer / lost-ack renewal drill | Service owner accepts any bounded manual interruption |
| F110 → M110 | Amanah, La Darar / operational, evaluation | All customers: recoverability of accepted work and authority | Recovery owner / restore supplied bytes and canaries | Data owner approves RPO/data-loss envelope |
| F111 → M111 | Sidq, Ihsan / governance, evaluation | Users/maintainers: what artifact is tested and released | Release owner / enforced candidate dossier | Repository administrator for required-check settings |
| F112 → M112 | Amanah, Ihsan / operational, governance | Users: current supported security maintenance | Security + dependency owner / candidate advisories and inventory | Explicit owner/expiry for exceptions |
| F113 → M113 | Adl, limited authority / technical, evaluation | Operators/partners: enrollment, MFA, owner isolation and revocation | Identity + security / real-provider authority matrix | Realm owner and offline recovery custodian |
| F114 → M114 | La Darar, promise-keeping / operational | Customers/on-call staff: observable failures and honest service limits | Service owner / load, alert delivery, incident drill | Commercial owner for service-hours/SLO promises |
| F115 → M115 | Adl, Ihsan / design, evaluation | Disabled and nontechnical operators: usable error/authority controls | UI owner / browser, keyboard and assistive-tech evidence | Representative operator validation; accessibility specialist as needed |
| F116 → M116 | Rights of People, avoiding Tajassus / governance, operational | Data subjects/congregations/partners: collection, disclosure, retention | Privacy owner / inventory, rights and breach tabletop | Qualified counsel; religious sensitivity questions to qualified scholar |
| F117 → M117 | Amanah, Adl / governance, strategic | Contributors/public self-hosters: notices, source access and ownership claims | Maintainer + counsel / candidate-specific license disposition | Legal rights; no technical agent relicensing decision |
| F118 → M118 | Data minimization, Ihsan / operational | Session holders/operator: retention and disk cleanup | BFF owner / safe concurrent expiry test | Privacy owner if retention exception requested |
| F119 → M119 | Sidq, Ihsan / governance, evaluation | Maintainer/responder: truth of instructions and evidence links | Documentation/release owner / scoped command/link check | CTO if stale material is used to authorize a release |

There are no additional low-value style findings in this report. Generated clients and migration snapshots account for much apparent duplication; they are not an invitation to hand-edit generated code or delete historical migrations. Complexity is a navigation hint, not a defect by itself.

## Recommendations

### 1. Freeze the smallest honest v1 promise

Approve a one-page service contract before expanding implementation:

1. Invite-only named operators, mandatory MFA, assigned private roles, supported service hours and emergency contacts.
2. One explicitly supported Event tuple and one approved hosting arrangement. Unsupported combinations remain rejected in preview, API, HAL actions, and worker dispatch.
3. Customer/partner inventory, bounded deployment preview/approval and operation receipts, selected instance reads/restart, and webhook behavior only where the capability has passed its gate.
4. Manual but **supported and tested** maintenance/renewal/backup procedures where automation is deferred. A missing button is acceptable; missing data protection or a speculative procedure is not.
5. No exactly-once webhook promise, no automatic backup/upgrade promise, no general delegated Event administrator session, and no high-availability claim without evidence.

For money-related future capabilities, separate commercial attribution metadata from payments or financial/religious claims. No payment flow was part of this audit; any future zakat, donation, financing, or contractual religious ruling needs its own qualified review.

### 2. Deliver dependency-ordered release gates

This is a release recommendation, not a replacement implementation plan or permission to mutate production. Reinspect exact owners/callers/tests/config/generated outputs before each implementation slice; the user has no backward-compatibility constraint, so prefer one clean current contract over parallel legacy modes.

| Gate | Minimum work and dependencies | Exit evidence | Proposed accountable role |
|---|---|---|---|
| G0 — scope and accountability | Approve service envelope, supported candidate combination, legal/privacy owners, support/recovery responsibilities; resolve F116/F117 decision paths | Signed scope/data/license decisions; no unassigned launch blockers | CTO + service owner |
| G1 — reproducible candidate | Supply pinned SDK or coherently update the owner-controlled toolchain; establish trusted native CI, all suite ownership, deterministic generation/boundary and dependency checks | Clean candidate commit, locked restore/build, nine-suite totals with no required skips, immutable image/policy receipts | Release owner |
| G2 — safe effective runtime | Fix CP privilege split, Event role bootstrap, current secrets/database/authority/provider settings; preserve compatibility refusal | Fresh-stack startup, negative privilege probes, effective redacted configuration, authority restart canaries | Platform + Event maintainer |
| G3 — current remote contract | Split origins/egress controls, current tenant identities and scopes, one-use registration/cleanup, truthful convergence, supported credential lifecycle | Real candidate registration/onboarding/replay/lost-ack/rotation and match/drift/unavailable evidence | API + infrastructure + security |
| G4 — recovery and operating proof | Actual CP and applicable Event recovery sets; telemetry privacy, alerts, capacity, outage behavior and incident ownership | Supplied-byte restore, measured RPO/RTO, alert delivery and outage/load results, canary exports | Recovery + service owners |
| G5 — operator qualification | Preserve structured errors, safe async/page behavior, critical browser/authority/accessibility scenarios; current runbooks | Authenticated browser evidence, keyboard/assistive checks, no token exposure/mutation replay; checked instructions | UI + identity owners |
| G6 — release authorization | Assemble all evidence against the same exact tuple and artifacts; enable that tuple only; first isolated/canary deployment | Independent go/no-go review, approved release receipt, stop criteria, rollback/forward-recovery decision | CTO + release owner |

G1 can proceed alongside bounded contract work, and the legal/privacy decisions should start immediately. G4/G5 need a functioning candidate; G6 must not precede them. Calendar estimates would be false precision until one fresh-stack vertical slice passes and the provider/recovery inputs exist. Staff these as focused outcomes, not a simultaneous rewrite of every layer.

### 3. Retain one candidate evidence dossier

For each release, keep a redacted dossier containing:

- Source commit and clean-tree attestation; public contract/source revision and schema hash; generated-client/tool ownership.
- SDK, lock hashes, base/application/provider image digests and target architecture; package/container/license inventory; Cerbos policy version/digest.
- Selected capability tuple and refusal cases, migration lineage and allowed transition, effective configuration proof without secrets.
- Native build/test commands, totals and skips, provider inputs identified by opaque references, failure results and later reruns, and authorized required-check evidence.
- Registration/authority/privilege/convergence/renewal/browser receipts; no bearer tokens, secret files, plaintext recovery keys, customer payload dumps, or unrestricted screenshots.
- Backup input digest, inventory, key pairing, actual restore canaries, measured RPO/RTO, operator and timestamp.
- Alert/incident/load results, service limits, unresolved accepted risks with expiry, and human release authorization.

Store sensitive evidence separately with access control and retention; link to it by an opaque identifier. Do not put a backup or raw log corpus into Git to “prove” readiness. A new image, schema, policy bundle, public contract, authority topology, or secret-provider boundary invalidates the affected prior evidence.

### 4. Proposed service targets: approve, measure, then publish

These are starting acceptance proposals, **not existing capabilities or contractual promises**:

| Area | Candidate qualification target | Measurement / caveat |
|---|---|---|
| Interactive reads | p95 ≤ 1 second for ordinary warmed inventory/detail API reads within the agreed envelope | Measure API and BFF separately; report provider-dependent reads separately |
| Command acceptance | p95 ≤ 2 seconds to durable receipt for eligible asynchronous commands | Receipt means accepted, not remote effect completed; include concurrency/idempotency checks |
| Ready-work latency | p95 eligible work begins within 60 seconds when dependencies and capacity are healthy | Define queue age by ready state; distinguish provider outage and future-scheduled retries |
| Safety | No unapproved owner crossing, secret disclosure, duplicate ambiguous mutation, or erased-canary resurrection in qualification scenarios | Scenario evidence, not a statistical claim of zero future defects |
| Availability | Assess 99.5% over a 30-day window only after measuring the chosen operating model | Dependency and maintenance accounting must be explicit; low-traffic synthetics supplement request ratios |
| Recovery | Proposed RPO ≤ 1 hour and RTO ≤ 4 hours for CP authoritative state | Data owner must accept the actual loss/interruption envelope; choose a backup method that can meet it and prove it |
| Security maintenance | Same-day triage of a relevant critical advisory; a documented emergency patch/containment path | Severity/exploitability decides action; no unowned indefinite exception |
| Evidence retention | Separate short-lived support/debug evidence from legally justified audit/recovery retention | Actual durations need the F116 register and provider contracts |

At minimum alert on: failed/overdue backup; restore incompatibility; DB/disk saturation; unhealthy private dependencies; oldest eligible operation/outbox age; lease/heartbeat failure; unresolved uncertain effects; credential expiry/cleanup debt; stale authority; and unexpected authorization failures. Route to a real responder and test receipt. Use bounded labels, not customer IDs, arbitrary URLs, secret values, or exception text as metric dimensions. For low-volume v1, use simple symptom alerts plus synthetic checks before elaborate burn-rate rules. [R09]

### 5. Failure and abuse qualification matrix

| Scenario | Required invariant | Proof owner |
|---|---|---|
| Duplicate submit, reconnect, stale page, worker lease loss | Same durable identity/replay result; no second remote mutation | Application + UI |
| Provider accepts request then connection drops | Record uncertainty; reconcile known identity; do not blind retry | Infrastructure + operations |
| Svix retry/restart beyond uncertainty horizon | Preserve event/webhook identity; obey provider idempotency horizon; consumer deduplicates | Webhook owner |
| DB commit outcome unknown | Preserve ambiguity; no assumption that cancellation/exception means no commit | Persistence + application |
| Crash between credential file write and DB association | Intent recovery never silently replaces authority or leaks plaintext | Security + persistence |
| Wrong owner/disabled role/support expiry while circuit lives | Refuse current action without leaking another owner's existence/data | Identity + API + UI |
| DNS changes after validation, redirect, slow body, oversized response | No credential redirect or unintended destination; bounded body/deadline/resource use | Infrastructure |
| Missing authority after restart/restore | No traffic with an unproved erasure/replay domain | Event maintainer + recovery |
| Collector/provider outage and recovery | No secret-bearing log fallback, cached allow, local substitute, or uncontrolled retry | Service owner |
| Corrupt/incomplete backup, key missing, policy/schema mismatch | Refuse before traffic or mutation; retain original recovery evidence | Recovery owner |

Svix's documented successful-request idempotency cache is **up to 12 hours**, and deliveries are at least once. Existing code's bounded ambiguity design must be preserved; do not extend its guarantee to unbounded exactly-once delivery. [R08]

### 6. First deployment, stop criteria, and rollback

**Before deployment:** Obtain explicit execution authorization, resolve all applicable Must-fix findings, approve narrow exceptions for Should-fix items, verify backup/restore inputs and wrapping-key access, pin candidate digests, confirm DNS/TLS/proxy trust and private management ports, and assign a primary/backup responder. Record who can stop workers, revoke authority, restore state, and communicate with partners.

**Canary sequence:** Use an isolated non-customer environment first; then admit one explicitly consenting pilot partner/instance within the supported tuple. Verify login/MFA/private authority, customer action, deployment/registration/readback, webhook identity, backup and incident signals. Observe an agreed period that includes a real backup cycle and provider-recovery exercise; duration is an owner decision based on evidence, not an arbitrary “24 hours means safe” rule.

**Stop admission immediately** for wrong-owner access, unredacted secrets, unknown authority topology, erased-canary resurrection, unsupported image/lineage, duplicate ambiguous mutation, persistent indeterminate completion presented as success, failed restore, missing mandatory alerts, or inability to revoke/contain credentials. Stop new work without erasing receipts; preserve evidence and reconcile previously accepted effects.

**Rollback distinction:** Reverting an application image is safe only when its database, policy and contract compatibility is established. A database downgrade or replay of an old backup can erase accepted operations or resurrect personal data. For irreversible schema/authority transitions, use approved forward recovery or restore the full compatible set in isolation, preserving current authority and external-effect reconciliation; never infer that `docker compose down -v` or an older tag is a valid rollback.

**After admission:** Review queue/lease/authority/backup/expiry signals daily during the pilot, security updates on a named schedule, access/support grants periodically, and a restore drill after material state-contract changes. Keep offboarding/export and emergency contact instructions available to the partner.

### 7. Scope traceability to the existing P01–P24 programme

This audit does not silently cancel the user's existing programme approval. It distinguishes the first release gate from the broader roadmap; any deferral needs an explicit scope decision and honest product wording.

| Existing scope | Audit disposition for narrow deployment v1 |
|---|---|
| P01 / P23 | Preserve completed offline refusal; one fully proved supported tuple is mandatory before enabling mutation |
| P02 / P03 | Mandatory effective bootstrap, separated authority and durability, not just string snapshots |
| P04 / P05 / P06 / P07 | Mandatory for the exact enabled registration/onboarding/provider combination; other combinations remain unavailable |
| P08 | Existing offline fingerprint fix is positive evidence; retain API replay/conflict qualification |
| P09 / P10 / P11 / P12 | Qualify critical live routes and current authority; field errors and safe asynchronous behavior matter more than more screens |
| P13 | Mandatory exact native suite/CI/artifact/security/license gate; dependency updates remain separate coherent changes |
| P14 | Mandatory real CP recovery proof using supplied bytes |
| P15 | Mandatory bounded operations/alerts/export/load evidence; a rich “doctor” UI/CLI can wait if support has a safe tested read-only procedure |
| P16 / P17 / P18 / P19 | Defer broad configuration/delegation/handoff/provider automation unless included in launch promises; never substitute registration for administrator consent |
| P20 | Credential lifecycle is mandatory; full UI automation can defer only with a proven supported alternative |
| P21 | Managed data recovery is mandatory if hosted Event holds real data; CP-integrated backup orchestration may defer to an owned tested external procedure |
| P22 | Automatic upgrade execution can defer; supported patching/maintenance, compatibility and recovery cannot |
| P24 | Critical browser/accessibility/culture safety and truthful current runbooks are mandatory; broader UI polish/localization is not |

### Rejected alternatives

- **Remove the compatibility guard to demonstrate progress:** Rejected. It turns a truthful refusal into an unsafe false capability.
- **Treat passing targeted tests or backup checksums as production proof:** Rejected. They do not exercise the deployed trust/recovery boundary.
- **Require every P16–P22 automation feature before any v1:** Rejected for the narrow recommendation. A supported manual procedure can satisfy a bounded duty; imaginary manual recovery cannot.
- **Rewrite architecture, replace the house UI, introduce Kubernetes/Redis/a new workflow engine:** Rejected. Existing layers and durable operations are sufficient foundations; additional systems create new release obligations without fixing current contracts.
- **Run all roles as superuser or persist plaintext as a startup workaround:** Rejected. It sacrifices a trust boundary to hide a bootstrap defect.
- **Freeze old security versions because every image is digest-pinned:** Rejected. Reproducibility and current security maintenance are separate requirements.
- **Provide both legacy and current Event contracts indefinitely:** Rejected. Development has no backward-compatibility requirement; one clean, source-bound supported contract is smaller and safer.
- **Declare the private repository proprietary by notice alone:** Rejected. Ownership and license obligations require actual rights and qualified review.
- **Claim all religious-context data is legally special-category, or declare a fatwa/compliance certificate:** Rejected. Applicability and qualified judgments depend on facts outside this technical audit.

## Stakeholders

| Stakeholder | Legitimate interest / foreseeable harm | Required representation or evidence |
|---|---|---|
| Partners and customer organizations | Reliable service, correct ownership, portability, informed limits | Pilot acceptance, service contract, support/offboarding path |
| Individuals whose data appears in Event/CP/evidence | Confidentiality, minimal retention, deletion that survives recovery | Data inventory, authority canaries, rights and incident procedures |
| Tenant administrators/local owners | No unsolicited takeover or broad delegated authority | Correct identity contract, explicit scoped consent, revocation |
| Operators including disabled/assistive-tech users | Clear results, usable errors, current authority, safe recovery | Real browser/keyboard/assistive validation with representative operators |
| On-call/recovery staff | Actionable redacted diagnostics and realistic duties | Alert/restore tabletop, least-privilege emergency procedure, backup staffing |
| Public maintainers/contributors/self-hosters | Preserved rights/notices, independent public build | Provenance, licensing disposition, public/private boundary checks |
| Provider/hosting owners | Bounded privileges, no unrelated realm/resource mutation | Approved origins/grants, additive provisioning, provider responsibility map |
| Organization leadership | Honest product claims and known accepted risks | Candidate dossier and explicit go/no-go, not a moral/readiness score |

No affected-user interview, accessibility participant session, counsel opinion, or scholarly ruling was obtained. The user's agreement establishes the review baseline, not consent on behalf of every stakeholder.

## I-VSD Principles And Domains

The review applies the requested framework as provider-responsibility reasoning, not as decorative approval language:

- **Amanah — entrusted responsibility:** Protect customer data, authority, credentials, backups, and contributor rights. A provider remains responsible for its topology and operating choices even when frameworks supply the primitives.
- **Sidq — truthfulness:** Distinguish prepared, dispatched, observed, healthy, restorable, and production-approved states. Do not turn no evidence into “pass,” and do not call at-least-once delivery exactly once.
- **Adl — justice:** Enforce owner/resource boundaries fairly, preserve local administrator authority, and ensure security controls remain usable to people with disabilities.
- **La Darar — avoid harm:** Prevent data resurrection, privileged-network misuse, unsafe retries, destructive rollback, and predictable credential expiry failures.
- **Rights of People and avoiding Tajassus:** Minimize personal information and support evidence; preserve actual deletion/notice duties and avoid unnecessary surveillance through telemetry.
- **Promise-keeping and Ihsan:** Commit only to a service the operator can maintain and recover; use correct current contracts and small, complete engineering changes rather than broad unproved feature coverage.

| Domain | Practical judgment | Status |
|---|---|---|
| Strategic | Narrow the release to a truthful supported promise and a responsible ownership/licensing model | Concern; accountable decisions required |
| Design | Separate browser/machine authority, consent and result states; make safety controls accessible | Concern; current endpoint and UI gaps |
| Technical | Retain fail-closed authorization/durable intent patterns; fix bootstrap/contracts/key boundary | Concern; inspected strengths do not close defects |
| Operational | Restore actual state, renew credentials, respond to alerts and patch safely | Concern; operational validation missing |
| Governance | Assign data/license/release duties, support terms, evidence retention and exceptions | Concern; stakeholder/qualified decisions outstanding |
| Evaluation | Require candidate-specific tests, provider/browser/restore exercises and lifecycle refresh | Concern; no complete release dossier |

No domain is marked “Pass” for the production scope. Religious questions about balancing rights, retention necessity, financial claims, or institution-specific commitments require a qualified scholar when they become concrete; technical reasoning here does not issue a religious ruling.

## Validation Gaps

| Gap | Why current evidence is insufficient | Next bounded action |
|---|---|---|
| Exact SDK/full solution | Missing SDK and supplemental assets-lock mismatch | Run the owner-controlled pinned toolchain in an isolated build environment; do not edit locks to hide the failure |
| Docker/provider topology | No usable configured daemon | Obtain an authorized disposable runtime; do not start/change the user's host daemon implicitly |
| Real public compatibility | Local source and schema observation, empty tuple | Publish/identify exact candidate images/lineage, then qualify selected tuple |
| Management transport | Syntactic URL/redirect controls, not resolved-destination proof | Endpoint policy and hostile connection tests plus approved deployment destinations |
| Actual effective privileges/config | Source shows intent/mismatch, no running SQL/settings proof | Empty-volume startup and redacted effective-runtime/negative privilege probes |
| Erasure/recovery | No retained-state canary/actual restored bytes | Isolated approved backup capture/restore with companion authority and keys |
| Identity/MFA/policy | Source and local unit/adapter checks | Candidate real-provider matrix and realm-policy evidence |
| Live BFF/operator experience | Module/component tests only | Authenticated browser, revocation/reconnect, keyboard/assistive evidence |
| Operational telemetry/load | Instrumentation and catalogue | Deploy alerts, inject bounded failures, inspect exported canaries, measure envelope |
| Security/license applicability | NuGet query only; no effective image/advisory/legal determination | Candidate inventory/scans and qualified license disposition |
| Stakeholder validation | Operator/data subject/service owner commitments not supplied | Assign owners and validate consequences/terms with representatives |

## Escalation Needed

1. **CTO/service owner:** Approve the narrow product/service envelope, pilot limits, acceptance targets, responders and risk process. Technical safeguards cannot authorize changing commercial claims.
2. **Security/identity/hosting owners:** Approve machine origins/egress, runtime grants, wrapping-key custody, MFA, emergency access, provider authority and incident containment.
3. **Data protection/legal counsel:** Determine jurisdictions, controller/processor roles, sensitive-data applicability, notices/agreements/retention, breach duties and cross-border/provider arrangements. Brussels timestamps alone establish none of these legal facts.
4. **Maintainer/licensing counsel:** Resolve the actual AGPL-covered release and corresponding-source obligations while preserving notices, contributor rights, and independent public self-hostability.
5. **Qualified Islamic scholar, when applicable:** Review concrete disputed moral/religious trade-offs or future financial/religious product claims. No blanket religious certification is implied or requested from a code test.
6. **Representative operators/accessibility reviewer:** Validate safe correction, authority changes, focus/status behavior and error recovery in the actual supported interface.

Escalation is not a waiver. A launch-blocking legal, privacy, or technical issue stays open until its accountable decision and evidence exist.

## Evidence Reviewed

### Snapshot and preservation

Private HEAD was `784e95f8de796d35872919d94fefdbd418e94ce5`; public HEAD was `ac6e6a123c1ab9b32c16ab00e50e813bea29272f`. The private checkout already had extensive modified/untracked implementation/tests/docs and three deleted planning files. Those changes were treated as user work, not audit output.

The reviewed-tree fingerprint is SHA-256 of canonical JSON mapping each sorted tracked/nonignored untracked path to its content SHA-256 (or `missing`), excluding the subsequently created audit report and review index. The snapshot covered 1,060 paths. The tracked working-tree diff against HEAD had SHA-256 `b3fe157103f17c09443581e0d9628e85b00d41d9def6011d0aac9e4a8d1f1bb0`. This identifies the dirty input more precisely than naming HEAD alone; it is not an immutable release artifact or proof of remote freshness. A local baseline was retained outside the repository for preservation verification.

### Repository locators

Code links are relative to this report. Line locators describe the reviewed snapshot and may move after implementation.

| ID | Evidence and important locators |
|---|---|
| E01 | [AGENTS.md](../../AGENTS.md), [README](../../README.md), [solution](../../Event.ControlPlane.slnx), [build properties](../../Directory.Build.props), [global SDK pin](../../global.json); tracked CI-path query and literal git status/HEAD checks |
| E02 | [Production Compose](../../compose.production.yaml): PostgreSQL 47–72, migration 159–196, API 198–264, BFF 266–307; runtime/migrator shared login 170/216 |
| E03 | [Compatibility policy](../../src/Event.ControlPlane.Application/Features/Deployments/EventCompatibilityPolicy.cs): 8–16; [observation manifest](../../docs/provenance/event-management-reference.json): 30–40; [version contract](../../docs/VERSION_COMPATIBILITY.md); caller inspection across ActivePartnerDeploymentAccess, preview, managed-instance query/commands and operation processor |
| E04 | [EventStackManifestBuilder](../../src/Event.ControlPlane.Infrastructure/Provisioning/EventStackManifestBuilder.cs): secret/role checks 25–77, PostgreSQL 245–285, API/media/UI mounts 305–372, database 404–418, obsolete authority 421–431, optional settings 434–462 |
| E05 | Public [PrivacyErasureDurabilityOptions](../../../Event/src/Explore.Application/Configuration/PrivacyErasureDurabilityOptions.cs): section/default/topologies 7–22 and legacy validation 77–87; [embedded authority factory](../../../Event/src/Explore.Persistence/Privacy/ErasureAuthority/EmbeddedPrivacyErasureAuthorityDbContextFactory.cs); public persistence/configuration source observation |
| E06 | [Registration completion handler](../../src/Event.ControlPlane.Application/Features/ManagedInstances/Handlers/Commands/CompleteManagedInstanceRegistrationCommandHandler.cs): derived URI 52/178/455, scopes/lifetimes 308–349, transaction and credential intents; [ManagedEventInstance](../../src/Event.ControlPlane.Domain/Deployments/ManagedEventInstance.cs): 137–147; [infrastructure HTTP registration](../../src/Event.ControlPlane.Infrastructure/InfrastructureServicesRegistration.cs): 139–215; [Coolify endpoint parser](../../src/Event.ControlPlane.Infrastructure/Coolify/CoolifyEndpoint.cs) |
| E07 | [EventManagementClient](../../src/Event.ControlPlane.Infrastructure/EventManagement/EventManagementClient.cs): tenant normalization 867–1024, protected directional credential 1265–1309, headers/body path 1339–1374 |
| E08 | Public [ManagedTenantProvisioningDtos](../../../Event/src/Explore.Application/DTOs/Management/ManagedTenantProvisioningDtos.cs): unknown-member handling, directory operator 1–18, administrator external/local choices 28–50 |
| E09 | [Coolify observation](../../src/Event.ControlPlane.Infrastructure/Coolify/CoolifyClient.Observation.cs): 17–202 and exact environment 222–277; [observation result](../../src/Event.ControlPlane.Application/Infrastructure/CoolifyServiceStateObservation.cs); [deployment reconciliation](../../src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.Steps.cs): 531–587; managed-instance path inspected separately |
| E10 | [Infrastructure services](../../src/Event.ControlPlane.Infrastructure/InfrastructureServicesRegistration.cs): Data Protection persistence 42–44/101; [BFF auth configuration](../../src/Event.ControlPlane.Blazor/Authentication/ControlPlaneAuthenticationExtensions.cs): 45–56 and cookie/OIDC setup; protected stores and recovery inventory |
| E11 | [Production operations](../../docs/PRODUCTION_OPERATIONS.md): directional credential lifecycle 589–602; registration/domain/protected-intent paths and credential crash-harness/test structure |
| E12 | [Recovery-set contract](../../deploy/backup/control-plane-recovery-set.json); [production operations](../../docs/PRODUCTION_OPERATIONS.md): state inventory 350–360, backup 376–428, restore 430–499 and limitation 499; [Operations tests](../../tests/Event.ControlPlane.Operations.Tests/) including supplied-set validation ownership |
| E13 | [Testing contract](../../docs/TESTING.md), [contract build owner](../../build/Contracts.proj), [boundary tool](../../tools/Event.ControlPlane.Boundary/), [API Dockerfile](../../src/Event.ControlPlane.API/Dockerfile), [BFF Dockerfile](../../src/Event.ControlPlane.Blazor/Dockerfile); actual command results in the check ledger |
| E14 | [Central packages](../../Directory.Packages.props), [dependency/image pins](../../deploy/versions/mandatory-dependencies.json), [compatibility policy](../../docs/VERSION_COMPATIBILITY.md), NuGet JSON advisory result |
| E15 | [AuthorizationBehavior](../../src/Event.ControlPlane.Application/Behaviors/AuthorizationBehavior.cs): 23–115; resource-fact/catalog/policy mapping; [BFF authentication](../../src/Event.ControlPlane.Blazor/Authentication/ControlPlaneAuthenticationExtensions.cs); [API entry](../../src/Event.ControlPlane.API/Program.cs); [BFF entry](../../src/Event.ControlPlane.Blazor/Program.cs); operator/bootstrap/offline-recovery documented and test owners mapped |
| E16 | [API platform](../../src/Event.ControlPlane.API/Platform/ControlPlaneApiPlatformExtensions.cs): timeouts/rate partitions/pipeline; [telemetry](../../src/Event.ControlPlane.Application/Observability/ControlPlaneTelemetry.cs); [ServiceDefaults](../../src/Event.ControlPlane.ServiceDefaults/); [operations catalogue/drills](../../docs/PRODUCTION_OPERATIONS.md): 696–744 |
| E17 | [API adapter](../../src/Event.ControlPlane.Blazor/Services/FleetControlPlaneApiAdapter.cs): validation errors 692–724; [result contract](../../src/Event.ControlPlane.Client/Contracts/ControlPlaneResult.cs): 39–45; [customer form](../../src/Event.ControlPlane.Client/Pages/Customers/ControlPlaneCustomersPage.razor): 24–74/262–266; [refresh module](../../src/Event.ControlPlane.Client/wwwroot/js/operation-refresh.js), its [executed tests](../../tests/Event.ControlPlane.Migration.CharacterizationTests/operation-refresh.test.mjs), later-page selector and tests |
| E18 | [Webhook publication processor](../../src/Event.ControlPlane.Application/Webhooks/OutboundWebhookPublicationProcessor.cs): retention 23, purge 75–123; [Svix adapter](../../src/Event.ControlPlane.Infrastructure/Webhooks/SvixMessagePublisher.cs); [webhook operations](../../docs/SVIX_WEBHOOK_OPERATIONS.md), [security documentation](../../docs/SECURITY.md) |
| E19 | [Notice](../../NOTICE.md), [public/private boundary](../../docs/PUBLIC_PRIVATE_BOUNDARY.md), [provenance directory](../../docs/provenance/), public [LICENSE](../../../Event/LICENSE), root agent contract |
| E20 | [ProtectedTicketStore](../../src/Event.ControlPlane.Blazor/Authentication/ProtectedTicketStore.cs): access-time expiry, 462–515 lock acquisition, 658 lock path, 805–811 disposal; repository-wide ticket-store/cleanup reference search |
| E21 | [Architecture](../../docs/ARCHITECTURE.md): 127–135, [current follow-ups](../../dev/backlog/event-reference-alignment-follow-ups.md): 8/13–18 and P01–P24, [prior I-VSD workstream](../workstreams/i-vsd-event-reference-alignment.md), current native testing/operations docs and existing deleted-plan status |
| E22 | [Unit of work](../../src/Event.ControlPlane.Persistence/Repositories/ControlPlaneUnitOfWork.cs): 45–140; [persistence registration](../../src/Event.ControlPlane.Persistence/PersistenceServicesRegistration.cs); [migration worker](../../src/Event.ControlPlane.MigrationService/DatabaseMigrationWorker.cs): bounded readiness/advisory lock/one-shot migrations; [durable processor](../../src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.cs): 185–366 |

One-level/multilevel call relationships were used to trace the compatibility gate and operation paths. Some C# callgraph edges resolved by name only; their relevant source branches/configuration were inspected rather than treating approximate edges as proof. No claim rests on dead-code or generated-duplication counts.

### Executed local checks

Native commands were run without output filters. Supplemental invocations used the installed SDK DLL explicitly to avoid editing `global.json` or locks:

```text
dotnet restore Event.ControlPlane.slnx --locked-mode
  BLOCKED: exact SDK 10.0.301 absent

dotnet /usr/share/dotnet/sdk/10.0.302/dotnet.dll restore Event.ControlPlane.slnx --locked-mode
  FAILED: NU1004 implicit Blazor framework-assets mismatch (10.0.9 vs 10.0.10)

dotnet /usr/share/dotnet/sdk/10.0.302/dotnet.dll build tests/Event.ControlPlane.Application.UnitTests/Event.ControlPlane.Application.UnitTests.csproj -c Release --no-restore -m:1
dotnet tests/Event.ControlPlane.Application.UnitTests/bin/Release/net10.0/Event.ControlPlane.Application.UnitTests.dll --maximum-parallel-tests 1
  BUILD PASSED; 226 passed / 0 failed / 0 skipped, runtime 10.0.10

dotnet /usr/share/dotnet/sdk/10.0.302/dotnet.dll build tests/Event.ControlPlane.Infrastructure.IntegrationTests/Event.ControlPlane.Infrastructure.IntegrationTests.csproj -c Release --no-restore -m:1
dotnet tests/Event.ControlPlane.Infrastructure.IntegrationTests/bin/Release/net10.0/Event.ControlPlane.Infrastructure.IntegrationTests.dll --maximum-parallel-tests 1
  BUILD PASSED; 82 passed / 0 failed / 1 explicit external-Coolify skip

node --test tests/Event.ControlPlane.Migration.CharacterizationTests/operation-refresh.test.mjs
  6 passed / 0 failed / 0 skipped

dotnet /usr/share/dotnet/sdk/10.0.302/dotnet.dll build tools/Event.ControlPlane.Boundary/Event.ControlPlane.Boundary.csproj -c Release --no-restore -m:1
dotnet tools/Event.ControlPlane.Boundary/bin/Release/net10.0/Event.ControlPlane.Boundary.dll --root . --public-root ../Event
  PASSED; public sibling HEAD and literal status unchanged

dotnet /usr/share/dotnet/sdk/10.0.302/dotnet.dll list Event.ControlPlane.slnx package --vulnerable --include-transitive --no-restore --format json
  SUCCESSFUL QUERY: 22 projects; no reported vulnerabilities from configured NuGet source
```

These results deliberately remain separate. They are not a single successful full-solution run. A failed exploratory invocation using a nonexistent `Infrastructure.UnitTests` path produced no test evidence; the correct existing Infrastructure.IntegrationTests project was then built and run as recorded. No generated-contract write target, restore drill, or production command was executed.

### External evidence and documentation research

All sources below were sought through Anysearch MCP; relevant primary pages were extracted where available. Context7 supplied targeted current framework documentation for R02–R04. Sources were accessed for this review on 2026-10-19. Search/extraction failures are not silently treated as full-document review.

| ID | Primary source | What it supports / limit |
|---|---|---|
| R01 | [Microsoft .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) | October 13 update lists .NET 10 patch 10.0.13 and latest-patch support expectations; not a scan of the pinned runtime digest |
| R02 | [EF Core production migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying) — Context7 `/dotnet/entityframework.docs` | Controlled production migrations and separation of schema privileges from runtime access; existing migration locking is not dismissed |
| R03 | [ASP.NET Core Data Protection configuration](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0) and [defaults](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/default-settings?view=aspnetcore-10.0) — Context7 `/dotnet/aspnetcore.docs` | Explicit repository disables automatic at-rest encryption; durable key persistence and independent protection/recovery |
| R04 | [ASP.NET Core Blazor hosting/deployment](https://learn.microsoft.com/en-us/aspnet/core/blazor/host-and-deploy/?view=aspnetcore-10.0) and [SignalR scaling](https://learn.microsoft.com/en-us/aspnet/core/signalr/scale?view=aspnetcore-10.0) — Context7 `/dotnet/aspnetcore.docs` | Circuit/process affinity and proxy/scaling obligations; not a reason to demand multi-replica v1 |
| R05 | [Official PostgreSQL image](https://hub.docker.com/_/postgres) and [PostgreSQL initdb](https://www.postgresql.org/docs/current/app-initdb.html) | POSTGRES_USER/bootstrap user is superuser; initialization semantics apply to fresh data directory |
| R06 | [Keycloak 26.5.2 release](https://www.keycloak.org/2026/01/keycloak-2652-released) and [26.6.2 security-fix release](https://www.keycloak.org/2026/05/keycloak-2662-released) | Older pin and subsequent documented security fixes; affected-version applicability was not established for every advisory |
| R07 | [OWASP SSRF Prevention Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Request_Forgery_Prevention_Cheat_Sheet.html) | Approved destinations, DNS/IP validation/rebinding and redirect controls; policy must account for intentional private infrastructure |
| R08 | [Svix idempotency](https://docs.svix.com/idempotency) | Successful POST result caching up to 12 hours, at-least-once delivery and webhook identity deduplication |
| R09 | [Google SRE: alerting on SLOs](https://sre.google/workbook/alerting-on-slos/) | Actionable user-impact/burn-rate reasoning and low-traffic caveats; not evidence current alerts fire |
| R10 | [W3C WCAG 2.2](https://www.w3.org/TR/WCAG22/) and [quick reference](https://www.w3.org/WAI/WCAG22/quickref/) | Error identification, status messages, keyboard/focus as qualification targets; search evidence only where extraction failed, no full conformance assessment |
| R11 | [GNU AGPL v3](https://www.gnu.org/licenses/agpl-3.0.en.html), section 13 | Actual remote-interaction corresponding-source text; legal applicability/combined-work rights require qualified assessment |
| R12 | [EDPB data protection basics](https://www.edpb.europa.eu/sme/learn-the-basics/data-protection-basics_en) | Data minimization, retention, applicability criteria, and data revealing religious beliefs; not an organization-specific legal conclusion |
| R13 | [OWASP ASVS project](https://owasp.org/projects/asvs) | Risk-based security verification checklist; recommend a scoped Level 2 review, not an ASVS certification or claim every requirement was audited |
| R14 | [CISA software bill of materials](https://www.cisa.gov/topics/information-communications-technology-supply-chain-security/sbom) | Candidate software inventory/traceability recommendation, not a claim of a universally applicable regulatory mandate |

Anysearch research also located the EU GDPR text and regulator breach guidance. Full EUR-Lex and W3C extraction attempts failed in this environment; no article-by-article legal assessment or full WCAG document review is claimed. Primary EDPB guidance was successfully extracted for the bounded privacy observations. No external query included repository secrets or private source payloads.

## Missing Evidence

The release owner should request artifacts, not verbal “done” answers:

1. One supported Event tuple with immutable image/platform digests, public contract hash, migration lineage and all required runtime receipts.
2. Exact-SDK full solution restore/build and all nine current suites, with real required PostgreSQL/policy/Keycloak/Coolify/Svix cases nonempty and non-skipped.
3. Enforced CI/required-check configuration and a candidate-specific security/container/license inventory.
4. Actual CP backup bytes plus approved isolated restore evidence; applicable Event/authority backup and erasure canaries separately.
5. Deployed privilege, wrapping-key, egress/proxy, MFA, role/revocation, emergency recovery and credential-renewal evidence.
6. Authenticated browser/accessibility evidence and representative operator acceptance.
7. Exported telemetry privacy canaries, delivered alerts, measured resource/queue/circuit envelope, outage and incident results.
8. Named service/data/security/recovery owners, accepted RPO/RTO and service terms, privacy/rights/retention decisions, and a candidate-specific AGPL disposition.
9. Current release/runbook decision links independent of the deleted planning triad.

## Context Inventory

| Context | State and effect on this review |
|---|---|
| User intent | Extensive strict Senior CTO audit, external research, I-VSD, and enterprise-grade proposal; report-only execution |
| Agreed launch baseline | Invite-only operated service with real partner/customer data; no backward-compatibility constraint during development |
| Agent/architecture boundary | Private implementation home; public Event remains independently self-hostable and has no private reference |
| Provenance/license | Existing public-source import and AGPL obligations preserved; no new source copy or private license terms |
| Active implementation | Extensive existing dirty work, including a new fail-closed compatibility gate and refresh/selector/fingerprint work, evaluated as current input |
| Planning records | `dev/active` alignment triad already deleted; current backlog and previous I-VSD refer to it, so links cannot serve as an executable current plan |
| Previous moral review | Separate reference-alignment report has six open obligation families; this audit cross-maps but does not close or supersede them |
| Local verification limits | Missing exact SDK and Docker daemon; supplemental tests useful but not full release proof |
| External freshness | Primary framework/provider/standard research performed; public remote freshness and deployed provider image contents not verified |
| Evidence custody | No secret values inspected; report uses source locators, hashes and redacted outcomes, not payload/credential archives |

## Review Lifecycle

| Date | Previous status | New status | Trigger | Evidence/replacement |
|---|---|---|---|---|
| 2026-10-19 | none | current / changes-required | User-approved production baseline, repository/contract review, primary research, and bounded local checks | Named private dirty-tree fingerprint and public commit; E01–E22/R01–R14; findings F101–F119 open |

Refresh this report after changes to the public management contract, supported images/schema/lineage, registration/credential authority, privacy topology, database grants, key protection, hosting/replicas, policy/identity provider, recovery contract, critical UI flows, or claimed release scope. A fully green candidate dossier may resolve individual findings; merely changing the date, moving backlog rows, or passing unrelated tests may not.

**Verdict:** Strong implementation foundations, but **NO-GO** for the agreed deployment-oriented production v1. First prove one safe supported vertical slice; then close privilege, recovery, release, operating, browser and governance gates against those same artifacts.

**Not checked:** Live production, retained volumes, secrets, unavailable external settings, full nine-suite/provider/browser/restore execution, and qualified legal/scholarly conclusions. No implementation changes were made; the remaining risks must not be represented as accepted or resolved by this report.

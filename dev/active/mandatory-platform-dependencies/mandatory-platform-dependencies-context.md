<!-- ABOUTME: Preserves operational context for the Keycloak, Cerbos, Svix, and Coolify mandatory-dependency workstream. -->
<!-- ABOUTME: Keeps implementation agents aligned with the owner-approved provider boundaries, clean cutovers, and resume gate. -->

# Mandatory Platform Dependencies - Context

Last Updated: 2026-07-15 Europe/Brussels

## SESSION PROGRESS (2026-07-14 Europe/Brussels)

### COMPLETED

- Recorded the owner-approved architecture: Keycloak-only human authentication, Cerbos-only fine-grained authorization, Svix-only outbound webhooks, and Coolify-only infrastructure orchestration.
- Verified the current Keycloak BFF/JWT implementation, local request-authorizer engine, custom onboarding callback delivery engine, Coolify boundary, AppHost graph, persistence ownership, and relevant tests.
- Verified official Cerbos batch decision/policy compile-test guidance and Svix idempotency/application/message/at-least-once guidance through Context7 and primary documentation.
- Split mandatory-provider replacement from the Event-reference alignment workstream.
- Re-baselined `event-reference-alignment` to six active Phase 0 tasks followed by a mandatory pause.
- Created the 56-task mandatory-platform-dependencies implementation plan.
- Event-reference alignment Tasks 0.1-0.6 completed with a green Release build, all six test projects green, deterministic generated contracts, and an explicit paused handoff.
- The owner explicitly authorized full implementation of this plan on 2026-07-14, satisfying prerequisite 0.0 without changing the approved architecture or phase order.
- Completed Tasks A.1-A.5: the Release build and all six existing test projects are green (224 tests), and the authentication, authorization, callback, provider-fallback, test-double, configuration, schema, generated-client, and documentation paths are inventoried below.
- Prepared the consolidated A.6 keep/replace/delete ledger with an owner phase for every identified path and an explicit callback-data corrective-migration rule.
- The owner approved the A.6 ledger by explicitly directing continued full implementation on 2026-07-14; Phase A is complete.
- The owner resolved the Phase B-E design forks: Pending/Active/Disabled operators with typed role assignments, Pending enrollment and explicit operator administration, locked last-Owner invariant, deployment-secret-backed 10-minute hash-only bootstrap proof, offline audited recovery, closed Cerbos catalog and immutable bundle, exact ten-event Svix contract with 12-hour same-ID reconciliation, evidence-driven callback cutover, and external-only Coolify connectivity.
- Completed B.1: `OperatorAccount` now models UUIDv7 identity, Keycloak subject binding, Pending/Active/Disabled lifecycle, monotonic revisions, and read-only typed assignment rows for the closed five-role catalog. Pending/Disabled accounts expose no authority and active accounts cannot lose their final assignment. The Release solution build is warning-free; all 81 Application unit tests and 31 Architecture tests pass.
- Completed B.2: EF Core persists operator accounts and typed role rows with `xmin`, unique subject, composite role key, closed catalogs, and entity-returning tracked/no-tracking repository paths. A seeded singleton `ControlPlaneInitialization` row has irreversible Domain closure, database coherence/singleton constraints, and a transaction-required `FOR UPDATE` fetch for last-Owner and first-owner serialization. Focused migration `20260714165358_AddOperatorIdentityAndInitialization` is current and its idempotent PostgreSQL script generates successfully. The Release build is warning-free; 83 Application, 25 API integration, and 31 Architecture tests pass.
- Completed B.3: human JWTs remain coarse Keycloak admission only. `CurrentActorEnricher` loads private operator lifecycle and typed application roles, creates only a Pending enrollment under a subject-scoped transaction lock when first observed, and optionally projects only a selected active subject-bound support grant. `HttpCurrentActor` ignores raw token roles for humans, protected human policy requires an Active DB profile, and `/api/operator/authority` maps only Owner/Administrator application roles to instance-admin authority. Partner-machine identity/binding/scopes remain separate. The Release build is warning-free; 87 Application, 26 API integration, 38 Infrastructure integration, and 31 Architecture tests pass.
- Completed B.4: `BootstrapProof` stores only a 32-byte hash, Keycloak subject, exact ten-minute expiry, and nullable consumption time. `ControlPlaneBootstrapService` requires the enriched authenticated Pending human actor, verifies the callback-only deployment secret with a constant-time digest comparison, generates a 256-bit random proof, and uses the locked singleton plus shared Unit of Work for issuance, current-secret-verified open-only rotation, first-Owner activation, proof consumption, permanent closure, and same-owner replay. Migration `20260714172121_AddBootstrapProofs` creates the constrained hash-keyed table with no plaintext, secret reference, or extra lifecycle payload. EF reports no model drift and generates an idempotent script; the warning-free Release build and 93 Application, 26 API integration, and 31 Architecture tests pass.
- Completed B.5: the API now has a bootstrap-only human bearer policy that admits an enriched Pending operator without weakening the Active-only ordinary operator policy and permits only the Active Owner for replay after closure. `/api/initialization` returns HAL setup actions only while open; issue-proof, first-owner claim, and open-only secret rotation are registration-rate-limited, timeout-classified mutations with registered relations. Stable RFC7807 codes cover closed, invalid, expired, consumed, and conflict outcomes without secret material. Request string forms redact credentials, generated OpenAPI marks secret/proof inputs write-only password fields with strict bounds and no examples, and every operation requires `humanBearer`. The warning-free Release build and 94 Application, 32 API integration, and 31 Architecture tests pass.
- Completed B.6: the private BFF exposes only authenticated, antiforgery-protected POST issue/claim routes after normal Keycloak login. The deployment secret crosses only browser-to-BFF form submission and the server-side API boundary; `BootstrapBffService` returns no proof and uses the existing server-held bearer handler. The subject-bound plaintext proof exists durably only inside the Data Protection encrypted opaque ticket, expires at the API-provided strict ten-minute deadline, survives token refresh through the existing lease/version CAS, and is removed on terminal claim, expiry, signout, or cleanup failure. No local password, setup cookie, setup-login UI, JavaScript proof, or browser token path was added. The warning-free Release build and 46 Blazor integration and 31 Architecture tests pass; scoped formatting and diff checks are clean. Playwright confirmed GET exposes no bootstrap route, unauthenticated POST redirects only to normal login, and browser-visible responses contain neither credential canary nor proof-shaped data.
- Completed B.7: coarse-admitted Keycloak humans remain private Pending enrollments and can read only their exact subject-bound profile through the dedicated enrollment policy. Active Owner-only Application authorization now governs bounded operator reads plus activation, enablement, disablement, and fixed-role grants/revocations; Administrator has no operator-administration path. OperationsEngineer excludes credentials/operators, Auditor is query-only, and SupportEngineer requires the exact active subject-bound support grant. Every write revalidates the active Owner inside a transaction, locks the closed initialization singleton, checks the expected aggregate revision, retains EF `xmin`, and preserves the last active Owner. HAL operator links come only from Application-approved actions. OpenAPI and the checked Blazor client were regenerated deterministically. The warning-free Release build and 100 Application, 34 API integration, and 31 Architecture tests pass.
- Completed B.8: `Event.ControlPlane.Maintenance recover-last-owner` is the only final-Owner recovery surface. Each API process holds a shared PostgreSQL advisory lease and the command requires the exclusive lease before resolving recovery services, so live replicas fail recovery before mutation. The command accepts only an existing operator UUIDv7 and expected revision, derives actor/correlation locally, locks the permanently closed initialization singleton, refuses an existing active Owner, and atomically restores Owner plus immutable secret-safe evidence. API/Blazor source-boundary tests prove no runtime invocation path. Real PostgreSQL tests prove shared/exclusive leases, `FOR UPDATE`, `xmin`, closed-state preservation, evidence persistence, and rollback; disposable live CLI QA proved invalid, success, and runtime-held refusal exits. The warning-free Release build and 104 Application, 2 real Persistence, 34 API integration, and 32 Architecture tests pass.
- Completed B.9: the Keycloak contract now has exactly three fixed repository-owned clients: bearer-only `event-control-plane-api`, confidential Authorization Code plus S256 PKCE `islamu-event-control-plane`, and separate confidential service-account `event-control-plane-partner-automation`. Direct grants are disabled. Reconciliation removes inherited scopes before attaching exactly five human or four partner scopes. API/Blazor require the canonical clients and dedicated realm before discovery in every environment. Superseded direct-grant test clients, development startup bypasses, client-ID variables, and AppHost allowlists were deleted. The development fixture uses Keycloak's required `ISLAMU-Control-Plane-Admin-realm.json` filename. Live isolated Keycloak 26.5.2 import proved the effective client flags and scopes; the isolated AppHost was stopped without disturbing the unrelated public Event host. The warning-free Release build and 104 Application, 36 API integration, 47 Blazor integration, and 32 Architecture tests pass; realm/shell/Compose validation and generated-contract determinism are green.
- Completed B.10: `Event.ControlPlane.PlatformDependencies.IntegrationTests` starts a provider-only isolated AppHost graph containing real Keycloak 26.5.2 and PostgreSQL, with no test authentication scheme and no password grant. One real contract test drives confidential Authorization Code plus S256 PKCE through the production Blazor OIDC handler, validates signed access tokens through production API JWT handlers, persists Pending enrollment and bootstrap/operator lifecycle through production repositories, and proves final-Owner protection. It denies wrong issuer/audience/`azp`/scope/subject plus Pending/Disabled authority, performs real refresh and revocation, stops Keycloak to prove fail-closed refresh/login, and confirms tokens/subjects are absent from browser cookies and protected ticket bytes. The provider test exposed Keycloak 26 access tokens missing stable `sub`; the fixture/provisioner now converge one explicit `oidc-sub-mapper`, while API/Infrastructure reject `sid` as identity. The real suite and all canonical B.10 gates pass, and Aspire teardown leaves no test host.
- Completed B.11: the A.2 ledger was reconciled against source and the B.10 real-provider parity test. No local human password, ASP.NET Identity, human API-key, setup-login, password/direct-grant, or obsolete auth configuration path remained. The two residual fallbacks were deleted: the bootstrap BFF no longer accepts `sid` as human identity, and `/auth/login` no longer has an unreachable unconfigured-provider response. A source-bound architecture guard prevents their reintroduction while proving that managed Event registration challenges, encrypted machine credentials, partner credentials, provider connectors, and callback signing remain correctly classified. The real provider test and all affected canonical gates pass.
- Completed B.12: architecture, security, API, operations, production runbook, troubleshooting, README, and durable handoff guidance now describe one Keycloak-only human identity and bootstrap contract. Keycloak owns credentials and MFA; the Control Plane owns Pending/Active/Disabled lifecycle, fixed roles, first-owner proof ceremony, permanent closure, and separate app-stopped audited final-Owner recovery. Managed and external Keycloak deployments share the same fixed realm/client/scope/mapper contract. Documentation reconciliation exposed that `IDeploymentBootstrapSecretStore` had no production implementation; the API now purpose-protects the deployment secret in the existing credential volume, initializes it once from `CONTROL_PLANE_INITIALIZATION_SECRET`, preserves open-state rotations across restarts, and validates the distinct deployment input before network access. Real-provider parity and all affected canonical gates pass.
- Completed C.1 and kept current through D.9: `ControlPlaneAuthorizationCatalog` freezes 78 protected requests, the registration-challenge command, and four direct initialization operations with stable resource/action pairs, authority classifications, bounded principal/resource attribute flags, and optional HAL mutation relations. Application startup reflects every sensitive request exactly once; API startup requires exact catalog/registry relation parity; Architecture and API inventories enforce uniqueness, provider neutrality, and the current 43 mutation entries.
- Completed C.2: `CerbosAuthorizationContracts` defines the sole provider-named Application port, `ICerbosDecisionClient`, with private string/boolean/string-list attributes, principal, resource, action, single checks, and correlated batch checks/results. Allow, deny, and unavailable are distinct outcomes. Architecture guards reject another Cerbos interface, provider selection/factory vocabulary, and HTTP/gRPC/protobuf leakage. There is no implementation, DI registration, SDK dependency, or decision-path change yet.
- Completed C.3: `CerbosAuthorizationContextMapper` projects only C.1-declared attributes from enriched actors and owner-scoped resource facts. Roles/scopes are bounded, trimmed, deduplicated, and sorted; private operator lifecycle, support grant, partner, resource, customer, and status facts are normalized. One open-generic provider-neutral contributor delegates to an exact typed resolver backed by existing owner-scoped repositories. Startup/Architecture guards require coverage for every catalog request needing facts and reject reflection or provider decisions. Missing/wrong-owner returns null before policy, and no nonexistent workspace fact is fabricated.
- Completed C.4: `AuthorizationBehavior` is the one catalog/context/Cerbos request-decision path. Exact classification is mandatory, required resource facts are resolved exactly once, missing/wrong-owner returns not-found before policy, and deny/unavailable remain distinct. All 82 per-request registrations are gone with no local or Keycloak-role fallback. C.10 has now removed the former parity-only decision source after C.11 real-provider evidence.
- Completed C.5 and kept current through D.9: all current 43 mutation catalog entries resolve the same actions as request enforcement and carry non-serialized authorization candidates. One endpoint filter covers every mutation-bearing HAL resource group, traverses bounded nested response graphs, deduplicates equivalent checks, and calls the sole Cerbos batch boundary in chunks of at most 100. Denied mutations are removed while self/read links remain. Invalid facts and unavailable/incomplete decisions remove all mutations and return stable 503, preserving link-only UI authority without per-link calls or fallback.
- Completed C.6: Infrastructure now has the sole runtime `ICerbosDecisionClient`, backed by official `Cerbos.Sdk` 1.10.2 `CheckResources`. It supports correlated bounded batches, caller cancellation and request timeout, private primitive mapping, secret-safe low-cardinality failure logging, and unavailable outcomes for timeout/transport/protocol/incomplete-response failures. Exactly one runtime registration exists, with no allow cache or local/null/disabled implementation. AppHost/Compose deployment and policies remain later Phase C work.
- Completed C.7: API authorization errors now preserve stable authentication 401, missing/wrong-owner 404, valid-resource policy-denial 403, and dependency-unavailable 503 `authorization_service_unavailable`. C.5 strips all mutation candidates before unavailable responses. C.9 refined `CerbosHealthCheck` to use a fixed non-sensitive expected-allow sentinel against the configured release: allow verifies the loaded bundle; deny, unavailable, or unexpected failure is unhealthy with only bounded version/status data. Existing architecture guards continue to reject local/Keycloak-role fallback.
- Completed C.8: `policies/cerbos` is the sole immutable private policy source. Its 24 resource policies cover every C.1 resource/action pair, while one derived-role file centralizes authenticated Active operator prerequisites. Owner-only operator administration, bounded Administrator and OperationsEngineer authority, read-only Auditor access, projected active support grants, partner scopes and ownership, registration challenge, and open-only initialization are explicit. Non-operator catalog classifications map to stable policy roles without token-role fallback. Architecture tests enforce exact coverage and no runtime editor; pinned compile and all 217 positive/negative decisions pass, including cross-owner, disabled, expired/revoked support, machine, and lifecycle denial.
- Completed C.9: the approved source is bundle `20260715_1`; every resource policy, policy test/default engine setting, client request, AppHost value, and Compose value agrees. `scripts/check-cerbos-policies.sh`, AppHost, and Compose use Cerbos 0.53.0 digest `sha256:c3fe64202e3793b7e9c41c5cbfcf390a51fb28ebce0a7d70754155e70db839c4`. A networkless one-shot compile/test gate blocks the PDP, which mounts the same source/config read-only with watching and Admin API disabled. The API waits for Cerbos, selects the version on every resource, and readiness reports expected/verified-loaded identifiers only after an expected-allow sentinel. Compile passes 217/217, invalid-policy rejection, Compose validation, provider-only AppHost startup, and disposable live approved/unapproved version checks pass. Managed/external topologies must ship the identical release artifacts.
- Completed C.11: the provider-only AppHost test waits for the real digest-pinned Cerbos PDP and derives its matrix from every current mutation catalog entry. Real policy calls prove allow and deny across Owner, Administrator, OperationsEngineer, SupportEngineer, Auditor, Pending enrollment, PartnerMachine, RegistrationChallenge, and BootstrapHuman boundaries. Typed repository facts return not-found for a real cross-owner PostgreSQL case. Stopping the PDP after an allow returns unavailable from the same uncached client; restarting restores allow without a process restart. The suite exposed and fixed cross-kind SDK response-ID collisions and compatible fact loss for multiple actions on one resource. All real and canonical gates pass.
- Completed C.10: the generic request-authorizer and local decision-result contracts, human/enrollment/Owner decision classes, partner-machine decision class, and residual onboarding scope-based affordance helper were deleted. Typed partner permissions/scopes and request markers remain, while lifecycle-only onboarding candidates flow through the sole batched Cerbos HAL filter. Architecture rejects the removed files/types, local decisions, and coarse Keycloak-role fallback. Real C.11 parity remains green after deletion.
- Completed C.12: `docs/CERBOS_POLICY_CONTRIBUTING.md` now owns the reproducible catalog, typed-fact, policy, HAL, compile/test, bundle-version, activation, and rollback workflow. Security defines the immutable sole-provider boundary, and production troubleshooting plus alerts distinguish validation failure, exact-version mismatch, outage, deny, and owner-scoped not-found. Documentation guards require stable 503/readiness/recovery guidance and reject instructions for local decisions, Keycloak-role fallback, disabled checks, or cached allows. Phase C is complete.
- Completed D.1: `ControlPlaneWebhookEventCatalog` is the executable provider-neutral source for exactly ten external durable onboarding triggers; `Created` remains internal and backup/upgrade/health remain excluded. Every entry records owner, partner-automation recipient, schema version 1, additive-only compatibility, trigger, and a strongly typed example. The canonical UUIDv7 envelope contains only event/type/version/time, partner/customer scope, bounded correlation, and minimal typed `data`; schema tests reject transport identity, credentials, tokens, provider responses, contact data, external references, hashes, and arbitrary extensions. Business IDs and relative status URLs remain inside `data`, while detailed state stays behind authenticated owner-scoped API reads. The legacy callback enqueuer now reuses only catalog name mapping; no Svix transport or dual delivery path was added. `docs/WEBHOOK_EVENTS.md` is the reviewable schema companion and records the later atomic cutover.
- Completed D.2: `OutboundWebhookPublication` uses one UUIDv7 as both publication and external event identity and records only partner/customer plus business-owner scope, exact event type/schema, payload SHA-256/length, status, lease/attempt timing, bounded failure evidence, and opaque provider application/message references. Its Pending/Claimed/RetryScheduled/Ambiguous/Published/DeadLettered state machine recovers expired claims, admits one attempt per claim, preserves a fixed ambiguity deadline and same identity, and makes published/dead-letter evidence idempotent and immutable. No payload body, endpoint, signing/API secret, provider response body, SDK type, persistence mapping, or delivery behavior was added.
- Completed D.3: publications now carry a deterministic owner-scoped idempotency key and persist with `xmin`, exact canonical shadow bytes, immutable hash/length, opaque provider evidence, and due/reconcile indexes. PostgreSQL checks byte length and built-in SHA-256 and enforces owner/idempotency uniqueness. `PartnerWebhookApplication` stores only one unique opaque application reference per partner. Typed repositories provide exact bytes, idempotency, due/ambiguous selection, and one-winner optimistic claims. Focused migration `20260715015238_PersistOutboundWebhookPublications` adds only the two new tables and leaves every applied migration untouched. Always-running model tests and disposable PostgreSQL tests prove constraints, uniqueness, claim races, and expired ambiguity visibility without storing endpoints, secrets, API keys, or provider response bodies.
- Completed D.4: `ControlPlaneWebhookCanonicalPayload` serializes the approved typed envelope to deterministic UTF-8, hashes those exact bytes, and uses the durable order-event UUID as both publication identity and idempotency key. The provider-free enqueuer rejects any duplicate whose immutable metadata or exact persisted bytes differ. Publication repository reads include tracked entities and shadow payloads, so repeated observation inside one transaction is idempotent. Disposable real PostgreSQL proves business state and publication commit together, an injected failure rolls both back, and duplicate enqueue creates one row. D.10 later made this the sole runtime enqueue path.
- Completed D.5: `ISvixMessagePublisher` is the sole provider-named Application port. It carries opaque application identity, stable event UUID/type, exact canonical bytes, the identical deterministic idempotency key, retention, and opaque message evidence. Publish results explicitly separate created, already-created, unavailable, permanent failure, and ambiguous acceptance; reconciliation separates found, absent, unavailable, and permanent failure. Architecture rejects SDK/HTTP/provider-selection leakage. No implementation or runtime registration exists before D.7.
- Completed D.6: official Svix idempotency documentation and the official C# message client establish same-key retries and application-scoped lookup by message ID or `eventId`, while documenting only one-day event-ID uniqueness enforcement. `SvixAmbiguousAcceptanceContract` preserves found evidence, retries lookup on unavailability, returns the same original publish request only after an absent lookup, and dead-letters permanent or unresolved work at the immutable 12-hour deadline. `docs/SVIX_RECONCILIATION.md` records the evidence boundary and operator workflow without claiming permanent provider lookup.
- Completed D.7: `SvixMessagePublisher` is the sole runtime adapter. It sends the exact canonical envelope through Svix's raw-payload request shape with stable event/type/idempotency/retention, bounds requests and responses, maps explicit provider outcomes, treats lost publish responses as ambiguous, and reconciles by the same application/event ID. `ProtectedSvixAuthTokenStore` initializes the token into purpose-isolated Data Protection ciphertext and exposes it only for request construction. Provider bodies and secrets never enter results or logs, and architecture rejects alternate publisher registrations. Deployment inputs/provisioning and runtime cutover remain D.9/E.1 and D.10 responsibilities.
- Completed D.8: `OutboundWebhookPublicationProcessor` claims durable work with a one-minute lease, records attempt and outcome evidence in short transactions, and calls Svix outside every transaction. Ambiguous work reconciles the same application/event UUID before an identical retry; transient outage schedules capped retry; permanent/exhausted work dead-letters with bounded audit evidence; provider crashes recover after lease expiry. The API hosted service resolves a fresh scope per bounded batch and reports worker state without local endpoint, secret, response-body, or delivery-attempt ownership. D.10 later cut runtime enqueue to this publication engine atomically.
- Completed D.9: the sole protected Svix adapter creates or reuses a stable opaque application for the authenticated active partner and creates 15-minute App Portal access with explicit view/endpoint/endpoint-secret capabilities. `POST /api/webhooks/portal-access` is partner/Cerbos-authorized and returns only HTTPS URL/expiry with `no-store`; the Svix API token never leaves the server. Custom subscription CRUD/rotation routes, public endpoint/signing DTOs, HAL/catalog/resolver entries, resource policy, and generated-client operations were removed without an alias; D.10 later removed the temporary delivery reads and engine.
- Completed D.11: the provider-only AppHost graph runs digest-pinned Svix 1.96.1 with a dedicated PostgreSQL 18 database. The real suite uses the production protected token store and publisher to prove stable application mapping, explicit 15-minute portal capabilities, exact raw bytes, identical event/idempotency identity, whole-day retention, reconciliation by event ID, and secret absence. Stopping Svix after success yields ambiguous rather than cached acceptance; restarting allows the same client/process to reconcile without restart. This deletion-grade parity unblocks D.10.
- Completed D.10: onboarding and provisioning now use the canonical publication enqueuer exclusively. The legacy sender, custom HMAC/endpoint ownership, subscription/delivery domain and persistence graph, retry processor/worker, health and API surfaces, policies, tests, and generated contracts are absent. Corrective migration `20260715043207_CutOverToSvixPublications` preserves bounded audit evidence, migrates pending/failed work with the same event identity and canonical bytes, terminally dead-letters processing ambiguity, removes old outbox pointers, and drops legacy tables/order binding without migrating endpoints, secrets, or attempt details. Focused PostgreSQL 18 and the real provider suite prove the cutover.
- Completed D.12: partner, API, security, architecture, operations, production, schema, reconciliation, README, and durable guidance now describe one Svix-only contract. `SVIX_WEBHOOK_OPERATIONS.md` defines activation/whole-release rollback, protected API-token rotation, provider-owned endpoint-secret rotation, backlog/dead-letter monitoring, same-event outage recovery, and D.10 evidence migration. Source-bound Architecture checks reject the deleted custom HMAC sender, worker, delivery reads, local/composite guidance, changed identity, and parallel delivery engines.
- Completed E.1: mandatory dependency configuration remains capability-specific and fail-fast. Keycloak/OIDC and API JWT validate fixed clients, realm, audiences, parties, callbacks, and secrets before discovery; Cerbos validates endpoint, bundle version, timeout, and batch bounds; Coolify connector endpoints/tokens remain encrypted database-owned state. Production now additionally requires an HTTPS Svix endpoint and distinct bounded token, validates them networklessly, and protects the token before constructing the sole adapter. Local Aspire alone opts into loopback HTTP, generates the local Svix JWT, wires API settings, and waits for the real Svix resource. No provider selector, local implementation mode, disabled dependency, or fallback option exists.
- Completed E.2: the serialized normal AppHost graph runs PostgreSQL and the full migration chain before API, Keycloak, digest-pinned Cerbos validation/PDP, digest-pinned Svix and its database, API, and Blazor. A scoped Npgsql SQL generator repairs only the malformed historical dedicated-preview create-table operation while leaving applied migration source untouched. Keycloak, Cerbos, Svix, API, and Blazor addresses are orchestrator endpoint references, so isolated ports remain discoverable. Exact-bundle readiness becomes `Degraded` only because no external Coolify connector is configured; no fake resource is provisioned. A real Svix stop/start leaves API and Blazor liveness intact, and an opt-in external Coolify probe uses the production encrypted credential/client path.
- Completed E.3: `deploy/coolify/control-plane-topologies.json` defines managed and external ownership for PostgreSQL, Keycloak, Cerbos, Svix, API, Blazor, migrations, the hosted operation runner, and external Coolify against one `mandatory-v1` runtime contract. Both topologies pin the same provider artifacts and exact Cerbos bundle; they change endpoint, credential, TLS, backup, and recovery ownership only. Production Compose references the contract, exposes no host ports, and retains read-only roots, dropped capabilities, and `no-new-privileges`. Architecture and production docs reject runtime provider selection and keep API management plus provider/database ports private.
- Completed E.4: the additive Keycloak provisioner continues to reconcile only owned clients/scopes/mappers/role and never imports or deletes a realm; the digest-pinned Cerbos validation job remains a mandatory pre-activation gate. `AddControlPlaneSvixPublisher` provides one focused protected adapter registration to the MigrationService. After schema and partner bootstrap complete and the PostgreSQL lock is released, the one-shot job converges the stable partner Svix application, stores only the opaque reference, and exits nonzero on provider unavailability or mapping mismatch. AppHost and Compose provide the same endpoint/token/key-volume contract, and API remains blocked on successful completion. Serialized real graphs and architecture guards prove the ordered release gate.
- Completed E.5: identity metadata and exact-version Cerbos failures remain unhealthy and fail closed. Svix reachability now has a fixed non-sensitive probe whose outage is degraded because canonical publications remain queued; absent external Coolify is degraded, while enabled invalid connector state is unhealthy. Worker admission requires every worker-specific dependency to be individually healthy, so operation claims pause on Coolify degradation, publication claims pause on Svix degradation, and cleanup requires database plus protected storage. Durable-worker logs retain only exception type, telemetry dimensions remain bounded, and `/metrics` remains private to management port 9090. Serialized real Svix stop/start preserves core liveness and `200 Degraded` readiness, then recovers in the same process.
- Completed E.6: provider-specific rotation is documented and source-guarded for PostgreSQL, Keycloak administrator/browser/partner clients, Svix, Coolify, the open-only first-owner secret, and Cerbos's credential-free policy boundary. The protected Svix store reconciles changed deployment tokens through atomic Data Protection ciphertext replacement, supports rollback by restoring the previous value, rejects invalid replacement without touching the active file, and clears plaintext buffers. Coolify still validates a protected candidate before transactional reference replacement and old-file revocation; Keycloak remains convergent and clears temporary secret files. No generic rotator, plaintext persistence, indefinite overlap, provider fallback, or mutable Cerbos credential was introduced.
- Completed E.7: `deploy/backup/control-plane-recovery-set.json` and `validate-control-plane-recovery-set.sh` make the coordinated restore set executable and fail closed before mutation. PostgreSQL, paired API keys/credentials, paired BFF keys/sessions, the exact Cerbos archive/version, topology, image/migration inventory, and secret-free provider recovery references are checksum-bound. Plaintext credentials and external provider logs/databases are excluded. Complete/partial/corrupted fixtures prove validation, and `run-control-plane-recovery-drill.sh` passed the serialized real-provider/full-stack 2/2 behavioral gate with complete teardown.
- Completed E.8: `deploy/versions/mandatory-dependencies.json` owns exact .NET/Aspire, PostgreSQL/EF/Npgsql, Keycloak, Cerbos server/SDK/bundle, Svix, and OpenAPI/NSwag pins with explicit owners, review cadence, compatibility gates, and rollback boundaries. `check-mandatory-dependency-versions.sh` rejects cross-artifact drift and mutable mandatory-provider tags before running the pinned policy, deterministic generated-contract, and serialized real-provider/full-stack gates. `VERSION_COMPATIBILITY.md` permits one component per bounded release, prohibits automatic majors, and treats database/provider rollback as recovery-set work rather than a reversible-schema assumption.
- Completed E.9: `deploy/operations/mandatory-failure-matrix.json` and `check-mandatory-failure-matrix.sh` bind every mandatory dependency to executable outage, recovery, failure-mode, and secret-safe evidence. Real Keycloak blocks login/refresh; real Cerbos outage and a stale valid bundle version never allow; Svix lost responses remain ambiguous and outage preserves queued identical publications; Coolify degradation closes claims until typed reconciliation; protected token corruption fails without replacement. API, Infrastructure, Architecture, and serialized real AppHost suites pass without local fallback, cached authorization success, changed event identity, or secret-bearing logs.
- Completed E.10: `docs/MANDATORY_STACK_OPERATIONS.md` is the single provider-per-capability operator handoff. It binds PostgreSQL, Keycloak, Cerbos, Svix, Coolify, and protected state to the immutable topology/version/failure/recovery contracts and authoritative readiness, rotation, restore, upgrade, and incident procedures. The source-bound documentation guard requires executable evidence, exact Cerbos expected/loaded version readiness, public Event independence, and no local mode, provider switching, fallback, cached allow, alternate sender, or public management guidance.
- Completed F.1: `MandatoryArchitectureAcceptanceTests` scans current runtime source and generated contracts while excluding immutable migration history. `check-mandatory-architecture.sh` composes the architecture, Application, API, Infrastructure, policy, generated-contract, and serialized real-provider/full-stack gates. The audit proves Keycloak-only human identity, centralized Cerbos request/HAL authority and fail-closed outage behavior, Svix-only webhook authority, sole runtime provider registrations, no inward SDK/transport leakage, and no selector, fallback, local decision engine, or custom callback engine.
- Completed F.2: `deploy/provenance/public-private-boundary.json`, `check-public-private-boundary.sh`, and `PUBLIC_PRIVATE_BOUNDARY.md` prove independent project graphs, preserve immutable historical import receipts, separately hash current generated artifacts, and forbid shared extraction without separate approval plus genuine reuse evidence. The private release build is warning-free and generated contracts are deterministic. The dirty public Event repository independently builds with zero errors and 734 pre-existing warnings; its HEAD and status hash remained unchanged through verification. Future external public contributions require CLA v1.0 or an equivalent active policy and legal-review confirmation before acceptance.
- Completed F.3: Replaced the paused Event-reference outcome bullets with 12 implementation-sized tasks across HTTP/posture, HAL/client lifecycle, authenticated Playwright evidence, and remaining operational/theme cleanup. The current task is alignment A.1. Mandatory Keycloak/Cerbos/Svix/Coolify architecture is a locked prerequisite, real browser work reuses the serialized mandatory AppHost, and the new Architecture guard rejects paused/superseded assumptions. Architecture 71/71 passes and the public Event worktree remains untouched.
- Completed F.4: Closed the mandatory workstream at 56/56 and synchronized all six durable documents. Phases A-F are complete; alignment remains active but unstarted at 0/11 with A.1 as the sole next task. The final Architecture guard records the release pins, accepted deployment-owned Coolify probe limitation, no remaining mandatory task, and no provisional provider decision.

### IN PROGRESS

- Mandatory implementation is complete. Event-reference alignment A.1 is the active workstream.

### NEXT

1. Execute Event-reference alignment A.1 Freeze Runtime/OpenAPI Posture Inventory without redesigning the completed mandatory provider boundaries.

### BLOCKERS

- No current Phase C implementation blocker. Later provider cutovers remain gated by their task-specific parity and real-provider tests.
- No current mandatory-stack startup blocker. The malformed historical dedicated-preview migration remains byte-for-byte unchanged and is corrected only at Npgsql SQL generation by an exact table/check/column guard.

## Quick Resume

1. Read `mandatory-platform-dependencies-plan.md`.
2. Read `mandatory-platform-dependencies-tasks.md`.
3. Confirm `event-reference-alignment` Task 0.6 is complete.
4. Start from the first unchecked task whose dependencies are satisfied.
5. Update both workstreams after every cross-workstream gate or scope discovery.
6. Do not recover superseded Svix deferral or local-authorizer tasks from git history.

## Workstream Identity

- **Architecture status:** User-reviewed/Approved.
- **Implementation status:** Complete - mandatory provider implementation accepted; Phases A-F complete; 56/56 tasks.
- **Pinned baseline:** .NET SDK 10.0.300; Aspire 13.4.6; PostgreSQL 18 with EF Core 10.0.8 and Npgsql 10.0.1; Keycloak 26.5.2; Cerbos server 0.53.0, SDK 1.10.2, and Cerbos bundle `20260715_1`; Svix 1.96.1; OpenAPI 3.1.1 with NSwag 14.6.3.
- **Accepted operational limitation:** External Coolify live verification remains opt-in because credentials and endpoint ownership belong to the deployment. Source/config/health/reconciliation behavior is mandatory and tested; no fake provider is allowed.
- **Task count:** 56 implementation tasks across Phases A-F.
- **Prerequisite:** Complete. Event-reference alignment Tasks 0.1-0.6 and mandatory owner review are both satisfied.
- **Resume owner:** Mandatory Phase F re-baselines and resumes the paused alignment backlog.
- **Core principle:** One provider per capability, one documented failure model, one tested integration path, no silent downgrade.
- **Compatibility posture:** Pre-v1 clean break. Delete superseded paths in the same parity-proven slice; no aliases, dual paths, shims, or indefinite parallel engines.

## Mandatory Capability Contract

| Capability | Mandatory product | Control Plane ownership | Product ownership |
|---|---|---|---|
| Human authentication | Keycloak | Confidential BFF, protected ticket/session, private operator records, application roles/status/relationships, bootstrap closure | Credentials, MFA, OIDC, token issuance, coarse admission |
| Fine-grained authorization | Cerbos | Classification, principal/resource context, owner-scoped queries, invariants, transactions, DB constraints, enforcement and HAL materialization | Action/resource allow or deny |
| Outbound webhooks | Svix | Event identity/schema/owner, canonical payload, transactional publication/outbox, idempotency, app mapping, message reference, audit | Endpoints, signing, delivery retries/attempts/redelivery/logs/portal |
| Infrastructure orchestration | Coolify | Desired product state, durable operations, exact provider references, reconciliation, audit | Infrastructure execution |

Managed versus externally managed infrastructure is a deployment topology choice. It must never become runtime provider selection.

## Owner-Resolved Implementation Contracts

### Operators and Bootstrap

- `OperatorAccount` is UUIDv7 with a unique Keycloak subject and Pending/Active/Disabled lifecycle. Owner, Administrator, OperationsEngineer, SupportEngineer, and Auditor are fixed typed assignment rows, not a generic ACL or direct enum collection.
- Role meanings are fixed: Owner has full authority plus Owner administration; Administrator has product administration except Owner assignment/break-glass; OperationsEngineer manages deployments, instances, operations, and reconciliation but not credentials/operators; SupportEngineer acts only through an active scoped support grant; Auditor is read-only. A newly observed coarse-admitted subject may create only a Pending enrollment and has no authority until activation.
- No speculative partner/customer/workspace membership tables are added. Existing owner-scoped relationships and support grants remain the resource facts.
- Every role/status write locks the singleton initialization row before enforcing the last-active-Owner invariant.
- Bootstrap uses one deployment-generated high-entropy secret held by the deployment secret store, never an application table. After normal Keycloak authentication, the BFF compares it in constant time server-to-server and receives a random subject-bound proof valid for 10 minutes.
- Only proof hash, subject, expiry, and consumption are persisted. Plaintext proof remains in the protected server-side BFF ticket and never reaches JavaScript. First Owner creation, proof consumption, and permanent closure are one transaction. Secret rotation is allowed only while open; closed never reopens.
- Last-Owner recovery is an explicitly audited offline maintenance command with the application stopped. It is not an HTTP, BFF, or runtime setup capability and preserves closed initialization.

### Cerbos

- One closed static catalog is keyed by request type and HAL relation. Missing/duplicate mappings fail architecture tests and startup. Feature contributors only load owner/lifecycle/support/relationship facts; they cannot decide or call Cerbos.
- Token roles remain coarse admission only. Partner machines retain subject/partner binding and scope as principal attributes.
- Missing or wrong-owner resources return 404, policy denial for an existing valid resource returns 403, and inability to obtain a Cerbos decision returns 503 `authorization_service_unavailable`.
- Policies are one immutable versioned bundle in the private repository. `cerbos compile` and policy tests pass before activation; the approved bundle is mounted read-only and readiness verifies the expected loaded version. Local, managed, and external Cerbos use the identical bundle.

### Svix and Cutover

- The external catalog is exactly accepted, approved, provisioning, retried, waiting_for_provider, waiting_for_registration, waiting_for_tenant, completed, failed, and cancelled. Created stays internal. Backup/upgrade/health events are excluded until implemented capabilities and named consumers exist.
- Envelope fields are eventId, eventType, schemaVersion, occurredAt, partnerId, optional customerId, correlationId, and minimal data. Useful business IDs/status URLs remain in data; deliveryId, subscriptionId, and deliveryStatusUrl are removed.
- Publication UUID is both Svix event ID and Idempotency-Key. On a lost response, look up the same application/event ID, then retry the identical POST/key only when absent. Automated reconciliation stops at 12 hours and dead-letters; it never invents a new identity.
- Empty callback tables drop. Terminal rows preserve identity, payload hash, correlation, occurrence, and terminal outcome. Pending unsent rows migrate with the same identity and publish through Svix. Ambiguous legacy deliveries dead-letter without automatic resend. Endpoint URLs, HMAC secrets, and detailed attempts are not migrated.

### Deployment Topology

- AppHost may provision real Keycloak, Cerbos, and Svix for local development but only connects to real external Coolify; it never provisions Coolify.
- Managed production may provision or connect Keycloak, Cerbos, and Svix. Every topology exposes identical runtime contracts and the same approved Cerbos bundle; Coolify remains external connectivity.

## Current Source Reality

## Phase A Evidence and Keep/Replace/Delete Ledger

This ledger is the prepared A.6 architecture gate. `Keep` means the capability remains Control Plane authority. `Replace/Delete` means deletion occurs only in the named parity-proven task. Applied migrations remain immutable.

### A.1 Baseline Receipt

| Check | Result |
|---|---|
| Release build | Passed with 0 warnings and 0 errors |
| Application unit tests | 69/69 passed |
| API integration tests | 23/23 passed |
| Infrastructure integration tests | 37/37 passed |
| Blazor integration tests | 41/41 passed |
| Migration characterization tests | 23/23 passed |
| Architecture tests | 31/31 passed |
| Total | 224 passed, 0 failed, 0 skipped |

Current AppHost resources are PostgreSQL, Keycloak 26.5.2, the digest-pinned Cerbos validation/PDP pair, MigrationService, API, and Blazor. Current production Compose resources are environment validation, PostgreSQL, the same Cerbos validation/PDP pair, Keycloak provisioner, MigrationService, API, and Blazor. Both Cerbos topologies mount bundle `20260715_1` and its configuration read-only; compilation must pass before the PDP starts, the API waits for PDP health, and no watcher/Admin API can mutate policy. Infrastructure uses official `Cerbos.Sdk` 1.10.2 and selects the bundle version on every request. Svix is not yet installed. Missing or noncanonical Keycloak configuration fails API/Blazor startup before discovery in every environment; dependency failure remains readiness-unhealthy/HTTP 503. Coolify transport and observation failures are explicit and fail closed; the custom callback sender classifies transient/permanent failures without a fallback sender. Both private and public repositories were dirty before this work; isolated provider tests tear down cleanly.

### A.2 Authentication and Bootstrap Ledger

| Disposition | Paths/capability | Owner |
|---|---|---|
| Keep | `Blazor/Authentication/OidcSessionTokenService.cs`, `ProtectedTicketStore.cs`, `BlazorOidcOptions.cs`, `OidcAuthorityBoundary.cs`, `ControlPlaneAuthenticationDefaults.cs`, `AdminAuthorityClaimsEnricher.cs`, `ReturnUrlNormalizer.cs`; `Blazor/Endpoints/ControlPlaneAuthEndpointExtensions.cs`; `Blazor/Services/UserAccessTokenHandler.cs`; `Blazor/Components/RedirectToLogin.razor` | B.3, B.6-B.10; verify B.11; document B.12 |
| Keep/harden | `API/Authentication/ControlPlaneJwtAuthenticationExtensions.cs`, `OperatorAuthorityEndpointExtensions.cs`, `API/OpenApi/ControlPlaneOpenApiExtensions.cs`, `ServiceDefaults/Health/OidcDiscoveryHealthCheck.cs` | B.3, B.5, B.7-B.12 |
| Keep | Registration challenge endpoint/cleanup in `API/ManagedInstances/ManagedEventInstanceEndpointExtensions.cs` and `RegistrationChallengeCleanupWorker.cs`; encrypted `Infrastructure/Security/ProtectedCredentialStore.cs`; `Application/Security/CredentialStores.cs` | B.9-B.11; registration is a machine/bootstrap credential, never human login |
| Keep/harden | `AppHost/Program.cs`, `AppHost/Keycloak/ISLAMU-Control-Plane-Admin-realm.json`, `docker/keycloak/Dockerfile.provisioner`, `docker/keycloak/provision-control-plane-client.sh`, `compose.production.yaml`, `docker/production-validation/validate-production-environment.sh` | B.9-B.10, E.1-E.9 |
| Replace/delete | Development-only unconfigured JWT/OIDC startup branches in `ControlPlaneJwtAuthenticationExtensions.cs`, `ControlPlaneAuthenticationExtensions.cs`, and `OidcDiscoveryHealthCheck.cs` | B.9/B.11 require real Keycloak for supported development/runtime paths; E.5/E.9 lock outage behavior |
| New | Pending/Active/Disabled operator model with typed role rows; persistence/actor enrichment; operator enrollment/administration; deployment-secret-backed one-time proof/session/first-owner closure; offline audited recovery; initialization API/BFF surface | B.1-B.8 |
| Keep tests/docs, then update | Current auth, partner-machine, bootstrap-secret, production identity, BFF session/token, security, operations, and partner automation tests/docs | B.10-B.12 and F.1 |

Search evidence found no ASP.NET Identity runtime, application-owned human password login, human API-key login, or setup-secret login. Passwords occur only in the local Keycloak fixture/bootstrap. `X-Registration-Challenge` is a one-time machine bootstrap credential. Setup proof will be new and may be accepted only after normal Keycloak authentication.

### A.3 Authorization Ledger

The source contains 79 sensitive request types after the D.9 portal cutover: 64 human/enrollment/Owner requests, 14 partner-machine requests, and one registration-challenge machine/bootstrap command. The closed catalog classifies each exactly once; no per-request local-authorizer registrations remain. `CompleteManagedInstanceRegistrationCommand` intentionally does not implement `IAuthorizedRequest` because the API authenticates it with `X-Registration-Challenge`; the catalog preserves that explicit classification.

| Disposition | Paths/capability | Owner |
|---|---|---|
| Keep shape | `Authorization/AuthorizationContracts.cs` request marker/redacted exception and `Behaviors/AuthorizationBehavior.cs` central enforcement | C.1-C.12 |
| Deleted | `HumanOperatorRequestAuthorizer<TRequest>`, `OperatorEnrollmentRequestAuthorizer<TRequest>`, `OwnerOperatorRequestAuthorizer<TRequest>`, `PartnerMachineRequestAuthorizer<TRequest>`, `IRequestAuthorizer<TRequest>`, and `AuthorizationDecision` | Runtime registrations removed in C.4; source deleted in C.10 after C.11 parity |
| Keep | Partner-machine scopes, subject/partner binding facts, `CurrentActorKind`, owner-scoped repositories/access services, support-grant persistence, domain invariants, transactions, concurrency, idempotency, and DB constraints | B.3, C.1-C.5, C.11 |
| Replace gap | `HttpCurrentActor.SupportGrantId => null` and header-only support context | B.3 and C.3; no token claim becomes fine-grained authority |
| Keep/harden | `API/Infrastructure/ControlPlaneMutationRelations.cs`, endpoint metadata, and HAL relation materialization | C.1/C.5; requests and links share one catalog |

Protected request classification is enforced by the closed catalog, which freezes 78 protected requests plus the registration-challenge command and four direct initialization operations. Human requests cover operator enrollment/Owner administration, partner administration, customers, provisioning profiles, fleet/evidence, deployments/operations, managed instances/reconciliation, support grants, and Coolify connections/discovery. Partner-machine requests cover partner-customer creation, onboarding preview/order/events/operations/tenant binding/actions, short-lived webhook portal access, and temporary callback delivery reads. `AuthorizationBehavior` maps this catalog/context into one Cerbos check; no per-command Cerbos authorizer or local fallback exists.

The 27 mutation relations map to these proposed Cerbos resource/action groups:

| Resource | Relation/action -> request |
|---|---|
| `partner_account` | `bootstrap` -> `BootstrapPartnerAccountCommand`; `update_capacity_policy` -> `UpdateControlPlaneCapacityPolicyCommand` |
| `customer_account` | `create/update/archive/restore` -> corresponding customer commands |
| `partner_customer_account` | `create` -> `CreatePartnerCustomerAccountCommand` |
| `customer_provisioning_profile_revision` | `create/clone/approve` -> corresponding profile commands |
| `client_onboarding_preview` | `preview` -> `PreviewClientOnboardingCommand` |
| `client_onboarding_order` | `create/approve/execute/cancel/retry` -> corresponding onboarding commands |
| `callback_subscription` | `create/rotate/revoke` -> corresponding callback commands; removed by D.10 |
| `event_deployment_preview` | `create_preview/preview` -> create/update preview commands |
| `event_deployment_revision` | `approve/provision` -> approve/provision commands |
| `managed_event_instance` | `adopt/bind_provider_resources/issue_registration_challenge/refresh_status/restart/redeploy` -> corresponding managed-instance commands |
| `managed_instance_registration` | `complete_registration` -> `CompleteManagedInstanceRegistrationCommand`, registration-challenge machine/bootstrap classification |
| `provider_reconciliation` | `reconcile_provider` -> `ReconcileManagedInstanceProviderCommand` |
| `provisioning_operation` | `cancel` -> `RequestProvisioningOperationCancellationCommand` |
| `support_grant` | `create/revoke` -> corresponding support-grant commands |
| `infrastructure_connection` | `create/validate/rotate_credential/disable/revoke` -> corresponding Coolify connection commands |

### A.4 Callback Parity and Deletion Ledger

Current external event parity is fixed as follows: `AwaitingApproval -> client_onboarding.accepted`, `Approved -> .approved`, `ExecutionScheduled -> .provisioning`, `RetryScheduled -> .retried`, `WaitingForProvider -> .waiting_for_provider`, `WaitingForEventRegistration -> .waiting_for_registration`, `WaitingForTenantProvisioning -> .waiting_for_tenant`, `Completed -> .completed`, `Failed -> .failed`, and `Cancelled -> .cancelled`. `Created` remains internal-only.

The approved envelope is `eventId`, `eventType`, `schemaVersion`, `occurredAt`, `partnerId`, optional `customerId`, `correlationId`, and minimal `data`. Useful business IDs and status URLs remain in `data`; transport-owned `deliveryId`, `subscriptionId`, and `deliveryStatusUrl` are removed. Payloads continue excluding onboarding/profile request JSON, endpoint/signing/provider credentials, customer contact data, external references, preview/preflight/profile hashes, provider responses, and one-time tokens.

| Disposition | Paths/capability | Owner |
|---|---|---|
| Keep | `Domain/Onboarding/ClientOnboarding.cs` order state/events; order event/outbox/audit/idempotency persistence and repositories | D.1-D.4 |
| Adapt | `Application/Features/Onboarding/ClientOnboardingFeature.cs` and `ClientOnboardingCallbackEnqueuer.cs` canonical event/payload/outbox boundary | D.1-D.8 |
| Replace/delete | `Domain/Onboarding/ClientOnboardingCallbacks.cs`; `ClientOnboardingCallbackDeliveryProcessor.cs`; `Infrastructure/Callbacks/ClientOnboardingCallbackSender.cs`; callback endpoint guard/policy; callback API endpoints/worker; callback health/backlog wiring | Replace D.1-D.9; delete D.10 after D.11 parity |
| Replace/delete | Callback subscription/delivery repository contracts/implementations/configurations, `callback_subscription_id`, tables/constraints, secret references, generated callback client methods/models, callback tests, and direct-callback sections of `docs/PARTNER_AUTOMATION.md` | D.3-D.10; regenerate authoritative client at D.10; docs D.12 |
| Keep immutable | Applied onboarding/callback migrations, including rollback guards | Never edit; D.3/D.10 add focused corrective migrations |

Existing-data cutover rule: D.10 first measures callback subscriptions, deliveries, non-null order bindings, and `client-onboarding.callback` outbox rows. Empty tables drop. Non-empty terminal rows preserve event identity, payload hash, correlation, occurrence, and terminal outcome in publication/audit. Pending unsent rows migrate the same identity and publish through Svix. Ambiguous legacy deliveries dead-letter and are never automatically resent. Endpoint URLs, HMAC secrets, and detailed attempts are not migrated. The old sender/worker/routes and Svix publisher never run concurrently.

### A.5 Provider/Fallback/Test-Double Ledger

| Disposition | Paths/capability | Owner |
|---|---|---|
| Keep | One concrete `ICoolifyClient -> CoolifyClient` registration, `CoolifyOptions`, `EventStackOptions`, provider reconciliation, manual deep links | E.1-E.9 and F.1 |
| Delete/constrain | `Client/Services/UnconfiguredFleetClient.cs` and fallback `TryAddScoped` registrations in `Client/Extensions/ServiceCollectionExtensions.cs` | E.1/E.5 require explicit host wiring and stable unavailable behavior; F.1 proves no runtime fallback remains |
| Keep | Blazor's explicit `FleetControlPlaneApiAdapter` bindings | E.1/E.5 |
| Keep | Test-only `DiscoveryOnlyCoolifyClient`, `RejectingCoolifyClient`, in-memory repositories, `NullAdministratorSenderProxy`, `NullFileProvider`, and `Fake<T>` harnesses | Unit/integration test assemblies only; F.1 architecture audit prevents production registration |
| Keep | Downstream Event topology in `EventDeploymentSpecification`, `CustomerProvisioningPolicy`, client contract mirrors, manifest builder, AppHost/Compose, Coolify generated schema/webhook fields, and infrastructure connection status | E.3 and F.1; topology is not runtime provider selection |

No production provider selector, factory, registry, plugin system, Local/InMemory/Null/DryRun/Composite provider, or alternate Coolify implementation exists. Do not create one. `Disabled`, local/external Cerbos, Keycloak, storage, email, and webhook fields found in downstream Event deployment models describe the product being provisioned or a connection lifecycle state; they are retained.

### A.6 Approval State

- Every identified path above has an implementation/deletion owner.
- Authentication, authorization, webhook, and infrastructure capabilities each have one mandatory runtime product and one failure model.
- Callback schema removal uses a new corrective migration with an explicit data-evidence branch; no applied migration is edited.
- Cerbos and Svix cutovers require real-provider parity/outage tests before local engines are deleted, and the old/new engines never run concurrently.
- **Owner approval:** Approved on 2026-07-14 by the explicit instruction to continue and fully implement the plan. Phase B may start; later tasks retain their named dependency and parity gates.

### Keep

- Private Interactive Server BFF, Keycloak authorization-code flow, protected opaque tickets, refresh lease and compare-and-swap rotation, server-only bearer forwarding, antiforgery, and no-replay reconnect behavior.
- Separate human, partner-machine, and registration-challenge authentication schemes.
- Owner-scoped repository queries, domain invariants, transaction boundaries, optimistic concurrency, idempotency, operation leases, audit, and support-grant persistence.
- Durable onboarding business events, canonical payload/hash intent, transactional outbox semantics, audit correlation, and stable event identity.
- Existing concrete `ICoolifyClient` boundary, provider reconciliation, and manual deep-link behavior for unavailable capabilities.
- One-shot migrator, management-only metrics, non-root/read-only deployment hardening, generated-contract discipline, and public/private repository boundary.
- Private `DESIGN.md` and HAL-only client affordance authority.

### Replace

- Generic per-request `IRequestAuthorizer<TRequest>` decision registrations with one authorization catalog, feature-owned context mapping, centralized Cerbos decision service, and batched HAL checks.
- Custom onboarding callback transport, HMAC secret ownership, endpoint management, retry scheduler, delivery-log ownership, worker, and related API/UI surfaces with Svix application/portal/message ownership.
- Coarse Keycloak realm role as complete human authority with private operator identity, status, application roles, relationships, and support-grant context.
- Missing initialization behavior with authenticated Keycloak identity plus one-time setup proof and permanent first-owner closure.

### Deleted After Proven Parity

- `HumanOperatorRequestAuthorizer<TRequest>` and `PartnerMachineRequestAuthorizer<TRequest>` local fine-grained decision engines were deleted in C.10.
- Generic `IRequestAuthorizer<TRequest>`/`AuthorizationDecision` contracts and all local/role fallback decision paths were deleted in C.10.
- `IClientOnboardingCallbackSender`, custom HTTP sender, callback HMAC secret lifecycle, subscription secret rotation, custom retry/delivery worker, local delivery history ownership, obsolete routes/models/generated surfaces/tests/docs.
- Any runtime Local/InMemory/Null/Disabled/DryRun/Composite provider, provider selector/factory/registry, or silent fallback discovered in Phase A.
- Superseded human setup-login/local-password/human API-key paths if Phase A finds any.

Applied migrations are never edited. Schema removal uses focused corrective migrations after parity and cutover evidence.

## Key Existing Files and Responsibilities

| Path | Status | Responsibility | Planned disposition |
|---|---|---|---|
| `src/Event.ControlPlane.Blazor/Program.cs` | Existing | Confidential OIDC/BFF composition | Keep; add mandatory dependency wiring only where required |
| `src/Event.ControlPlane.Blazor/Authentication/OidcSessionTokenService.cs` | Existing | Server token refresh and session validity | Keep |
| `src/Event.ControlPlane.Blazor/Authentication/ProtectedTicketStore.cs` | Existing | Protected persisted ticket, refresh lease, CAS | Keep |
| `src/Event.ControlPlane.API/Authentication/ControlPlaneJwtAuthenticationExtensions.cs` | Existing | Human/partner JWT schemes and validation | Keep/harden |
| `src/Event.ControlPlane.Application/Authorization/AuthorizationContracts.cs` | Active | Protected request marker and redacted authorization exception | Keep; generic local authorizer/decision types deleted |
| `src/Event.ControlPlane.Application/Authorization/PartnerMachineAuthorizationContracts.cs` | Active | Fixed partner permissions/scopes and protected request marker | Keep; contains no decision implementation |
| `src/Event.ControlPlane.Application/Authorization/HumanOperatorRequestAuthorizer.cs` | Deleted in C.10 | Former coarse local human decisions | Must not return |
| `src/Event.ControlPlane.Application/Authorization/PartnerMachineRequestAuthorizer.cs` | Deleted in C.10 | Former scope/binding local partner decision | Must not return |
| `src/Event.ControlPlane.Application/Behaviors/AuthorizationBehavior.cs` | Active | Central catalog/context/Cerbos enforcement point | Keep |
| `src/Event.ControlPlane.Application/ApplicationServicesRegistration.cs` | Active | Application composition without per-request authorizers | Keep |
| `src/Event.ControlPlane.Domain/Accounts/Accounts.cs` | Existing | Partner/customer accounts | Keep; add separate operator model |
| `src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingCallbackEnqueuer.cs` | Existing | Durable business-event/payload/outbox intent | Adapt to canonical Svix publication |
| `src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingCallbackDeliveryProcessor.cs` | Existing | Custom callback claims/retries/evidence | Delete after Svix worker parity |
| `src/Event.ControlPlane.Infrastructure/Callbacks/ClientOnboardingCallbackSender.cs` | Existing | Custom HMAC/SSRF-safe direct delivery | Delete after Svix cutover |
| `src/Event.ControlPlane.API/Onboarding/ClientOnboardingCallbackWorker.cs` | Existing | Custom callback worker | Delete after Svix worker parity |
| `src/Event.ControlPlane.Persistence/Configurations/OnboardingConfigurations.cs` | Existing | Callback subscription/delivery schema | Corrective migration and removal after cutover |
| `src/Event.ControlPlane.Infrastructure/Coolify/CoolifyClient.cs` | Existing | Concrete Coolify orchestration boundary | Keep |
| `src/Event.ControlPlane.AppHost/Program.cs` | Existing | Keycloak/PostgreSQL/migration/API/Blazor graph | Add real Cerbos and Svix resources/connections |
| `compose.production.yaml` | Existing | Production topology and hardening | Extend mandatory stack without provider switches |

## Proposed Boundaries

| Path | Layer | Purpose |
|---|---|---|
| `src/Event.ControlPlane.Domain/Accounts/OperatorAccounts.cs` | Domain | Operator identity, status, application roles, timestamps |
| `src/Event.ControlPlane.Application/Features/Initialization/` | Application | One-time setup proof, bootstrap session, first-owner closure |
| `src/Event.ControlPlane.API/Initialization/ControlPlaneInitializationEndpointExtensions.cs` | API | Authenticated initialization endpoints and stable problems |
| `src/Event.ControlPlane.Application/Authorization/ControlPlaneAuthorizationCatalog.cs` | Application | Request/relation/action/resource classification |
| `src/Event.ControlPlane.Application/Authorization/CerbosAuthorizationContracts.cs` | Application | Provider-named private decision primitives and `ICerbosDecisionClient` |
| `src/Event.ControlPlane.Infrastructure/Authorization/CerbosDecisionClient.cs` | Infrastructure | Official Cerbos transport boundary |
| `policies/cerbos/` | Policy | Private versioned resource policies and tests |
| `src/Event.ControlPlane.Application/Webhooks/ControlPlaneWebhookEventCatalog.cs` | Application | Bounded event catalog and schema ownership |
| `src/Event.ControlPlane.Domain/Webhooks/OutboundWebhookPublication.cs` | Domain | Durable publication lifecycle and evidence |
| `src/Event.ControlPlane.Application/Webhooks/ISvixMessagePublisher.cs` | Application | Provider-named Svix publish/reconcile boundary |
| `src/Event.ControlPlane.Infrastructure/Webhooks/SvixMessagePublisher.cs` | Infrastructure | Official Svix transport boundary |
| `tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/` | Tests | Real Keycloak/Cerbos/Svix integration and outage proof |
| `tests/Event.ControlPlane.OperationalTests/` | Tests | Mandatory-stack deployment, outage, restore, and recovery proof |

Proposed paths may change during Phase A if the existing feature boundary provides a clearer owner. Any change must be reflected in plan/context/tasks before code is added.

## Architecture Decisions

1. Mandatory dependencies are product architecture, not runtime plugin choices.
2. Provider-named ports are honest anti-corruption boundaries, not provider abstractions.
3. Keycloak owns identity and coarse admission; private persistence owns application identity and authority context.
4. Setup proof is one-time deployment control after Keycloak authentication, never an alternate login.
5. Cerbos owns fine-grained decisions through one centralized decision service; feature code contributes facts, not allow/deny logic.
6. Requests and HAL candidates use the same action/resource catalog and Cerbos truth.
7. Cerbos has no indefinite allow cache; outage is explicit unavailable and fail closed.
8. Control Plane retains transactional publication authority; Svix owns outbound endpoint/delivery/signing operations.
9. Partner accounts initially map to Svix applications; customer mappings require a concrete consumer contract.
10. Custom callback cutover is atomic after parity and real-provider proof; no dual runtime.
11. Local development and integration tests run real mandatory dependencies; fakes are unit-test-only.
12. Managed/external topology cannot change product capability or failure semantics.
13. Downstream public Event deployment fields are not Control Plane provider selectors and require evidence before deletion.
14. Coolify remains the one concrete orchestration boundary.
15. Operators use Pending/Active/Disabled lifecycle and fixed typed role assignments; no speculative membership tables.
16. Last-active-Owner enforcement locks the singleton initialization row; recovery is an audited offline app-stopped command and never reopens initialization.
17. Bootstrap proof is random, subject-bound, one-time, 10 minutes, and hash-only at rest; deployment secret remains outside application tables and rotates only while open.
18. Cerbos uses one closed request/relation catalog and one immutable read-only versioned bundle; 404/403/503 remain distinct.
19. Svix uses the exact ten-event catalog and publication UUID as event ID/idempotency key; automated ambiguity reconciliation stops at 12 hours.
20. AppHost may provision Keycloak/Cerbos/Svix but only connects to external Coolify.
21. Deletion of superseded code/config/schema/tests/docs is part of completion.

## Failure Semantics

| Dependency | Required behavior |
|---|---|
| Keycloak unavailable | Authenticated use unhealthy; no login, refresh, or alternate human authentication |
| Cerbos unavailable | Protected operations unavailable; stable 503; no mutation HAL links; no local or Keycloak-role fallback |
| Svix unavailable | Core transaction commits; publication remains durable and queued/degraded; no alternate sender |
| Coolify unavailable | Affected resource degraded; unsupported actions hidden; reconciliation/manual deep links retained; no alternate orchestrator |

## Constraints and Rules to Remember

- Domain/Application contain no Keycloak, Cerbos, Svix, Coolify, HTTP, EF, or SDK transport types.
- Provider-named ports define private primitives only and have one runtime implementation.
- Test doubles live in test assemblies and are never runtime registrations.
- Repositories return entities and owner-scoped queries remain defense in depth.
- Cerbos does not replace domain invariants, existence checks, state transitions, concurrency, idempotency, or DB constraints.
- HAL remains the only client action authority and must fail closed with Cerbos.
- Exact event bytes, schema, hash, identity, owner, idempotency, publication evidence, and audit remain Control Plane authority.
- No endpoint URL, signing secret, provider token/response body, one-time token, or unnecessary PII enters webhook payloads or local delivery state.
- No provider selector/factory/registry, local/null/disabled/dry-run/composite runtime, or fallback/downgrade behavior.
- No backward-compatibility aliases, dual routes, parallel engines, or deprecated DTO support.
- Never edit applied migrations; use focused corrective migrations.
- Preserve generated-source markers and regenerate from authoritative schemas.
- Public Event remains independently buildable and retains its own provider flexibility.
- Shared libraries require genuine repeated reuse and separate approval; no direct cross-repository project references.
- Future third-party contributions to copied/adapted or separately approved shared code require an explicit license/provenance review and CLA or equivalent contribution-policy decision before acceptance.
- Every new file follows the private repository ABOUTME convention.

## Official Guidance Recorded

- Cerbos `CheckResources` supports a principal with multiple resources and actions, enabling centralized request checks and bounded batch HAL decisions.
- Cerbos policies are versioned source, compiled and tested before deployment; policy tests include positive and negative principal/resource/action cases.
- Svix message creation accepts event identity/type/payload and `Idempotency-Key`; idempotency is the supported lost-response safety mechanism within its documented guarantee.
- Svix delivery is at least once; recipients dedupe stable event identity.
- Svix applications can map internal security-context IDs and App Portal keeps endpoint/signing management provider-owned.
- Aspire test hosting can start the real AppHost graph and await resource health; use it for provider integration and operational proof.

## Validation Baseline

Run projects individually in Release mode:

```bash
dotnet build --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Application.UnitTests/Event.ControlPlane.Application.UnitTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.API.IntegrationTests/Event.ControlPlane.API.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Infrastructure.IntegrationTests/Event.ControlPlane.Infrastructure.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Blazor.IntegrationTests/Event.ControlPlane.Blazor.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Migration.CharacterizationTests/Event.ControlPlane.Migration.CharacterizationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Architecture.Tests/Event.ControlPlane.Architecture.Tests.csproj --configuration Release --verbosity quiet
```

As phases add projects, append rather than replace:

```bash
dotnet test --project tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/Event.ControlPlane.PlatformDependencies.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.OperationalTests/Event.ControlPlane.OperationalTests.csproj --configuration Release --verbosity quiet
```

Provider-specific gates:

- `cerbos compile` and private policy tests.
- Private OpenAPI/generated-client determinism check.
- Real AppHost health and outage scenarios.
- Scoped provenance and public Event status verification.

## Current Risks and Owners

| Risk | Owner task |
|---|---|
| Missing path in callback deletion graph leaves two delivery engines | A.4, A.6, D.10, F.1 |
| Private operator model conflicts with partner/customer concepts | B.1-B.3 |
| Setup proof accidentally becomes human authentication | B.4-B.12 |
| Cerbos context mapping omits owner/support/lifecycle facts | C.1-C.5, C.8, C.11 |
| Cerbos outage is misclassified as deny or falls back | C.6-C.7, C.11, E.5, E.9 |
| Svix lost-response behavior is overclaimed | D.5-D.8, D.11 |
| Webhook payload leaks secrets or excessive PII | D.1-D.4, D.11, F.1 |
| Custom callback schema/data deletion loses required audit evidence | A.4, D.3, D.10 |
| Managed/external topology becomes runtime provider selection | A.5, E.1-E.4, F.1 |
| Real-provider tests are replaced by fakes for convenience | B.10, C.11, D.11, E.9, F.1 |
| Mandatory stack recovery order is incomplete | E.6-E.9 |
| Public Event gains a private dependency | F.2 |

## Handoff Notes

### Handoff - 2026-07-14 Europe/Brussels

- **Current state:** Mandatory Phases A-F are complete at 56/56; the Event-reference alignment backlog is active with 0/11 resumed tasks and A.1 current.
- **Next action:** Continue only in Event-reference alignment A.1 Freeze Runtime/OpenAPI Posture Inventory.
- **Blockers:** No current mandatory-stack startup, authorization-parity, or deletion blocker remains. External Coolify live verification is opt-in because credentials are deployment-owned and no fake AppHost resource is permitted.
- **Modified files:** F.4 updates all six durable workstream documents and adds the final Architecture handoff guard; the public Event worktree was not modified.
- **Validation:** Final mandatory acceptance, policy, generated-contract, real-provider/full-stack, provenance, build, diagnostics, and diff gates pass. Architecture includes the final handoff guard. F.2 public/private boundary evidence remains authoritative.
- **Documentation impact:** The alignment workstream is no longer paused; it resumes at A.1 without duplicating mandatory provider work.
- **Risks:** Real external Coolify evidence requires deployment-owned opt-in credentials; no local substitute is allowed.
- **Notes for next contributor/agent:** Work only from alignment A.1 and its dependency graph. Preserve public/private independence and the completed mandatory provider boundaries. No mandatory capability or implementation task remains.

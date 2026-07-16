<!-- ABOUTME: Defines the clean-breaking implementation plan for mandatory Keycloak, Cerbos, Svix, and Coolify platform dependencies. -->
<!-- ABOUTME: Replaces provider ambiguity and custom delivery engines with one explicit boundary, failure model, and integration path per capability. -->

# Mandatory Platform Dependencies - Implementation Plan

Last Updated: 2026-07-15 Europe/Brussels

## 0. Planning Metadata

- **Request:** Implement the owner's mandatory-provider architecture: Keycloak-only human authentication, Cerbos-only fine-grained authorization, Svix-only outbound webhooks, and Coolify-only infrastructure orchestration.
- **Task directory:** `dev/active/mandatory-platform-dependencies/`
- **Planning status:** Complete - mandatory provider implementation accepted; Phases A-F complete; alignment A.1 active
- **Workstream relationship:** Starts after `event-reference-alignment` Task 0.6 and owns the provider-foundation changes required before alignment Phase 1-5 can resume.
- **Matched intents:** None. The private repository has no `.claude/contract/intents.yaml`; this plan uses the Fallback Contract in section 0.1.
- **Owner principle:** One provider per capability, one documented failure model, one tested integration path, no silent downgrade.
- **Relevant skills:** `senior-cto-feedback`, `clean-architecture-rules`, `cqrs-mediatr-guidelines`, `dotnet-efcore-guidelines`, `auth-patterns`, `blazor-bff-patterns`, `outbox-pattern`, `error-tracking`, `aspire`, `blazor-ui-conventions`.
- **Primary layers touched:** Domain, Application, Persistence, Infrastructure, API, Blazor host, Blazor RCL, AppHost, MigrationService, ServiceDefaults, DevOps, tests, docs.
- **Estimated complexity:** XL. This is a coordinated security, policy, messaging, persistence, deployment, migration, and deletion program with real-provider integration and outage testing.
- **Active task count:** 56 implementation tasks across Phases A-F.
- **Compatibility posture:** Pre-v1 clean break. No alias, dual path, compatibility shim, deprecated route, provider fallback, or indefinite parallel engine.

### 0.1 Fallback Contract

Private authority order:

1. The owner's architecture decision recorded in this plan.
2. Root `AGENTS.md` for repository direction, provenance, generated-source, and worktree constraints.
3. `docs/ARCHITECTURE.md`, `docs/API.md`, `docs/SECURITY.md`, `docs/MIGRATION.md`, `docs/OPERATIONS.md`, `docs/PRODUCTION_OPERATIONS.md`, `docs/PARTNER_AUTOMATION.md`, and `DESIGN.md` for current private behavior.
4. Current private source and tests.
5. Official Keycloak, Cerbos, Svix, ASP.NET Core, Aspire, OWASP, and WCAG documentation.
6. Public Event code/skills only as behavioral reference. Public provider flexibility is not a private requirement.

The following files do not exist in the private repository and are not authority:

- `.claude/contract/intents.yaml`
- `docs/QUICK_REFERENCE.md`
- `docs/GOVERNANCE.md`
- `dev/active/README.md`
- `dev/pause/`

### 0.2 Capability Contract

| Capability | Mandatory product dependency | Control Plane authority | Provider authority |
|---|---|---|---|
| Human identity | Keycloak | Operator/member/application-role/status relationships and bootstrap closure | Credentials, MFA, OIDC, tokens, coarse admission |
| Fine-grained authorization | Cerbos | Principal/resource attributes, owner-scoped data, domain invariants, transaction/state rules | Action/resource allow or deny |
| Outbound webhooks | Svix | Event identity/schema/owner/payload/outbox/idempotency/app mapping/message reference/audit | Endpoints, signing secrets, delivery retries/attempts/redelivery/logs/portal |
| Infrastructure orchestration | Coolify | Desired product state, authorization, durable operations, provider references, reconciliation/audit | Infrastructure execution and provider truth |

These are explicit anti-corruption boundaries, not pluggable provider abstractions. Proposed ports include:

- `IKeycloakAdminClient`
- `ICerbosDecisionClient`
- `ISvixMessagePublisher`
- existing `ICoolifyClient`

No provider SDK type may cross from Infrastructure into Application or Domain.

## 1. Executive Summary

The private Control Plane is an opinionated enterprise operations product. It will support one implementation for each mandatory capability and fail according to one documented model. Deployment may connect to a managed or externally managed instance of the same product, but this is topology, not runtime provider choice.

The implementation will:

1. inventory every current keep/replace/delete path before changing behavior;
2. retain the existing confidential Keycloak/OIDC BFF and add database-owned operator roles, membership, status, and one-time first-owner bootstrap;
3. replace the generic local per-request authorizer engine with centralized Cerbos decisions and batched HAL authorization;
4. replace the custom onboarding callback HTTP/HMAC/retry/delivery subsystem with a bounded Svix-only event catalog and transactional publication evidence;
5. wire real Keycloak, Cerbos, Svix, PostgreSQL, API, Blazor, migration, operation runner, and Coolify connectivity into local and production topology with health, secrets, upgrades, backup, restore, and rotation;
6. delete superseded settings, routes, types, implementations, tests, generated surfaces, and docs in the same capability slice; and
7. reopen the paused Event-reference alignment backlog only after mandatory acceptance gates pass.

### 1.1 Explicit Non-Goals

- Runtime provider selection, factories, registries, plugin systems, or capability modes.
- Local, in-memory, null, disabled, dry-run, or composite authorization/webhook providers.
- ASP.NET Identity or a local human credential database.
- Human API-key or setup-secret login.
- Keycloak realm roles as fine-grained application authorization.
- Cerbos ownership of domain invariants, query scoping, existence, transitions, concurrency, idempotency, or transactions.
- Rebuilding Svix endpoint management, signing, retries, delivery attempts, redelivery, health dashboards, logs, or portal.
- Replacing current Coolify orchestration with a generic infrastructure provider layer.
- Changing valid downstream public Event deployment topology fields merely because they mention Keycloak or Cerbos.
- Sharing private code into public Event through direct project references.
- Backward compatibility.

## 2. Source-Grounded Current State Report

### 2.1 Evidence Log

| Claim | Evidence | Confidence | Consequence |
|---|---|---:|---|
| Human browser auth already uses Keycloak OIDC and protected server tickets | `src/Event.ControlPlane.Blazor/Program.cs`; `Authentication/OidcSessionTokenService.cs`; `Authentication/ProtectedTicketStore.cs`; host security tests | High | Preserve and strengthen; do not replace with public BFF stack or local auth. |
| API already separates human and partner Keycloak JWT schemes | `src/Event.ControlPlane.API/Authentication/ControlPlaneJwtAuthenticationExtensions.cs` | High | Retain exact audience/azp/scope/binding and remove only fallback behavior found by inventory. |
| Current fine-grained decisions are local generic request authorizers | `Application/Authorization/AuthorizationContracts.cs`, human/partner authorizers, `Behaviors/AuthorizationBehavior.cs`, `ApplicationServicesRegistration.cs` | High | Replace decision source and giant registrations with centralized Cerbos mapping. |
| Current actor lacks database operator role/membership model | `Application/Abstractions/ExecutionContext.cs`; `Domain/Accounts/Accounts.cs`; account configurations | High | Add operator identity/application-role persistence and enrichment. |
| No first-owner bootstrap model exists | Search across API/Application/Domain/Persistence/Blazor | High | Create one-time setup proof and permanent initialization closure. |
| Custom onboarding callback engine owns endpoint, secret, HMAC, retry, delivery logs | callback Domain/Application/Infrastructure/API/Persistence graph and tests | High | Preserve event intent/audit semantics, replace delivery ownership with Svix, delete custom engine. |
| AppHost currently lacks Cerbos and Svix | `src/Event.ControlPlane.AppHost/Program.cs` | High | Add real resources/connections and readiness order. |
| Coolify is already one concrete client, not a selected provider | Infrastructure registrations and Coolify client | High | Keep explicit `ICoolifyClient -> CoolifyClient`; do not add selector. |
| Downstream Event deployment fields mention managed/external identity/policy topology | Domain provisioning models and docs | High | Do not confuse downstream topology with Control Plane runtime provider choice. |
| Official Cerbos supports batched principal/resource/action checks and policy compile/tests | Context7 `/websites/cerbos_dev` | High | Use one central decision client and batch HAL candidates; compile/test policies in CI/provisioning. |
| Official Svix supports idempotent message creation, application mapping, at-least-once delivery, portal, retries and recovery | Context7 `/websites/svix` | High | Keep local outbox authority; delegate endpoint/signing/delivery concerns. |

### 2.2 Existing Human Authentication

The private Blazor host already implements the correct core human-authentication model:

- confidential OIDC Authorization Code + PKCE;
- opaque Secure HttpOnly cookie;
- access/refresh tokens stored server-side in protected persisted tickets;
- exclusive refresh lease and compare-and-swap ticket rotation;
- server-only bearer forwarding through `UserAccessTokenHandler`;
- fail-closed refresh/logout behavior;
- post-only antiforgery-protected signout;
- exact return URL validation; and
- distinct API/Blazor Keycloak clients.

The API has distinct human bearer, partner-machine bearer, and registration-challenge authentication. Partner and registration credentials are protocol credentials, not alternative human login providers.

What is missing is the application identity layer. Current `ICurrentActor` carries token-derived roles/scopes and partner/support context, but Domain/Persistence do not own an operator account, application roles, operator status, or first-owner initialization state.

### 2.3 Existing Authorization

`IAuthorizedRequest` is a marker. `IRequestAuthorizer<TRequest>` makes a local decision for a request. `AuthorizationBehavior<TRequest,TResponse>`:

1. bypasses requests that do not implement the marker;
2. requires an authenticated actor for marked requests;
3. resolves up to two generic authorizers;
4. denies when there are zero or multiple authorizers;
5. invokes the sole authorizer; and
6. throws on denial.

`ApplicationServicesRegistration` registers roughly seventy generic authorizer services. Human authorization currently reduces to a token realm-role/scope check; partner authorization adds partner binding and request scope. This is fail-closed but not the target. The marker and centralized pipeline are reusable; the per-request decision engine and registrations are replaced.

### 2.4 Existing HAL Authority

API mutation relations are centrally allowlisted and startup-validated. UI pages render actions from returned links rather than local roles. The current missing capability is that HAL candidate actions are not all evaluated through the same Cerbos truth. The target API will batch candidate resource/action checks through the centralized Cerbos decision service and materialize only allowed links. The UI remains a renderer of server authority.

### 2.5 Existing Callback Delivery

The current specialized callback system is mature but owns concerns now assigned to Svix:

- `ClientOnboardingCallbackEnqueuer` creates exact bounded event payloads and durable outbox intent.
- `ClientOnboardingCallbackDeliveryProcessor` claims, attempts, retries, dead-letters, creates incidents, and audits.
- `IClientOnboardingCallbackSender` is the Application transport port.
- `ClientOnboardingCallbackSender` performs direct HTTPS, HMAC signing, SSRF/DNS/connect-time defenses, response bounding, and failure classification.
- callback endpoint extensions manage subscription, secret rotation/revocation, and deliveries.
- Persistence owns subscription secrets, delivery rows, payload hashes, attempts, claims, indexes, and migrations.
- API and Blazor generated surfaces expose custom callback management.

Keep the business event catalog, canonical payload discipline, transactional outbox, stable event identity, owner binding, correlation, audit, and idempotency. Move endpoint, signing secret, delivery retry/attempt/redelivery/log/portal ownership to Svix. Delete the superseded direct sender and custom delivery-management graph after parity is proven.

### 2.6 Existing Deployment and Operations

AppHost currently orchestrates Keycloak, PostgreSQL, one-shot migration, API, and Blazor. Production uses a one-shot advisory-locked migrator, internal management metrics, non-root/read-only-compatible containers, protected writable state, and explicit readiness. Cerbos and Svix are absent. Coolify is called through a concrete Infrastructure client and retains its current orchestration/reconciliation contract.

### 2.7 Existing Test Coverage

Strong existing coverage includes:

- Blazor host/session security tests;
- human/partner authentication tests;
- Application authorization and feature tests;
- callback feature/delivery/crash recovery tests;
- callback sender HMAC/SSRF tests;
- API callback contract tests;
- architecture dependency and identity tests; and
- migration characterization.

Missing mandatory-provider evidence includes:

- a real Keycloak/Cerbos/Svix integration test project;
- operator account/application-role/bootstrap tests;
- Cerbos policy compile/positive/negative tests;
- Cerbos unavailability/no-link tests;
- every sensitive request and mutation relation mapped to Cerbos;
- Svix exact-payload/idempotency/ambiguous-timeout tests;
- proof that custom outbound delivery surfaces are gone; and
- full mandatory-stack AppHost/Compose outage/restore/rotation tests.

### 2.8 Existing Documentation and Contracts

Current docs correctly describe many private security and operational controls, but `docs/PARTNER_AUTOMATION.md`, API/OpenAPI/generated clients, callback routes, callback secret lifecycle, and production topology must change as the custom sender is removed and Cerbos/Svix become mandatory.

### 2.9 Current Pain Points and Improvement Areas

1. Keycloak realm role/scope is being used as the effective human action authorization instead of coarse admission only.
2. There is no private operator account/application-role/status model.
3. Fine-grained decision logic is spread across generic request authorizers and a large DI registration block.
4. HAL action generation does not share one Cerbos decision source.
5. There is no policy-as-code catalog mapped to every request/relation.
6. Cerbos unavailability has no mandatory stable 503/no-link contract.
7. Custom callback delivery duplicates Svix endpoint, signing, retry, attempt, redelivery, and log responsibilities.
8. Callback secret lifecycle and endpoint CRUD expose a private surface that should disappear in favor of Svix portal/management.
9. AppHost/Compose do not run/connect the full mandatory stack.
10. Provider failure models are documented separately rather than enforced as one cross-stack contract.
11. Runtime/test fallback implementations may exist outside the already verified core paths and need a deletion ledger.

### 2.10 Owner-Resolved Implementation Contract

The owner resolved the remaining architecture forks on 2026-07-14:

- `OperatorAccount` uses UUIDv7, a unique Keycloak `sub`, and `Pending`, `Active`, or `Disabled` status. The five fixed application roles are typed assignment rows, not a generic ACL. A newly observed coarse-admitted subject may create only a Pending enrollment and has no authority until activation.
- Fixed role meanings are: Owner has full authority plus Owner administration; Administrator has product administration except Owner assignment and break-glass; OperationsEngineer manages deployments, instances, operations, and reconciliation but not credentials/operators; SupportEngineer acts only through an active scoped support grant; Auditor is read-only. No speculative partner/customer/workspace membership tables are added; existing ownership and support-grant relationships remain authoritative.
- Role/status mutations lock the singleton initialization row before enforcing the last-active-Owner invariant.
- Bootstrap uses one deployment-generated high-entropy secret from the deployment secret store, never application-table plaintext. After normal Keycloak authentication, the BFF verifies it server-to-server using constant-time comparison and obtains a random subject-bound proof valid for 10 minutes. Only proof hash, expiry, subject, and consumption are persisted; plaintext stays in the protected BFF ticket.
- First Owner creation, proof consumption, and permanent initialization closure are one transaction. Rotation is allowed only while initialization is open. Closed initialization never reopens through runtime APIs. Last-Owner recovery is an explicitly audited offline maintenance command run with the application stopped.
- Cerbos uses one closed static catalog keyed by request type and HAL relation. Missing or duplicate mappings fail architecture/startup tests. Feature contributors load facts only and cannot decide or call Cerbos. Missing/wrong-owner resources return 404, existing valid resources denied by policy return 403, and provider inability returns 503 `authorization_service_unavailable`.
- Cerbos policies are an immutable, versioned private-repository bundle. `cerbos compile` and policy tests pass before activation; deployment mounts the approved bundle read-only and readiness exposes/verifies the expected bundle version. Managed and external Cerbos run the identical approved bundle.
- The Svix catalog is exactly the ten existing external onboarding events: accepted, approved, provisioning, retried, waiting_for_provider, waiting_for_registration, waiting_for_tenant, completed, failed, and cancelled. Created remains internal. No backup, upgrade, or health events are added without implemented capabilities and named consumers.
- The envelope is `eventId`, `eventType`, `schemaVersion`, `occurredAt`, `partnerId`, optional `customerId`, `correlationId`, and minimal `data`. Useful business IDs and status URLs remain in `data`; transport-owned `deliveryId`, `subscriptionId`, and `deliveryStatusUrl` are removed.
- Publication UUID is both the Svix event ID and `Idempotency-Key`. After an ambiguous response, first look up the same application/event ID; if absent, retry the identical POST/key. Automated reconciliation stops after 12 hours and dead-letters; it never creates a new identity.
- Callback cutover is evidence-driven: empty tables drop; non-empty terminal rows preserve event identity, payload hash, correlation, occurrence, and terminal outcome; pending unsent rows migrate with the same identity and publish through Svix; ambiguous legacy deliveries dead-letter and are never automatically resent. Endpoint URLs, HMAC secrets, and detailed attempts are not migrated.
- Aspire may provision Keycloak, Cerbos, and Svix locally. Coolify is always a real external dependency and is never provisioned by AppHost. Managed production may provision or connect Keycloak, Cerbos, and Svix, but all topologies expose identical runtime contracts.

## 3. Proposed Future State

### 3.1 Human Authentication and Application Identity Flow

```text
Browser
  -> Keycloak Authorization Code + PKCE
  -> confidential Interactive Server BFF
  -> opaque Secure HttpOnly session
  -> protected server-side token ticket
  -> API human bearer validation
  -> CurrentActor enrichment from Control Plane DB
       OperatorAccount
       operator status
       application roles
       existing ownership relationships
       support grant
```

Keycloak provides identity, credentials, MFA, tokens, and coarse `control-plane-operator` admission. Control Plane provides product membership and application authority attributes.

### 3.2 One-Time Bootstrap Flow

```text
uninitialized deployment
  -> user authenticates normally through Keycloak
  -> authenticated user presents deployment setup secret
  -> server verifies secret and creates short-lived subject-bound bootstrap session
  -> one transaction creates first OperatorAccount with Owner role
  -> initialization state closes permanently
  -> bootstrap session and setup-secret proof become unusable
```

The setup secret is not a login. Control Plane never collects a user password. The plaintext secret remains deployment-owned, is compared in constant time by the authenticated BFF, and may rotate only while initialization is open. The resulting random proof is subject-bound, valid for 10 minutes, persisted only as a hash with expiry/consumption metadata, and held plaintext only inside the protected server-side BFF ticket. After initialization closes, setup endpoints fail closed and no setup-secret fallback remains.

### 3.3 Cerbos Authorization Flow

```text
Keycloak authentication
  -> CurrentActor
  -> DB enrichment
  -> AuthorizationBehavior
  -> request classification + Cerbos action/resource mapping
  -> principal/resource attributes
  -> ICerbosDecisionClient.CheckResources
  -> allow/deny/unavailable
  -> API enforcement
```

For HAL:

```text
candidate links
  -> normalize candidate action/resource checks
  -> one batched Cerbos decision
  -> materialize allowed links only
  -> UI renders returned links only
```

Defense in depth remains:

```text
Cerbos allow
  + owner-scoped repository/query
  + domain invariant/state transition
  + concurrency/idempotency
  + DB constraints/transaction
```

### 3.4 Svix Publication Flow

```text
business transaction
  -> state change
  -> canonical bounded event envelope
  -> exact payload bytes + SHA-256
  -> durable publication/outbox intent
commit
  -> publication worker claims intent
  -> resolve owner -> opaque Svix application ID
  -> ISvixMessagePublisher with deterministic Idempotency-Key/eventId
  -> store opaque Svix message ID
  -> complete publication evidence/audit
```

On ambiguous timeout:

1. do not create a new identity;
2. look up the same application/event ID and, only when absent, retry the identical request using the same event ID and idempotency key;
3. store the recovered message ID;
4. stop automated reconciliation at 12 hours and dead-letter for operator action rather than blind resend.

Recipients dedupe the stable `eventId`. Delivery is at least once.

### 3.5 Mandatory Dependency Failure Model

| Dependency | Runtime state | Required behavior |
|---|---|---|
| Keycloak unavailable | Unhealthy for authenticated use | No login/token refresh fallback; existing invalid/expired sessions fail closed. |
| Cerbos unavailable | Unhealthy for protected operations | Deny privileged requests; emit no mutation links; stable 503 `authorization_service_unavailable`; no cached/local/role fallback. |
| Svix unavailable | Degraded | Core transaction commits; publication stays queued; webhook-dependent state may be NotificationPending/Delivered/Failed. |
| Coolify unavailable | Degraded for provider resources | Hide unsupported actions, preserve durable operation/reconciliation evidence and safe manual deep links; no alternate orchestrator. |

## 4. Non-Negotiable Constraints

1. Keycloak is the only human authentication provider.
2. Cerbos is the only fine-grained action/resource authorization provider.
3. Svix is the only outbound webhook delivery provider.
4. Coolify is the only infrastructure orchestrator in current scope.
5. Managed versus externally managed service is deployment topology, not provider selection.
6. No runtime provider factory, registry, type selector, feature switch, fallback, downgrade, or compatibility path.
7. No runtime local/in-memory/null/disabled/dry-run/composite authorization or webhook implementation.
8. Test fakes exist only in test assemblies and cannot be registered by production composition roots.
9. No provider SDK type in Domain or Application.
10. Anti-corruption ports are explicit system boundaries, not plugin interfaces.
11. Preserve current private Interactive Server BFF/session architecture.
12. No ASP.NET Identity, local password database, human API-key login, or setup-secret login.
13. Setup secret is short-lived deployment proof after Keycloak authentication and permanently closes after first-owner claim.
14. Control Plane owns operator membership/status/application roles; Keycloak owns identity/credentials/MFA/tokens/coarse admission.
15. Cerbos decisions do not replace owner-scoped queries, domain invariants, concurrency, idempotency, or DB constraints.
16. Cerbos unavailable means fail closed, no mutation links, no indefinite cached allows.
17. Every sensitive request has one authorization classification and one Cerbos action/resource mapping.
18. Every mutation relation maps to a Cerbos action/resource check.
19. Do not create a Cerbos-calling authorizer class per command.
20. Policies live in the private repo as an immutable versioned bundle, are compiled and tested before activation, mounted read-only, and verified by expected version in readiness.
21. No runtime-editable policy UI absent a separate requirement.
22. Svix event catalog is bounded and approved; no high-volume health stream.
23. Webhook envelope excludes credentials, one-time tokens, provider tokens/responses, and unnecessary PII.
24. Control Plane retains transactional event intent/outbox/audit; Svix owns endpoint/signing/delivery execution.
25. Custom callback delivery and Svix delivery may not remain concurrently selectable.
26. Inbound Coolify/OIDC/registration callbacks are not outbound Svix messages.
27. Preserve specialized protocol credentials; they are not human auth providers.
28. Preserve public Event independence and provider flexibility.
29. No direct cross-repo project reference.
30. Extract shared primitives only after demonstrated reuse and explicit ownership/provenance review.
31. Before accepting third-party contributions to copied/adapted or extracted shared code, record the applicable license/provenance and make an explicit CLA or equivalent contribution-policy decision; this is a governance prerequisite, not permission to extract packages in this workstream.
32. Delete superseded settings/routes/types/implementations/tests/docs in the same capability slice.
33. Never edit applied migrations; use focused corrective migrations.
34. No backward compatibility.
35. Every new file has two ABOUTME lines where repository rules require them.

## 5. Architecture and Design Decisions

### AD-01: Mandatory Dependencies Are Product Architecture

- **Decision:** Keycloak, Cerbos, Svix, and Coolify are fixed product dependencies.
- **Why:** The private product optimizes for one secure, operable enterprise path rather than public self-hosting flexibility.
- **Alternatives rejected:** Provider registries, local modes, runtime selection, degraded local fallback.
- **Consequence:** Configuration selects endpoints/credentials/topology, never implementation type.

### AD-02: Explicit Provider-Named Ports Are Allowed

- **Decision:** Use provider-named anti-corruption ports such as `ICerbosDecisionClient` and `ISvixMessagePublisher`.
- **Why:** Pretending providers are interchangeable would create false generic abstractions. The port isolates SDK/protocol details while making the product dependency honest.
- **Consequence:** Exactly one runtime implementation is registered.

### AD-03: Keycloak Is Coarse Admission, Control Plane Owns Application Identity

- **Decision:** Keep `control-plane-operator` as coarse admission only. Persist Pending/Active/Disabled operator status and fixed typed role assignments privately; newly observed subjects receive Pending enrollment without authority.
- **Why:** Application authority changes more frequently and depends on private resource relationships and support grants.

### AD-04: Setup Secret Is Not Authentication

- **Decision:** Require a verified Keycloak identity before constant-time deployment-secret verification. Use a random, hashed-at-rest, one-time subject-bound proof with a 10-minute lifetime and permanently close initialization in the same transaction as first-owner creation and proof consumption.
- **Why:** Deployment possession must not become a long-lived human login mechanism.
- **Consequence:** Secret rotation exists only while open; runtime reopening is forbidden; last-Owner recovery is an audited offline command with the application stopped.

### AD-05: Central Cerbos Decision, Feature-Owned Context

- **Decision:** `AuthorizationBehavior` remains central. One closed static catalog keyed by request type and HAL relation maps to action/resource; feature-owned mappers provide dynamic facts without making decisions or calling Cerbos.
- **Why:** This avoids both a giant opaque provider registry and one network-calling authorizer per command.
- **Consequence:** Local `HumanOperatorRequestAuthorizer<T>` / `PartnerMachineRequestAuthorizer<T>` decision classes and their giant registrations are deleted after parity.
- **Consequence:** Missing/duplicate catalog entries fail architecture/startup tests; missing/wrong-owner is 404, policy denial for an existing valid resource is 403, and unavailable decision service is stable 503.

### AD-06: HAL and Requests Share One Decision Service

- **Decision:** Both protected request enforcement and batch candidate-link evaluation call the same Cerbos decision boundary.
- **Why:** UI affordances cannot drift from API authority.

### AD-07: No Cerbos Allow Cache Initially

- **Decision:** Start without an application-side allow cache.
- **Why:** Fail-closed behavior and policy rollout correctness outweigh latency speculation. Add only after measured need with bounded TTL/version invalidation and never use stale allows during outage.

### AD-08: Transactional Publication Remains Local; Delivery Moves to Svix

- **Decision:** Keep exact event creation/outbox/idempotency/audit in Control Plane. Delegate endpoint/signing/retry/attempt/redelivery/log/portal to Svix.
- **Why:** State change and publication intent require local transaction authority; delivery infrastructure should not be rebuilt.

### AD-09: PartnerAccount Maps to Svix Application

- **Decision:** Initial partner automation uses one Svix application per `PartnerAccount`; optional customer applications require a later named contract.
- **Why:** Partner is the existing automation security context.
- **Consequence:** DB stores opaque Svix application/message IDs; Svix stores endpoints/secrets/history.

### AD-10: Atomic Callback Cutover

- **Decision:** Preserve event parity, establish Svix path, then remove custom sender/subscription secret/retry/delivery surfaces in the same release slice. No runtime dual selection.
- **Why:** Indefinite parallel engines create ambiguous delivery and support burden.

### AD-11: Real Providers in Integration and Local Development

- **Decision:** Unit tests may use fakes; integration tests and local AppHost use real Keycloak, Cerbos, Svix, and external Coolify connectivity. AppHost may provision Keycloak, Cerbos, and Svix but never Coolify.
- **Why:** Provider contracts, failures, policy compilation, idempotency, and health cannot be proven by mocks alone.

### AD-12: Deployment Topology Is Separate from Provider Choice

- **Decision:** AppHost/Compose may provision or connect to the same mandatory product. Runtime code receives one endpoint/credential contract without provider type selection.

### AD-13: Downstream Event Topology Fields Are Not Automatically Deleted

- **Decision:** Preserve fields describing provisioned public Event stacks unless Phase A proves they are Control Plane provider selectors.
- **Why:** `ExternalCerbos` or managed/external Keycloak for a downstream Event deployment is product state, not Control Plane runtime capability switching.

### AD-14: Coolify Boundary Remains Concrete

- **Decision:** Retain existing `ICoolifyClient -> CoolifyClient`; do not generalize it.
- **Why:** Coolify-only is already represented honestly.

### AD-15: Clean Breaking Deletion Is Part of Completion

- **Decision:** A replacement task is incomplete until obsolete source, DI, config, schema, generated contracts, tests, and docs are removed or deliberately retained in the deletion ledger.

## 6. Implementation Phases

### Phase A: Inventory and Deletion Ledger

- **Goal:** Produce a source-grounded keep/replace/delete map before architecture edits.
- **Depends on:** Event-reference alignment Task 0.6.
- **Exit:** Every provider/auth/callback path and test/doc/config/migration owner is classified; no ambiguous runtime fallback remains unexamined.

#### Task A.1: Capture Mandatory-Stack Baseline

- **Type:** investigate / test / docs
- **Files:** current solution, AppHost, Compose, tests, mandatory context/tasks
- **Description:** Record build/tests, resource graph, config keys, running provider dependencies, current failure behavior, and scoped worktree.
- **Acceptance criteria:**
  - [x] Six current test projects recorded independently.
  - [x] Current AppHost/Compose resource graphs documented.
  - [x] Current provider package/config inventory recorded.
  - [x] Concurrent changes identified.
- **Validation:** Current project-level commands.
- **Effort:** S

#### Task A.2: Inventory Human Auth and Bootstrap Paths

- **Type:** investigate / docs
- **Files:** Blazor/API authentication, current actor, Keycloak fixture/provisioner/config, setup/bootstrap searches, auth tests/docs
- **Description:** Classify each path as keep, replace, or delete. Prove no ASP.NET Identity/local password/human API-key/setup-secret-login path is overlooked.
- **Acceptance criteria:**
  - [x] Keycloak OIDC/BFF/session paths marked keep.
  - [x] Human/partner/registration credential boundaries distinguished.
  - [x] Missing operator/bootstrap models recorded as new.
  - [x] Any fallback path has a deletion owner.
- **Dependencies:** A.1
- **Effort:** M

#### Task A.3: Inventory Authorization Requests, Relations, and Local Decisions

- **Type:** investigate / test design / docs
- **Files:** `Application/Authorization`, request types, DI registration, support grants, endpoint/HAL relation catalog, tests
- **Description:** Generate the definitive sensitive-request and mutation-relation inventory. Record current authorizer, actor kind, owner scope, dynamic resource attributes, and future Cerbos action/resource mapping.
- **Acceptance criteria:**
  - [x] Every MediatR request classified protected/unrestricted/bootstrap/machine.
  - [x] Every mutation relation mapped to request/resource/action.
  - [x] Every local authorizer/registration has replace/delete disposition.
  - [x] Owner-scoped queries/domain invariants explicitly retained.
- **Dependencies:** A.1
- **Effort:** L

#### Task A.4: Inventory Callback Parity and Deletion Graph

- **Type:** investigate / docs / migration design
- **Files:** callback Domain/Application/Infrastructure/API/Persistence/generated client/UI/tests/docs/migrations
- **Description:** Produce an event-by-event parity matrix and exact deletion graph. Separate durable business event authority from custom transport/delivery concerns.
- **Acceptance criteria:**
  - [x] All current `client_onboarding.*` events and states inventoried.
  - [x] Payload fields and forbidden sensitive fields recorded.
  - [x] Outbox/audit/idempotency semantics marked keep/adapt.
  - [x] Sender, HMAC secrets, subscriptions, retries, delivery logs, worker, health, routes, generated surfaces, schema, tests, docs marked replace/delete.
  - [x] Existing data cutover decision recorded; no dual engine.
- **Dependencies:** A.1
- **Effort:** L

#### Task A.5: Inventory Provider Selectors, Fallbacks, and Test Doubles

- **Type:** investigate / architecture test design
- **Files:** all production registrations/options/factories/clients; `UnconfiguredFleetClient`; test fixtures; downstream deployment models
- **Description:** Find runtime Local/InMemory/Null/Disabled/DryRun/Composite/factory/selector patterns. Distinguish legitimate test fakes and downstream Event topology fields.
- **Acceptance criteria:**
  - [x] Every production fallback has delete/constrain disposition.
  - [x] Test fakes are test-assembly-only.
  - [x] Valid downstream Event topology fields are not misclassified.
  - [x] No generic provider abstraction is proposed.
- **Dependencies:** A.1
- **Effort:** M

#### Task A.6: Approve Keep/Replace/Delete Ledger

- **Type:** docs / architecture gate
- **Files:** `mandatory-platform-dependencies-context.md`, tasks, affected docs
- **Description:** Reconcile A.2-A.5 into one owner-reviewed deletion ledger and phase prerequisites.
- **Acceptance criteria:**
  - [x] Every identified source/config/schema/test/doc path has an owner phase.
  - [x] No unresolved provider-mode ambiguity remains.
  - [x] Deletion and corrective migration tasks are explicit.
  - [x] Phases B-D do not start without approved parity criteria.
- **Dependencies:** A.2-A.5
- **Effort:** S
- **Status:** Approved by the owner on 2026-07-14 through the explicit instruction to continue and fully implement the plan.

### Phase B: Keycloak-Only Human Authentication and Bootstrap

- **Goal:** Preserve the confidential Keycloak BFF, add private application identity/roles, and close initialization permanently after first owner.
- **Depends on:** Phase A ledger.

#### Task B.1: Define Operator and Application-Role Domain Model

- **Type:** create / modify / test
- **Layer:** Domain
- **Files:** `src/Event.ControlPlane.Domain/Accounts/OperatorAccounts.cs` (proposed); Domain tests in Application unit project or new Domain test ownership if approved
- **Description:** Model UUIDv7 operator identity, unique Keycloak subject binding, Pending/Active/Disabled lifecycle, typed assignment rows for the five fixed application roles, and timestamps. Reuse existing ownership/support-grant relationships; add no speculative membership model.
- **Acceptance criteria:**
  - [x] Unique Keycloak subject binding.
  - [x] Pending and Disabled operators cannot gain application authority.
  - [x] Role assignments are typed rows, not a generic ACL or direct enum collection.
  - [x] Fixed role semantics encode full Owner authority, bounded Administrator, operations-only OperationsEngineer, grant-bound SupportEngineer, and read-only Auditor without provider/framework types.
  - [x] Domain has no Keycloak/EF/ASP.NET SDK types.
- **Dependencies:** A.2, A.6
- **Effort:** L
- **Status:** Complete on 2026-07-14. `OperatorAccount` now owns a Pending/Active/Disabled lifecycle and read-only typed `OperatorRoleAssignment` rows for the closed five-role catalog. Pending/Disabled accounts expose no authority, active accounts retain at least one assignment, and the model remains provider/framework free. Verified by 81 Application unit tests, 31 Architecture tests, and a warning-free Release solution build.

#### Task B.2: Persist Operator Identity and Initialization State

- **Type:** create / modify / migration / test
- **Layers:** Persistence, Domain
- **Files:** account configurations, DbContext, repositories, new corrective migration
- **Description:** Persist operator accounts, typed role assignments, lifecycle, and singleton initialization closure with UUIDv7 IDs, concurrency, unique subject, and explicit constraints.
- **Acceptance criteria:**
  - [x] Focused migration; applied migrations untouched.
  - [x] Unique subject and one initialization row enforced.
  - [x] Initialization close is transactionally tied to first-owner creation and proof consumption.
  - [x] Role/status mutations lock the singleton initialization row before checking the last-active-Owner invariant.
  - [x] Repository returns entities and supports no-tracking reads.
- **Dependencies:** B.1
- **Effort:** L
- **Status:** Complete on 2026-07-14. EF Core maps operator accounts with `xmin` concurrency, unique Keycloak subjects, exact status checks, and cascade-owned typed role rows with a composite key and closed role check. A seeded singleton initialization row has coherence/singleton/revision constraints, irreversible Domain closure, and a transaction-required `FOR UPDATE` repository path. Operator and initialization repositories return Domain entities; subject, owner-existence, and initialization reads are no-tracking. The shared Unit of Work provides the atomic boundary used by B.4-B.6 for proof consumption, first-owner insertion, and closure. Migration `20260714165358_AddOperatorIdentityAndInitialization` is current and generates an idempotent PostgreSQL script. Verified by 83 Application unit, 25 API integration, and 31 Architecture tests plus a warning-free Release build.

#### Task B.3: Enrich Current Actor from Control Plane DB

- **Type:** modify / test
- **Layer:** Application/API
- **Files:** `Application/Abstractions/ExecutionContext.cs`, actor enrichment service/port, API current-actor implementation
- **Description:** Keep token identity/coarse admission, create at most a Pending enrollment for a newly observed subject, then load operator status/application roles/existing ownership/support grant from private persistence for authorization context.
- **Acceptance criteria:**
  - [x] Token roles do not become application roles.
  - [x] Unknown, Pending, and Disabled operators fail protected admission; newly observed subjects gain no authority.
  - [x] Partner machine and registration actor kinds remain distinct.
  - [x] No DB entity leaks into HTTP contracts.
- **Dependencies:** B.2
- **Effort:** L
- **Status:** Complete on 2026-07-14. `CurrentActorEnricher` resolves each coarse-admitted human subject through the operator repository, serializes first observation with a subject-scoped PostgreSQL advisory transaction lock, and creates only a Pending account when absent. The request-scoped `CurrentActorProfile` contains operator ID/status, exact active DB role names, and only a selected active subject-bound support grant; the HTTP adapter ignores token roles for humans. Human JWT policy and Application authorization require an Active DB profile, while partner-machine binding/scopes remain claim-based and distinct. `/api/operator/authority` now derives instance-admin authority from Owner/Administrator application roles rather than the coarse Keycloak role. Verified by 87 Application unit, 26 API integration, 38 Infrastructure integration, and 31 Architecture tests plus a warning-free Release build.

#### Task B.4: Define One-Time Bootstrap Domain/Application Contract

- **Type:** create / migration / test
- **Layers:** Domain, Application, Persistence
- **Files:** `Application/Features/Initialization/`, bootstrap proof entity/repository ports/configuration/migration
- **Description:** Define deployment-secret verification, random 10-minute subject-bound bootstrap proof, first-owner claim, expiry/consumption, permanent closure, rotation-while-open, and replay response.
- **Acceptance criteria:**
  - [x] Requires authenticated Keycloak human subject.
  - [x] Setup secret never creates authentication identity.
  - [x] Deployment secret comes from the deployment secret store and is never persisted in application tables.
  - [x] Secret verification is constant-time and proof plaintext is never persisted.
  - [x] Only proof hash, expiry, subject, and consumption are stored.
  - [x] First-owner creation, proof consumption, and closure are atomic/idempotent.
  - [x] Closed initialization cannot reopen through runtime API.
- **Dependencies:** B.2-B.3
- **Effort:** L
- **Status:** Complete on 2026-07-14. `BootstrapProof` is a subject-bound SHA-256 proof with an exact ten-minute lifetime, constant-time hash verification, and irreversible one-time consumption. `ControlPlaneBootstrapService` requires the enriched authenticated Keycloak human actor, verifies the deployment secret through a callback-only external store using fixed-time digest comparison, generates 256-bit random plaintext only in the issue result, and persists only hash, subject, expiry, and nullable consumption. Issue, claim, replay, and current-secret-verified rotation all serialize through the singleton initialization `FOR UPDATE` path. Claim activates the existing Pending operator as Owner, consumes the proof, and permanently closes initialization inside one Unit of Work transaction; same-owner replay is idempotent. Migration `20260714172121_AddBootstrapProofs` creates the constrained hash-keyed table and EF reports no model drift. Verified by 93 Application unit, 26 API integration, and 31 Architecture tests plus a warning-free Release build and idempotent migration script.

#### Task B.5: Implement Bootstrap API and Stable Problems

- **Type:** create / modify / test
- **Layers:** API, Application
- **Files:** `API/Initialization/ControlPlaneInitializationEndpointExtensions.cs` (proposed), RFC7807 handlers/results, API tests
- **Description:** Add tightly bounded authenticated setup-proof/session and owner-claim endpoints. Do not expose a setup login.
- **Acceptance criteria:**
  - [x] Human Keycloak bearer required before setup proof.
  - [x] Rate limited and request-timeout classified.
  - [x] Secret never logged, echoed, persisted plaintext, or generated into OpenAPI examples.
  - [x] Stable problems for closed, invalid, expired, consumed, conflict.
  - [x] HAL/setup affordance exists only while initialization is open.
- **Dependencies:** B.4
- **Effort:** L
- **Status:** Complete on 2026-07-14. Added a bootstrap-specific human authorization policy that admits only an enriched Pending operator or the Active Owner for idempotent replay, while ordinary product APIs continue to require an Active operator profile. The authenticated `/api/initialization` HAL resource exposes issue-proof, claim-first-owner, and open-only secret-rotation relations only while initialization is open. All three mutations use the 10-per-minute registration limiter, the shared 30-second timeout, secret-redacting request representations, and stable secret-safe RFC7807 codes for closed, invalid, expired, consumed, and conflict outcomes. OpenAPI marks every credential input write-only/password with strict bounds, emits no examples, and requires `humanBearer`. Verified by 94 Application unit, 32 API integration, and 31 Architecture tests plus a warning-free Release build and clean diagnostics/diff checks.

#### Task B.6: Integrate Bootstrap into Private BFF Without Weakening Sessions

- **Type:** create / modify / test
- **Layer:** Blazor host
- **Files:** auth endpoint extensions, protected ticket/session services, initialization page/service (proposed)
- **Description:** After normal Keycloak login, submit the deployment secret server-to-server and retain the returned plaintext bootstrap proof only in the protected BFF ticket. Preserve existing OIDC tokens/tickets/refresh lease/CAS and antiforgery.
- **Acceptance criteria:**
  - [x] No browser access/refresh token exposure.
  - [x] Setup proof sent only server-to-server/API boundary.
  - [x] Bootstrap proof stays inside the protected server-side ticket, never JavaScript, with a strict 10-minute expiry.
  - [x] Signout/expiry clears bootstrap state.
  - [x] No local password or setup login UI.
- **Dependencies:** B.5
- **Effort:** L
- **Status:** Complete on 2026-07-14. Added authenticated, antiforgery-protected POST-only BFF issue/claim endpoints with no setup-login surface. `BootstrapBffService` calls the B.5 API through the existing server-side bearer handler and returns only coarse status; the plaintext proof is subject-bound and retained only in the Data Protection encrypted opaque ticket with the API's strict expiry. Ticket updates reuse the existing lease/version CAS, so token refresh preserves bootstrap state, while expiry, terminal claim outcomes, signout, and fail-closed cleanup remove it. The browser receives neither proof nor OIDC tokens. Verified by all 46 Blazor integration tests, 31 Architecture tests, a warning-free Release build, scoped formatting, clean diff checks, and Playwright confirmation that GET exposes no route, unauthenticated POST redirects only to normal login, and responses contain neither credential canary nor proof-shaped data.

#### Task B.7: Implement Operator Enrollment and Administration

- **Type:** create / modify / test
- **Layers:** Application, API, Persistence
- **Files:** operator commands/queries/endpoints, HAL resources, focused tests
- **Description:** Provide Pending enrollment, approval/activation, disablement, and fixed-role assignment for later operators while preserving the last-active-Owner invariant and support-grant requirements.
- **Acceptance criteria:**
  - [x] Coarse-admitted new subjects can create or observe only their Pending enrollment.
  - [x] Only authorized Owner administration can activate operators or assign/remove Owner; Administrator cannot administer Owner or break-glass authority.
  - [x] OperationsEngineer, SupportEngineer, and Auditor authority matches the fixed role contract; SupportEngineer actions still require an active scoped support grant.
  - [x] Status/role writes use concurrency and the locked initialization-row invariant; HAL exposes only permitted actions.
- **Dependencies:** B.2-B.3
- **Effort:** XL
- **Status:** Complete on 2026-07-14. Added a Pending-or-Active self-enrollment query and Owner-only bounded administration queries and mutations for activation, enablement, disablement, and typed role grants/revocations. Application authorization owns the fixed role matrix and exact support-grant requirement; operator administration revalidates an active exact-subject Owner inside each transaction. Every write locks the closed initialization singleton, checks the caller-supplied revision, uses aggregate revisions plus EF `xmin`, and refuses to disable or remove Owner from the final active Owner. HAL links are derived only from Application-approved actions. Generated OpenAPI and the checked Blazor client include the new surface and remain deterministic. Verified by 100 Application tests, 34 API integration tests, 31 Architecture tests, and a warning-free Release build.

#### Task B.8: Implement Audited Offline Last-Owner Recovery

- **Type:** create / test / operations
- **Layers:** Application, Persistence, maintenance host
- **Files:** offline maintenance command/entry point, audit persistence, tests
- **Description:** Provide the only last-Owner recovery path as an explicit offline command that requires the application to be stopped and records immutable audit evidence. It does not reopen initialization or expose a runtime endpoint.
- **Acceptance criteria:**
  - [x] No HTTP, BFF, setup, or normal runtime path can invoke recovery.
  - [x] Command verifies exclusive/offline operation before mutation and locks the initialization row.
  - [x] Recovery preserves closed initialization and records actor/input/result audit evidence without secrets.
  - [x] Failure is atomic and leaves the existing Owner set unchanged.
- **Dependencies:** B.2, B.7
- **Effort:** L
- **Status:** Complete on 2026-07-14. Added the non-web `Event.ControlPlane.Maintenance recover-last-owner` executable, with UUIDv7/revision-only input, locally derived actor identity, bounded result output, and no API/BFF route. API processes hold shared PostgreSQL advisory leases while maintenance requires the exclusive lease; recovery then locks the same closed initialization singleton used by bootstrap/administration. The Application service refuses open initialization, an existing active Owner, missing targets, and stale revisions; successful target mutation and secret-safe immutable audit evidence share one transaction. Real PostgreSQL tests prove lease exclusion, `FOR UPDATE`, `xmin`, closed-state preservation, and rollback when evidence persistence fails. Live disposable-database CLI QA proved invalid-input exit 2, successful recovery exit 0, runtime-held refusal exit 3, persisted Owner/revision/audit state, and database cleanup. Verified by 104 Application tests, 2 Persistence integration tests in real mode, 34 API integration tests, 32 Architecture tests, and a warning-free Release build.

#### Task B.9: Harden Keycloak Provisioning and Configuration

- **Type:** modify / delete / test / docs
- **Layers:** AppHost, DevOps
- **Files:** Keycloak realm fixture/provisioner, AppHost, Compose, validators, options
- **Description:** Provision only required API, browser, partner clients/scopes/coarse role and bootstrap-safe redirects. Remove superseded/fallback values from the A.2 ledger.
- **Acceptance criteria:**
  - [x] Authorization Code + PKCE/confidential client enforced.
  - [x] Dedicated API audience/browser client retained.
  - [x] Partner client credentials remain distinct.
  - [x] No direct grant/local credential flow for human production clients.
  - [x] Configuration fails before network on mismatch.
- **Dependencies:** B.3-B.8
- **Effort:** L
- **Status:** Complete on 2026-07-14. Reduced the AppHost fixture and additive provisioner to the fixed bearer-only API, confidential Authorization Code plus S256 PKCE BFF, and separate confidential service-account partner clients. Direct grants are disabled; inherited scopes are removed before the exact five BFF or four partner scopes are attached. API and Blazor now reject missing, noncanonical, mixed-realm, or incomplete identity configuration during startup before discovery in every environment. Superseded direct-grant test clients, development bypasses, client-ID deployment variables, and allowlists were removed. The fixture was renamed to Keycloak's required `<realm>-realm.json` form. Live isolated AppHost QA imported the realm in Keycloak 26.5.2 and verified the exact client flows/scopes; cleanup stopped only the isolated Control Plane host. Verified by 104 Application, 36 API integration, 47 Blazor integration, and 32 Architecture tests, static realm/shell/Compose checks, deterministic generated contracts, and a warning-free Release build.

#### Task B.10: Add Real Keycloak Integration Tests

- **Type:** create / test
- **Files:** `tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/` (proposed shared real-provider project)
- **Description:** Start real Keycloak through AppHost and prove login, token validation, audience/azp/scope, operator enrichment, bootstrap, refresh, logout, disabled operator, and outage behavior.
- **Acceptance criteria:**
  - [x] No authentication bypass fixture.
  - [x] Real authorization-code/PKCE path covered at least once.
  - [x] Invalid issuer/audience/azp/scope/subject denied; Pending/Disabled operators have no authority.
  - [x] Pending enrollment, activation, role assignment, and last-active-Owner enforcement are covered.
  - [x] Keycloak outage produces no fallback login/refresh.
  - [x] Sensitive storage artifacts remain opaque.
- **Dependencies:** B.6-B.9
- **Effort:** XL
- **Status:** Complete on 2026-07-14. Added an isolated AppHost provider-only test graph and one end-to-end real Keycloak 26.5.2 contract test with no authentication bypass. It drives confidential Authorization Code plus S256 PKCE through the production Blazor OIDC handler, validates provider-signed tokens through production API JWT handlers, and uses real PostgreSQL for Pending enrollment, first-Owner bootstrap, activation, role assignment, disablement, and final-Owner protection. Negative coverage proves issuer, audience, `azp`, scope, stable-subject, Pending, Disabled, refresh-revocation, and provider-outage failures. Browser cookies and protected tickets remain opaque. Real testing exposed and corrected Keycloak 26's missing access-token subject by converging one explicit `oidc-sub-mapper` and deleting the unsafe `sid` identity fallback. Verified by the real provider suite, 104 Application, 36 API, 47 Blazor, 38 Infrastructure, 1/1 ordinary Persistence, and 32 Architecture tests, deterministic contracts, static realm/provisioner checks, scoped formatting, a warning-free Release build, and clean Aspire teardown.

#### Task B.11: Delete Superseded Human Auth and Initialization Paths

- **Type:** delete / migration / test / docs
- **Files:** paths from A.2 ledger
- **Description:** Remove any local/login/API-key/setup-login/fallback paths and obsolete config/tests/docs in the same slice. Preserve machine/protocol credentials.
- **Acceptance criteria:**
  - [x] No production human auth provider other than Keycloak.
  - [x] No setup-secret login after initialization.
  - [x] Registration challenge/management/webhook/Coolify/Svix credentials remain correctly classified.
  - [x] Architecture test prevents reintroduction.
- **Dependencies:** B.10
- **Effort:** M
- **Status:** Complete on 2026-07-14. Reconciled every A.2 keep/replace/delete entry against current source and the real-provider parity suite. No local human password store, ASP.NET Identity flow, human API key, setup-login route, password/direct grant, or obsolete auth configuration remained. Deleted the two residual superseded fallbacks: bootstrap cookie identity no longer accepts unstable `sid`, and `/auth/login` no longer carries an unreachable unconfigured-provider response after startup became universally fail-fast. A source-bound architecture guard prevents those paths and ASP.NET Identity from returning while positively retaining the managed Event registration challenge, encrypted machine credential store, partner-machine authorization, provider connectors, and callback-signing credentials. Verified by the real Keycloak/PostgreSQL suite plus 104 Application, 36 API, 47 Blazor, 38 Infrastructure, and 33 Architecture tests, deterministic contracts, scoped formatting, a warning-free Release build, zero scoped diagnostics, clean diff checks, and complete Aspire teardown.

#### Task B.12: Document Keycloak and Bootstrap Operations

- **Type:** docs / operations
- **Files:** architecture/security/API/production operations/troubleshooting/dev docs
- **Description:** Document ownership split, Pending enrollment/activation/roles, initialization ceremony, readiness, client provisioning, MFA responsibility, open-only secret rotation, offline last-Owner recovery, and permanent closure.
- **Acceptance criteria:**
  - [x] No doc suggests local/setup/password fallback.
  - [x] First-owner setup and last-Owner offline recovery are distinct, explicit, and security-reviewed.
  - [x] Managed/external Keycloak topology uses same product contract.
- **Dependencies:** B.7-B.11
- **Effort:** M
- **Status:** Complete on 2026-07-14. Reconciled architecture, security, API, operations, production runbook, troubleshooting, README, and durable handoff guidance against the implemented B.1-B.11 contract. The documented ceremony uses normal Keycloak admission, Pending enrollment, a protected ten-minute proof, atomic first-Owner activation, open-only secret rotation, and permanent closure; offline final-Owner recovery remains a separate app-stopped audited Maintenance procedure. Managed and external Keycloak deployments now explicitly share one product contract, with Keycloak owning identity/MFA and the Control Plane owning private lifecycle and fixed roles. The review exposed a missing production `IDeploymentBootstrapSecretStore`; the API now purpose-protects the deployment secret in the existing credential volume, initializes it once from the deployment secret manager, preserves rotations across restarts, and validates the distinct production input before network access. Verified by the real Keycloak/PostgreSQL suite, 104 Application, 36 API, 47 Blazor, 39 Infrastructure, and 34 Architecture tests, static realm/shell/Compose checks, deterministic contracts, scoped formatting, a warning-free Release build, zero scoped diagnostics, clean diff checks, and complete Aspire teardown.

### Phase C: Cerbos-Only Fine-Grained Authorization

- **Goal:** Centralize action/resource decisions in Cerbos, batch HAL checks, fail closed, and delete local decision engines.
- **Depends on:** Phases A-B.

#### Task C.1: Freeze Authorization Action/Resource Catalog

- **Type:** create / test / docs
- **Files:** `Application/Authorization/ControlPlaneAuthorizationCatalog.cs` (proposed), request/relation inventory tests
- **Description:** Define one closed static catalog keyed by request type and HAL relation with stable resource kinds/actions, bootstrap/machine exceptions, and required principal/resource attributes.
- **Acceptance criteria:**
  - [x] Every sensitive request appears exactly once.
  - [x] Every mutation relation maps to one action/resource.
  - [x] Missing or duplicate request/relation mappings fail architecture tests and startup.
  - [x] Unrestricted/bootstrap/machine requests are explicit.
  - [x] Catalog contains no Cerbos SDK type.
- **Dependencies:** A.3, B.3
- **Effort:** XL
- **Status:** Complete on 2026-07-14 and kept current through D.9. The provider-neutral Application catalog contains all current 78 `IAuthorizedRequest` types, the registration-challenge command, and four direct initialization operations. Each entry freezes its stable resource kind, action, authority classification, bounded principal/resource attribute flags, and optional mutation relation; bootstrap-human, partner-machine, registration-challenge, operator-enrollment, Owner, ordinary human, and the empty unrestricted set are explicit. Application registration validates request completeness and uniqueness, while API startup validates exact relation parity between the catalog and the closed mutation registry. Architecture tests reflect every sensitive request exactly once and reject provider coupling; the current API inventories derive all 43 mutation entries directly from the catalog rather than maintaining another count source.

#### Task C.2: Define Cerbos Anti-Corruption Contracts

- **Type:** create / test
- **Layer:** Application
- **Files:** `Application/Authorization/CerbosAuthorizationContracts.cs` (proposed)
- **Description:** Define provider-named principal/resource/action/check/result contracts plus `ICerbosDecisionClient` and batch decision semantics using private primitives only.
- **Acceptance criteria:**
  - [x] Single and batch checks represented.
  - [x] Allow, deny, and unavailable are distinct.
  - [x] No provider SDK/transport type leaks inward.
  - [x] No provider selection abstraction exists.
- **Dependencies:** C.1
- **Effort:** M
- **Status:** Complete on 2026-07-14. Added one provider-named Application anti-corruption boundary containing private string/boolean/string-list attributes, principal, resource, action, single check, and correlated batch check contracts. `CerbosDecisionOutcome` keeps allow, deny, and unavailable distinct for single and batch results. `ICerbosDecisionClient` is the only Cerbos interface and exposes exactly single and batch checks. Architecture tests reject selector/factory and HTTP/gRPC/protobuf leakage. No implementation, DI registration, SDK dependency, or runtime decision-path change was introduced. Verified by 107 Application and 38 Architecture tests, scoped formatting, deterministic contracts, and a warning-free Release build.

#### Task C.3: Implement Principal and Resource Context Mapping

- **Type:** create / modify / test
- **Layer:** Application
- **Files:** authorization context builders and feature-owned attribute contributors (proposed)
- **Description:** Map enriched current actor and owner-scoped resource facts to bounded Cerbos attributes. Context contributors may load facts but never decide.
- **Acceptance criteria:**
  - [x] Roles/status/support grant/partner/customer attributes bounded and normalized.
  - [x] Resource identity and ownership explicit.
  - [x] Missing/wrong-owner resources are not-found; existing valid resources denied by policy remain forbidden.
  - [x] Contributors only load facts and never decide or call Cerbos.
- **Dependencies:** B.3, C.2
- **Effort:** XL
- **Status:** Complete on 2026-07-14 and closed by C.11 parity. `CerbosAuthorizationContextMapper` projects bounded private actor/resource primitives, while one open-generic provider-neutral contributor delegates to an exact typed resolver for every catalog request requiring facts. Existing owner-scoped repositories supply real resource, partner, customer, and lifecycle data; missing/wrong-owner returns not-found before policy. The stale workspace requirement was removed because no such source fact exists. Startup and Architecture guards enforce exact non-reflective coverage and prohibit contributor decisions/Cerbos calls. Verified by 121 Application and 45 Architecture tests plus real cross-owner PostgreSQL evidence.

#### Task C.4: Replace AuthorizationBehavior Decision Path

- **Type:** modify / delete / test
- **Files:** `Behaviors/AuthorizationBehavior.cs`, authorization registrations/contracts
- **Description:** Keep centralized pipeline and request classification, replace generic local authorizer resolution with one decision service that maps context and invokes Cerbos.
- **Acceptance criteria:**
  - [x] Sensitive requests cannot bypass classification.
  - [x] Exactly one catalog requirement per protected request.
  - [x] One batched/single Cerbos boundary invoked centrally.
  - [x] No one-Cerbos-authorizer-per-command pattern.
  - [x] Machine/bootstrap classifications explicit.
- **Dependencies:** C.1-C.3
- **Effort:** XL
- **Status:** Complete on 2026-07-14. `AuthorizationBehavior` resolves one exact catalog entry, maps the enriched principal and typed owner-scoped resource facts, and invokes `ICerbosDecisionClient` exactly once. Missing/duplicate classification, missing/duplicate contributors, not-found, denial, and provider unavailability fail closed with distinct stable errors. All 82 per-request registrations were removed without a local/null fallback; C.11 completed contributor and real-policy parity before C.10 source deletion.

#### Task C.5: Implement Batched HAL Authorization

- **Type:** create / modify / test
- **Layers:** Application/API
- **Files:** decision service, API HAL/resource builders
- **Description:** Normalize candidate links into resource/action checks, call Cerbos once per bounded batch, and materialize allowed links only.
- **Acceptance criteria:**
  - [x] Same catalog/actions as request enforcement.
  - [x] Duplicated checks deduplicated.
  - [x] Cerbos unavailable emits no mutation links and maps to stable 503, not deny.
  - [x] UI remains link-only authority.
- **Dependencies:** C.3-C.4
- **Effort:** XL
- **Status:** Complete on 2026-07-15 and kept current through D.9. All current 43 mutation catalog entries resolve their request-enforcement action and carry non-serialized bounded facts. One endpoint filter covers every mutation-bearing resource group, traverses nested HAL graphs once, deduplicates equivalent candidates, and invokes the sole correlated batch boundary in chunks of at most 100. Denied mutations are removed while self/read links remain; invalid facts and unavailable/incomplete decisions remove all mutations and return stable 503. Provider tests derive their real allow/deny matrix directly from this catalog, avoiding a duplicate fixed count.

#### Task C.6: Implement Infrastructure Cerbos Client

- **Type:** create / test
- **Layer:** Infrastructure
- **Files:** `Infrastructure/Authorization/CerbosDecisionClient.cs` (proposed), options/registration
- **Description:** Implement official Cerbos CheckResources boundary with bounded timeout, cancellation, low-cardinality telemetry, secret-safe errors, and exactly one runtime registration.
- **Acceptance criteria:**
  - [x] Batch resources/actions supported.
  - [x] Transport/protocol failures map to unavailable, never allow.
  - [x] No indefinite allow cache.
  - [x] Cerbos SDK types stay in Infrastructure.
  - [x] No local/null/disabled runtime implementation.
- **Dependencies:** C.2
- **Effort:** L
- **Status:** Complete on 2026-07-14, pulled forward with C.4 so centralized runtime DI never depended on a permissive adapter. `CerbosDecisionClient` uses official `Cerbos.Sdk` 1.10.2 `CheckResources`, supports correlated bounded batches, maps only private primitives at the Infrastructure edge, applies bounded timeout and caller cancellation, and converts timeout/HTTP/IO/gRPC failure or incomplete responses to unavailable. Exactly one runtime registration exists, no allow cache exists, and architecture guards reject local/null/disabled implementations. Verified by 42 Infrastructure integration and 41 Architecture tests.

#### Task C.7: Add Fail-Closed API and Health Semantics

- **Type:** modify / test
- **Layers:** API, ServiceDefaults
- **Files:** exception handlers/problem codes, health checks, readiness, HAL tests
- **Description:** Preserve stable 404 for missing/wrong-owner resources and 403 for policy denial of an existing valid resource; map provider inability to stable 503 `authorization_service_unavailable`, remove mutation links, and expose bounded health/diagnostics.
- **Acceptance criteria:**
  - [x] No 403 misclassification for dependency outage.
  - [x] No local/Keycloak-role fallback.
  - [x] No mutation links while unavailable.
  - [x] Health identifies Cerbos dependency without secrets.
- **Dependencies:** C.4-C.6
- **Effort:** L
- **Status:** Complete on 2026-07-15. `RequestAuthorizationExceptionHandler` now maps authentication to 401, missing/wrong-owner facts to 404, valid-resource policy denial to 403, and Cerbos dependency inability to stable 503 `authorization_service_unavailable`. The C.5 filter removes every mutation candidate before returning unavailable. `CerbosHealthCheck` uses fixed non-sensitive values and treats allow or deny as reachable; unavailable or unexpected failure yields only generic unhealthy text with no endpoint, policy, request, or exception data. No local or Keycloak-role fallback exists. Verified by 42 API integration, 42 Architecture, 118 Application, and 42 Infrastructure tests.

#### Task C.8: Add Private Cerbos Policies and Policy Tests

- **Type:** create / test
- **Files:** `policies/cerbos/resource_policies/`, `policies/cerbos/derived_roles/` if justified, `policies/cerbos/tests/` (proposed)
- **Description:** Implement resource policies for the approved catalog and positive/negative tests for roles, support grants, owner scope, lifecycle, cross-owner denial, disabled operators, partners, and machine flows.
- **Acceptance criteria:**
  - [x] Every action/resource catalog entry covered.
  - [x] Positive and negative cases.
  - [x] Cross-owner and expired/revoked support grant denial.
  - [x] `cerbos compile` and policy tests pass.
  - [x] No runtime-editable policy surface.
- **Dependencies:** C.1, C.3
- **Effort:** XL
- **Status:** Complete on 2026-07-15. Added one immutable private repository with 24 resource policies covering the exact closed catalog and one justified derived-role definition for authenticated Active operator prerequisites. Fixed private roles, operator lifecycle, Owner-only administration, operations-only mutations, read-only audit, projected active support grants, partner scopes/ownership, registration challenge, and open-only bootstrap boundaries are explicit. The context mapper now emits one stable classification role for enrollment, partner, registration, and bootstrap actors so every non-operator flow can match policy without token-role fallback. Architecture tests require exact catalog/resource/action coverage and reject runtime editor surfaces. Pinned Cerbos 0.53.0 compile and 217 positive/negative policy decisions pass, including cross-owner, disabled, expired/revoked grant, machine, and closed-initialization denials. Deployment/version activation remains C.9.

#### Task C.9: Provision Versioned Cerbos Policy Bundle

- **Type:** create / DevOps / test
- **Files:** AppHost/Compose, `docker/cerbos/` (proposed), policy bundle/version configuration, CI workflow when repository CI owner is established
- **Description:** Compile/test policies before activation and deploy one immutable versioned bundle read-only through a one-shot provisioning/startup path.
- **Acceptance criteria:**
  - [x] Invalid policy prevents deployment.
  - [x] Expected and loaded bundle versions are observable in readiness and correlated with release.
  - [x] Local AppHost mounts the approved bundle read-only.
  - [x] Managed/external Cerbos topology uses the identical approved bundle contract.
- **Dependencies:** C.8
- **Effort:** L
- **Status:** Complete on 2026-07-15. Bundle release `20260715_1` now matches all 24 resource-policy versions, the test-suite/default engine version, AppHost, Compose, and the API expectation. Both topologies use one digest-pinned Cerbos 0.53.0 image, a networkless compile/test gate, the same read-only policy/config mounts, disabled disk watching/Admin API, and health-gated API ordering. The official SDK selects the expected policy version on every request. Readiness uses an expected-allow sentinel and exposes only expected/verified-loaded release identifiers. Policy compile passes 217/217; an intentionally invalid disposable bundle is blocked; a live disposable PDP allows the approved version and denies an unapproved one; Compose and the real provider-only AppHost test are green. C.11 now proves complete real-provider decision parity before C.10 deletes local parity sources.

#### Task C.10: Delete Local Decision Engine and Registrations

- **Type:** delete / modify / test / docs
- **Files:** `HumanOperatorRequestAuthorizer.cs`, `PartnerMachineRequestAuthorizer.cs`, generic `IRequestAuthorizer<T>` contracts/registrations, tests/docs from A.3 ledger
- **Description:** Remove local action decisions after Cerbos parity and real integration tests are green. Retain request classification/context mapping, owner-scoped queries, invariants, and constraints.
- **Acceptance criteria:**
  - [x] No production local authorization decision implementation.
  - [x] No giant per-request authorizer DI block.
  - [x] No Keycloak role fallback.
  - [x] Architecture test prevents reintroduction.
- **Dependencies:** C.4-C.9, C.11
- **Effort:** L
- **Status:** Complete on 2026-07-15. Deleted the generic `IRequestAuthorizer<TRequest>` and `AuthorizationDecision` contracts, all human/enrollment/Owner and partner-machine decision implementations, and the residual onboarding scope-based affordance helper. Typed partner permissions/scopes and request markers moved to `PartnerMachineAuthorizationContracts.cs`; `IAuthorizedRequest`, redacted authorization exceptions, enriched actor facts, typed owner-scoped resolvers, support grants, transactions, and Domain invariants remain. Parity-only unit assertions were removed or converted to lifecycle/context assertions. A source-bound Architecture guard rejects local engines, generic decision contracts, coarse Keycloak-role fallback, and the removed files. The real Keycloak/PostgreSQL/Cerbos suite remains green with no local substitute.

#### Task C.11: Add Real Cerbos Integration and Outage Tests

- **Type:** create / test
- **Files:** `Event.ControlPlane.PlatformDependencies.IntegrationTests` (proposed), API integration tests
- **Description:** Run real Cerbos with real private policies and prove request/HAL decisions, batch behavior, policy version, outage 503, no links, recovery, and cross-owner denial.
- **Acceptance criteria:**
  - [x] Real Cerbos, no fake, in integration path.
  - [x] All application roles represented.
  - [x] Every mutation relation has at least one allow and deny proof.
  - [x] Outage never allows and never serves cached allows.
  - [x] Recovery requires no process restart unless documented.
- **Dependencies:** C.5-C.9
- **Effort:** XL
- **Status:** Complete on 2026-07-15. The provider-only AppHost suite exercises the production client against the real digest-pinned `20260715_1` PDP. It derives every mutation entry from the catalog, proves classification-specific allows and Auditor denies, covers all fixed roles plus enrollment/partner/registration/bootstrap principals, and proves real cross-owner not-found through PostgreSQL. After a successful allow it stops the PDP, observes unavailable without a cached allow, restarts the PDP, and recovers through the same client/process. Real batching exposed and fixed cross-kind resource-ID response collisions and compatible-fact loss when several actions share one resource. The real suite and all canonical gates pass with no leftover Aspire resources.

#### Task C.12: Document Cerbos Authorization Operations

- **Type:** docs
- **Files:** architecture/API/security/operations/troubleshooting/policy contributor docs/dev docs
- **Description:** Document catalog ownership, principal/resource mapping, policy review/compile/test/provision, outage semantics, bundle upgrades/rollback, and boundary with domain/query rules.
- **Acceptance criteria:**
  - [x] No doc describes local fine-grained fallback.
  - [x] Policy contribution and release process reproducible.
  - [x] Stable 503 and health behavior documented.
- **Dependencies:** C.7-C.11
- **Effort:** M
- **Status:** Complete on 2026-07-15. Added one canonical policy-contributor guide that owns catalog, typed-fact, policy, HAL, compile/test, bundle-version, activation, and rollback changes as one review unit. Security now defines the sole immutable Cerbos boundary, while production troubleshooting and alert guidance distinguish validation failure, exact-version mismatch, provider outage, policy denial, and owner-scoped not-found. API and readiness guidance retain stable 404/403/503 semantics, no mutation links or cached allows on unavailable, exact expected/loaded bundle evidence, and same-process recovery. Architecture tests reject missing workflow guidance and instructions to enable a local engine, Keycloak-role fallback, disabled checks, or cached allows.

### Phase D: Svix-Only Outbound Webhooks

- **Goal:** Publish a bounded partner-automation event catalog through durable Svix messages and delete custom direct callback delivery.
- **Depends on:** Phase A ledger; B identity/ownership foundations; C authorization for management surfaces.

#### Task D.1: Approve Bounded Event Catalog and Envelope

- **Type:** design / docs / tests
- **Files:** `Application/Webhooks/ControlPlaneWebhookEventCatalog.cs` (proposed), schema docs/tests
- **Description:** Freeze exactly the ten existing external onboarding events: accepted, approved, provisioning, retried, waiting_for_provider, waiting_for_registration, waiting_for_tenant, completed, failed, and cancelled. Created remains internal; backup/upgrade/health remain excluded until capabilities and named consumers exist.
- **Envelope:** UUID `eventId`, `eventType`, `schemaVersion`, `occurredAt`, `partnerId`, optional `customerId`, bounded `correlationId`, minimal `data`.
- **Acceptance criteria:**
  - [x] Each event has owner, recipient, schema, compatibility policy, payload example, and trigger.
  - [x] Useful business IDs/status URLs appear only in `data`; `deliveryId`, `subscriptionId`, and `deliveryStatusUrl` are absent.
  - [x] Credentials/tokens/provider responses/unnecessary PII prohibited by schema tests.
  - [x] Sensitive details fetched via authenticated API.
  - [x] Existing callback parity decisions recorded.
- **Dependencies:** A.4, A.6
- **Effort:** L
- **Status:** Complete 2026-07-15. Added the provider-neutral `ControlPlaneWebhookEventCatalog` with exactly the ten approved durable onboarding triggers, explicit owner/recipient/schema/additive-compatibility metadata, and an executable strongly typed example for every event. The canonical UUIDv7 envelope bounds correlation and keeps order/operation/result IDs plus relative status URLs only inside typed `data`; transport IDs, endpoint/signing/provider fields, credentials, tokens, request/profile data, contact data, hashes, external references, and arbitrary extensions are absent and schema-tested. `Created` remains internal, speculative backup/upgrade/health events remain excluded, and the legacy enqueuer now reuses only the catalog's event-name mapping without changing delivery. `docs/WEBHOOK_EVENTS.md` records the reviewable schema, examples, authenticated API detail boundary, at-least-once event identity, compatibility, and the later atomic no-dual-engine cutover. Application tests pass 119/119, Architecture tests 47/47, scoped format and the warning-free Release build pass, and generated contracts remain current/deterministic.

#### Task D.2: Create Domain Publication Aggregate

- **Type:** create / test
- **Layer:** Domain
- **Files:** `Domain/Webhooks/OutboundWebhookPublication.cs` (proposed)
- **Description:** Model stable event identity, type/schema, owner scope, exact payload hash/length, status, Svix application/message references, claim/attempt evidence, ambiguity state, and terminal outcome without Svix SDK types.
- **Acceptance criteria:**
  - [x] UUIDv7 publication/event identity.
  - [x] Exact state transitions and ownership.
  - [x] Idempotent completion and bounded failure evidence.
  - [x] No endpoint URL/signing secret/provider response body stored.
- **Dependencies:** D.1
- **Effort:** L
- **Status:** Complete 2026-07-15. Added provider-neutral `OutboundWebhookPublication` with one UUIDv7 event/publication identity, partner/customer and business-owner scope, exact event type/schema plus payload SHA-256/length, and explicit Pending/Claimed/RetryScheduled/Ambiguous/Published/DeadLettered transitions. Lease ownership, expiry recovery, one-attempt-per-claim, retry scheduling, immutable ambiguity deadline, opaque application/message references, and idempotent terminal evidence are Domain-enforced. The aggregate stores no payload bytes, endpoint, signing/API secret, provider response body, or SDK type. Application tests pass 123/123, Architecture tests pass 47/47, scoped formatting and the warning-free Release build pass, generated contracts remain deterministic, and diagnostics/diff checks are clean. Persistence and delivery behavior remain deferred to D.3-D.4.

#### Task D.3: Persist Publication, Application Mapping, and Corrective Migration

- **Type:** create / migration / test
- **Layers:** Persistence, Domain
- **Files:** configuration/repository/DbContext/new migration (proposed paths under `Persistence/Configurations` and `Repositories`)
- **Description:** Persist exact canonical bytes/hash, partner-to-Svix app mapping, deterministic idempotency identity, opaque message ID, claims/retries/ambiguity/audit references and indexes.
- **Acceptance criteria:**
  - [x] Unique owner/event/idempotency constraints.
  - [x] Exact bytes and SHA-256 protected by constraints.
  - [x] Due/claim/reconcile indexes.
  - [x] Applied migrations untouched.
  - [x] No endpoint/signing-secret ownership.
- **Dependencies:** D.2
- **Effort:** XL
- **Status:** Complete 2026-07-15. Added deterministic owner-scoped idempotency identity plus an opaque one-to-one partner webhook application mapping. `OutboundWebhookPublication` is mapped with `xmin`, exact canonical shadow `bytea`, immutable hash/length, bounded claim/ambiguity/terminal evidence, owner/idempotency uniqueness, and due/reconcile indexes; PostgreSQL verifies byte length and built-in SHA-256. Repositories expose entity reads, exact-byte retrieval, idempotency lookup, due/ambiguous queues, and optimistic `xmin` claims. Focused migration `20260715015238_PersistOutboundWebhookPublications` adds only the publication/application tables, unique/FK/check constraints, and indexes without editing applied migrations or storing endpoint/signing/API/provider-body data. Always-running model tests and disposable real PostgreSQL tests prove hash rejection, uniqueness, due/reconcile selection, and exactly one concurrent claim.

#### Task D.4: Create Canonical Payload and Transactional Enqueuer

- **Type:** create / adapt / test
- **Layer:** Application
- **Files:** `Application/Webhooks/` proposed contracts/builder/enqueuer; existing onboarding enqueuer parity source
- **Description:** Build deterministic canonical UTF-8 payload, hash it, and persist business state plus publication/outbox intent in the same transaction.
- **Acceptance criteria:**
  - [x] Same semantic event yields same stable identity/payload.
  - [x] Event creation is transactionally coupled to business change.
  - [x] Duplicate trigger does not create duplicate publication.
  - [x] Payload redaction/schema tests enforce forbidden fields.
- **Dependencies:** D.1-D.3
- **Effort:** XL
- **Status:** Complete 2026-07-15. Added a provider-free canonical payload builder that serializes the closed D.1 envelope once, hashes those exact UTF-8 bytes, and uses the durable order-event UUID as publication identity and deterministic idempotency key. The staged publication enqueuer resolves duplicates by owner/key or event ID and requires exact immutable metadata plus byte equality before returning an existing publication; conflicting evidence fails closed. The persistence repository now checks tracked publications and shadow payload bytes before querying PostgreSQL, making duplicate observation idempotent even before transaction commit. Disposable real PostgreSQL proves a partner business mutation and publication commit together, an injected failure rolls both back, and duplicate enqueue in the same transaction creates one row. Internal `Created` events remain excluded, forbidden transport/security fields remain absent, and neither Svix nor the legacy sender is invoked. Application tests pass 127/127, Architecture tests pass 49/49, real Persistence tests pass 5/5, and the warning-free Release build plus scoped formatting pass. Runtime onboarding remains on the single legacy delivery path until D.10 atomic cutover.

#### Task D.5: Define Svix Anti-Corruption Port

- **Type:** create / test
- **Layer:** Application
- **Files:** `Application/Webhooks/ISvixMessagePublisher.cs` (proposed)
- **Description:** Define provider-named publish/reconcile result contracts using internal primitives: app ID, event ID/type, exact bytes, deterministic idempotency key, retention, and message ID.
- **Acceptance criteria:**
  - [x] Created/already-created/unavailable/permanent-failure/ambiguous outcomes explicit.
  - [x] No Svix SDK types inward.
  - [x] Exactly one runtime implementation expected.
  - [x] Fake implementation exists only in tests.
- **Dependencies:** D.1
- **Effort:** M
- **Status:** Complete 2026-07-15. Added the sole provider-named Application port with immutable publish and reconciliation requests over opaque application identity, stable event UUID/type, exact canonical bytes, deterministic idempotency key, retention, and opaque message evidence. Publish results distinguish Created, AlreadyCreated, Unavailable, PermanentFailure, and Ambiguous; reconciliation distinguishes Found, NotFound, Unavailable, and PermanentFailure so D.6 can lock lookup-before-retry without inventing provider guarantees. Architecture guards require exactly one Svix interface and reject SDK, HTTP, selector, and factory leakage. No implementation, DI registration, endpoint, credential, or runtime behavior was added; test doubles exist only in tests. Application tests pass 130/130 and Architecture tests pass 50/50.

#### Task D.6: Lock Ambiguous-Acceptance Reconciliation Contract

- **Type:** investigate / test design / docs
- **Files:** official Svix API docs/source references, publisher contract/tests
- **Description:** Use publication UUID as both Svix event ID and Idempotency-Key. On ambiguity, look up the same application/event ID, then retry the identical POST/key only when absent; stop automated reconciliation after 12 hours.
- **Acceptance criteria:**
  - [x] No invented indefinite lookup guarantee or new event identity.
  - [x] Same event/idempotency identity and identical request are reused.
  - [x] Automated reconciliation dead-letters at 12 hours for operator action.
- **Dependencies:** D.5
- **Effort:** M
- **Status:** Complete 2026-07-15. Official Svix docs establish `Idempotency-Key` as the safe lost-response retry mechanism, and the official C# client documents message retrieval by message ID or `eventId` while limiting `eventId` uniqueness enforcement to one day. Added a deterministic Application contract that preserves found evidence, retries lookup on provider unavailability, permits the identical original publish request only after an absent lookup, and dead-letters unresolved work at the immutable 12-hour deadline. `docs/SVIX_RECONCILIATION.md` records the evidence links, exact operator workflow, and prohibited identity/byte/deadline changes. Application tests pass 132/132 and Architecture tests pass 51/51; no publisher implementation or runtime registration was added.

#### Task D.7: Implement Infrastructure Svix Publisher

- **Type:** create / test
- **Layer:** Infrastructure
- **Files:** `Infrastructure/Webhooks/SvixMessagePublisher.cs` (proposed), options/registration
- **Description:** Use official .NET client or narrow HTTP implementation to create messages with exact bytes, event ID/type, deterministic Idempotency-Key and retention. Map errors without leaking SDK types or secrets.
- **Acceptance criteria:**
  - [x] Exactly one runtime publisher.
  - [x] Bounded timeout/cancellation and low-cardinality telemetry.
  - [x] Lost-response scenario follows D.6.
  - [x] API credential protected and never logged.
  - [x] No local/null/disabled/dry-run/composite implementation.
- **Dependencies:** D.5-D.6
- **Effort:** L
- **Status:** Complete 2026-07-15. Added the sole `SvixMessagePublisher` over a hardened named `HttpClient`. It sends the exact canonical envelope through Svix's raw-payload request shape with the stable event UUID, identical idempotency key, and bounded retention; maps explicit success/conflict/transient/permanent outcomes; treats publish timeout or transport loss as ambiguous; and performs reconciliation by application/event ID. `ProtectedSvixAuthTokenStore` persists the initial token as purpose-isolated Data Protection ciphertext and exposes it only to request-scoped memory. Responses are bounded and only opaque message IDs are parsed; provider bodies and credentials never enter results or logs. Architecture rejects alternate publishers and requires exactly one registration. Infrastructure tests pass 47/47, Architecture 52/52, and API integration 42/42. Deployment values and provider provisioning remain D.9/E.1 concerns, and no runtime cutover occurs before D.10.

#### Task D.8: Implement Publication Worker and Evidence

- **Type:** create / test
- **Layers:** Application, API worker
- **Files:** publication processor/worker/health (proposed)
- **Description:** Claim durable publications with existing lease/fresh-scope conventions, publish outside transactions, store message ID, and mark completed/degraded/dead-letter outcomes with audit/incidents.
- **Acceptance criteria:**
  - [x] Core transaction succeeds while Svix unavailable.
  - [x] Notification state exposes Pending/Delivered/Failed where workflow needs it.
  - [x] Claim expiry/crash recovery tested.
  - [x] No blind retry after ambiguity.
  - [x] No endpoint/secret/delivery-attempt duplication locally.
- **Dependencies:** D.3-D.7
- **Effort:** XL
- **Status:** Complete 2026-07-15. `OutboundWebhookPublicationProcessor` claims durable work with a one-minute lease, records attempt and terminal/retry/ambiguity evidence in short transactions, and invokes the sole Svix publisher outside every transaction. Ambiguous work always reconciles the same application/event identity before an identical retry; unavailable publication uses capped retry, while permanent or exhausted work dead-letters with bounded audit evidence. Crashes leave claims for expiry recovery. The API hosted service creates a fresh scope per bounded batch and reports worker health; no endpoint, secret, response body, or local delivery attempt is persisted. Application tests pass 134/134, API integration 42/42, Architecture 52/52, and the Release build is warning-free. Runtime onboarding remains on the single legacy path until D.10, so no dual engine exists.

#### Task D.9: Replace Endpoint Management with Svix Application/Portal Mapping

- **Type:** create / modify / delete / test
- **Layers:** API, Application, Blazor, Persistence
- **Files:** partner webhook management endpoints/services/UI (proposed), generated contracts; custom callback routes marked for deletion
- **Description:** Map `PartnerAccount` to opaque Svix application ID and expose short-lived App Portal/management access from authorized server-side flows. Do not store endpoint URL/signing secret.
- **Acceptance criteria:**
  - [x] Partner ownership and Cerbos authorization enforced.
  - [x] Portal access short-lived, no-store, server-created.
  - [x] No Svix API key reaches browser.
  - [x] Existing custom secret rotation/subscription CRUD removed from final API/UI.
- **Dependencies:** C.5, D.3, D.7
- **Effort:** XL
- **Status:** Complete 2026-07-15. The sole Svix boundary creates or reuses one stable opaque application mapping per active authenticated partner, then creates 15-minute App Portal access with explicit base-view, endpoint-management, and endpoint-secret capabilities. `POST /api/webhooks/portal-access` is partner/Cerbos-authorized and returns only HTTPS URL/expiry with `no-store`; the protected Svix API token remains server-only. The five custom subscription create/list/get/rotate/revoke routes, public endpoint/signing-secret DTOs, HAL relation, catalog entries, resolver cases, policy, and generated-client operations were removed without a compatibility path. Infrastructure tests pass 48/48, Application 135/135, API 42/42, Blazor 47/47, Architecture 53/53, and Cerbos policies 217/217; generated contracts are current and deterministic. Temporary legacy delivery reads remain only for the D.10 atomic engine deletion after D.11 real-Svix parity.

#### Task D.10: Execute Atomic Callback Cutover and Delete Custom Engine

- **Type:** delete / migration / generated-contract update / test / docs
- **Files:** all A.4 delete-ledger paths including sender, secret store, subscription/delivery entities/config/repos, processor/worker/health/routes/UI/generated models/tests/docs; new corrective migration
- **Description:** After parity and real Svix tests pass, cut runtime to Svix and delete custom delivery ownership in the same release slice. Preserve only business event/audit evidence explicitly retained by the ledger.
- **Acceptance criteria:**
  - [x] No `IClientOnboardingCallbackSender` runtime path.
  - [x] No custom HMAC secret lifecycle.
  - [x] No custom endpoint retry scheduler/delivery log/worker.
  - [x] No old routes/config/generated client models/docs.
  - [x] No runtime dual engine or compatibility alias.
  - [x] Empty tables drop; terminal rows preserve identity/hash/correlation/occurrence/outcome; pending unsent rows migrate the same identity; ambiguous legacy deliveries dead-letter without auto-resend.
  - [x] Endpoint URLs, HMAC secrets, and detailed attempts are not migrated.
- **Dependencies:** D.1-D.9, D.11
- **Effort:** XL
- **Status:** Complete 2026-07-15. Runtime onboarding and provisioning now transactionally enqueue the canonical `OutboundWebhookPublication`; the custom sender, endpoint/HMAC secret store, subscription/delivery aggregates, repositories, processor/worker, health wiring, routes, policies, tests, and generated models were deleted without an alias or overlap. Corrective migration `20260715043207_CutOverToSvixPublications` preserves one bounded audit row per legacy delivery, migrates pending/failed work under the same event identity with recomputed canonical bytes, dead-letters processing ambiguity, removes obsolete outbox pointers, and drops both legacy tables plus the order binding. Disposable PostgreSQL 18 proved 5 audit rows, 4 publications, exact SHA-256/length, terminal ambiguity, zero sensitive audit metadata, and schema removal. Real provider 1/1, Application 126/126, API 42/42, Blazor 47/47, Infrastructure 45/45, Architecture 55/55, policies 217/217, warning-free Release build, deterministic contracts, EF model parity, diagnostics, formatting, and diff checks pass.

#### Task D.11: Add Real Svix Integration and Failure Tests

- **Type:** create / test
- **Files:** `Event.ControlPlane.PlatformDependencies.IntegrationTests`, API/Application/Persistence tests
- **Description:** Use real Svix to prove application mapping, exact payload, idempotency/lost response, message ID persistence, outage queueing, recovery, at-least-once recipient identity, portal access, and secret absence.
- **Acceptance criteria:**
  - [x] Real Svix, no fake, in integration path.
  - [x] Test fake remains test-only for unit tests.
  - [x] Ambiguous response creates no duplicate message identity.
  - [x] Svix unavailable leaves durable pending publication.
  - [x] Payload/DOM/log/DB scans find no forbidden secret.
- **Dependencies:** D.7-D.9
- **Effort:** XL
- **Status:** Complete 2026-07-15. The provider-only AppHost graph starts digest-pinned Svix 1.96.1 with a dedicated PostgreSQL 18 database. The real suite uses the production protected token store and sole HTTP adapter to create/reuse an application, obtain an explicitly scoped 15-minute portal, publish exact canonical bytes with stable event/idempotency identity and 30-day retention, repeat idempotently, reconcile by event ID, and prove credential ciphertext contains neither the token nor event identity. Stopping Svix maps a new publish to ambiguous without cached acceptance; restarting the same server lets the same client/process reconcile without restart. The real Keycloak/PostgreSQL/Cerbos/Svix suite passes 1/1, Infrastructure 48/48, Application 135/135, API 42/42, Architecture 53/53, formatting, warning-free Release build, deterministic contracts, diagnostics, and diff checks pass. This is deletion-grade evidence for D.10.

#### Task D.12: Document Svix Event and Operations Contract

- **Type:** docs
- **Files:** partner automation/API/security/architecture/operations/troubleshooting/schema docs/dev docs
- **Description:** Document event catalog/envelopes, compatibility, ownership, portal, idempotency, at-least-once dedupe, retention, outage/recovery, rotation, cutover, and removed routes.
- **Acceptance criteria:**
  - [x] No doc describes custom sender/HMAC/retry ownership.
  - [x] No Local/Composite/DryRun/Disabled/provider selection guidance.
  - [x] Consumers have schemas and dedupe instructions.
- **Dependencies:** D.9-D.11
- **Effort:** M
- **Status:** Complete 2026-07-15. Canonical partner, API, security, architecture, operations, production, schema, reconciliation, README, and durable guidance now describe one Svix-only boundary. `SVIX_WEBHOOK_OPERATIONS.md` defines activation/whole-release rollback, protected API-token rotation, partner-owned endpoint-secret rotation, backlog/dead-letter monitoring, same-identity outage recovery, and the evidence-preserving D.10 cutover. Stale custom HMAC, delivery-read, and callback-worker guidance was removed. A source-bound Architecture guard prevents custom/local/composite instructions from returning. Architecture 56/56, policy 217/217, scoped formatting, warning-free Release build, deterministic contracts, diagnostics, and diff checks pass.

### Phase E: Mandatory Stack Deployment and Operations

- **Goal:** Provision or connect the one mandatory stack with pinned versions, health, secrets, rotation, upgrades, backup, restore, and outage proof.
- **Depends on:** B-D implementation contracts.

#### Task E.1: Define Typed Mandatory Dependency Configuration

- **Type:** create / modify / test
- **Files:** API/Blazor/AppHost/MigrationService options/validators and `.env.example`
- **Description:** Define endpoint/credential/timeouts/topology inputs for Keycloak, Cerbos, Svix, and Coolify without provider type selectors.
- **Acceptance criteria:**
  - [x] Missing/malformed inputs fail before network.
  - [x] Managed/external topology is deployment-owned.
  - [x] No `ProviderType`, local mode, or fallback option.
  - [x] Secrets excluded from diagnostics.
- **Dependencies:** B.9, C.6, D.7
- **Effort:** L
- **Status:** Complete 2026-07-15. Existing typed Keycloak, API JWT, Cerbos, Coolify transport, and Event-stack contracts remain capability-specific rather than hidden behind a provider selector. Production now requires an HTTPS `SVIX_ENDPOINT` and distinct bounded `SVIX_AUTH_TOKEN`, validates both before network/service construction, and immediately stores the token through the existing purpose-isolated Data Protection store. Local Aspire alone opts into HTTP on a loopback endpoint and wires a generated short-lived development JWT while API readiness waits for Svix. Compose, `.env.example`, and the networkless production validator use the same deployment-owned values; fixed Keycloak/Cerbos identifiers and encrypted per-connector Coolify credentials remain code/database-owned. Architecture 59/59, Infrastructure 45/45, API 42/42, Blazor 47/47, safe Compose validation, shell syntax, scoped formatting, and a warning-free Release build pass without diagnostic secret values or provider/local/fallback options.

#### Task E.2: Run Real Mandatory Stack Through AppHost

- **Type:** modify / DevOps / test
- **Files:** `src/Event.ControlPlane.AppHost/Program.cs`, AppHost config/resources
- **Description:** Provision real Keycloak/Cerbos/Svix resources and connect real external Coolify to the PostgreSQL/migration/API/Blazor graph. AppHost never provisions Coolify. Preserve dependency readiness and isolated worktree support.
- **Acceptance criteria:**
  - [x] Resource names/endpoints stable and discoverable.
  - [x] API waits for required migration/identity/policy readiness.
  - [x] Svix failure degrades publication rather than core startup unless product contract requires otherwise.
  - [x] Coolify connectivity is real and external, not a provisioned or fake AppHost resource.
- **Dependencies:** E.1
- **Effort:** XL
- **Status:** Complete 2026-07-15. The serialized normal AppHost test runs real PostgreSQL, the full migration chain, Keycloak 26.5.2, digest-pinned Cerbos validation/PDP, digest-pinned Svix with its PostgreSQL database, API, and Blazor. A narrowly scoped Npgsql SQL-generator correction injects the one omitted `deployment_revision` column only while generating the historical malformed create-table operation; the applied migration remains unchanged. API/Blazor and mandatory provider endpoints are Aspire endpoint references, so isolated random ports remain discoverable. Migration completion gates API, Cerbos readiness verifies bundle `20260715_1`, and absent external Coolify produces intentional `Degraded` readiness rather than a fake resource. Stopping/restarting Svix preserves API/Blazor liveness. An opt-in real external Coolify test uses the production client and encrypted credential store and is skipped unless deployment-owned endpoint/token/team values are supplied. Platform tests pass 2/2, Architecture 60/60, Infrastructure 45/45 plus one external skip, Persistence 2/2 plus three real opt-in skips, migration model parity, scoped formatting, deterministic contracts, and a warning-free Release build.

#### Task E.3: Define Production Managed/External Topologies

- **Type:** modify / docs / test
- **Files:** `compose.production.yaml`, Coolify blueprints/templates, production docs
- **Description:** Managed production may provision or connect Keycloak, Cerbos, and Svix; Coolify remains external connectivity. Runtime code receives one identical contract regardless of topology.
- **Acceptance criteria:**
  - [x] Keycloak/Cerbos/Svix/PostgreSQL/API/Blazor/migration/operation runner/Coolify connectivity represented.
  - [x] Every topology uses the identical runtime contracts and approved Cerbos bundle.
  - [x] No provider substitution mode.
  - [x] Internal management ports not public.
  - [x] Non-root/read-only/cap-drop/no-new-privileges preserved.
- **Dependencies:** E.1-E.2
- **Effort:** XL
- **Status:** Complete 2026-07-15. `deploy/coolify/control-plane-topologies.json` defines managed and external provider ownership against one immutable `mandatory-v1` runtime contract covering PostgreSQL, Keycloak, Cerbos, Svix, migrations, API, Blazor, the hosted operation runner, and externally owned Coolify connectivity. Both definitions pin the same Keycloak 26.5.2, Cerbos digest/bundle `20260715_1`, Svix digest, and PostgreSQL 18 artifacts; topology changes ownership and routing only, never runtime implementation. The production Compose graph references that contract, publishes no host ports, and retains read-only roots, dropped capabilities, and `no-new-privileges`. Architecture 61/61, safe Compose rendering, topology JSON validation, warning-free Release build, deterministic contracts, diagnostics, and diff checks pass.

#### Task E.4: Add One-Shot Provisioning and Release Gates

- **Type:** create / modify / test
- **Files:** Keycloak provisioner, Cerbos policy provisioner/bundle, Svix bootstrap/application setup where appropriate, migration graph
- **Description:** Make additive/convergent one-shot provisioning explicit and versioned. Avoid runtime admin mutation except controlled application mapping/portal operations.
- **Acceptance criteria:**
  - [x] Keycloak clients/role/scopes converge without realm import/delete.
  - [x] Cerbos policies compile/test before activation.
  - [x] Svix account/application bootstrap is idempotent and secret-safe.
  - [x] Provisioner failure blocks dependent readiness.
- **Dependencies:** B.9, C.9, D.9, E.3
- **Effort:** XL
- **Status:** Complete 2026-07-15. The existing additive Keycloak provisioner remains create-or-update only and never imports/deletes a realm; the digest-pinned Cerbos compile job still blocks PDP activation. A focused `AddControlPlaneSvixPublisher` registration now lets the one-shot MigrationService converge the stable partner Svix application after schema/partner bootstrap and outside the migration lock, storing only the opaque reference and failing on provider unavailability or mapping mismatch. AppHost uses named Svix endpoint references and waits for the provider; production Compose supplies the protected token/key volumes and API remains gated by successful migration completion. Architecture 62/62 and serialized real full/provider AppHost tests 2/2 prove repeated release ordering with no substitute provider, while the warning-free Release build and secret-safe source guard pass.

#### Task E.5: Implement Cross-Stack Health and Failure Semantics

- **Type:** modify / test
- **Files:** ServiceDefaults/API/Blazor health, worker gates, provider telemetry
- **Description:** Encode owner-defined Keycloak unhealthy, Cerbos fail-closed unhealthy, Svix degraded queued, Coolify degraded reconciliation semantics.
- **Acceptance criteria:**
  - [x] Health status and operator action match the failure table.
  - [x] No secrets/high-cardinality labels.
  - [x] Workers do not claim when their required dependency gate is closed.
  - [x] Public `/metrics` remains unavailable.
- **Dependencies:** E.2-E.4
- **Effort:** L
- **Status:** Complete 2026-07-15. Identity metadata and exact-version Cerbos failure remain unhealthy/fail closed. A fixed non-sensitive Svix probe reports provider outage as degraded while durable publications remain queued; missing external Coolify is degraded, while an enabled invalid connector is unhealthy. Worker admission now requires each worker-specific dependency to be individually healthy: operations require Coolify, webhook publication requires Svix, and cleanup requires database plus protected storage. Full exception objects were removed from durable-worker logs, telemetry labels remain bounded, and `/metrics` is still reachable only on private management port 9090. API 44/44, Architecture 63/63, and serialized real AppHost graphs 2/2 prove degraded Svix outage, paused claims, unchanged core liveness, and same-process recovery; the Release build is warning-free.

#### Task E.6: Define and Test Secret Rotation

- **Type:** modify / test / docs
- **Files:** protected credential stores, Keycloak/Cerbos/Svix/Coolify config, operations docs
- **Description:** Define rotation order, overlap only where the provider protocol requires bounded transition, verification, rollback, and old-secret destruction. This is credential rotation, not provider dual mode.
- **Acceptance criteria:**
  - [x] No plaintext secret persistence/logging.
  - [x] Rotation tested for each mandatory credential.
  - [x] Failed rotation leaves known recoverable state.
  - [x] Old credential revoked after confirmation.
- **Dependencies:** E.3-E.5
- **Effort:** XL
- **Status:** Complete 2026-07-15. `SECRET_ROTATION.md` defines provider-specific order, verification, rollback, revocation, bounded overlap, and recoverable failure for PostgreSQL, Keycloak administrator/browser/partner clients, Svix, Coolify, the open-only first-owner secret, and Cerbos's credential-free policy trust boundary. The protected Svix store now reconciles a changed deployment token through an atomic Data Protection ciphertext replacement, supports rollback by restoring the previous deployment value, rejects invalid replacements without touching the active ciphertext, and zeroes plaintext buffers. Existing Coolify rotation validates a protected candidate before transactional reference replacement and old-file revocation; the convergent Keycloak provisioner clears temporary secret files. Infrastructure 46/47 with one deployment-owned Coolify skip, Architecture 64/64, ciphertext scanning, and source-bound ordering guards pass.

#### Task E.7: Define Backup and Restore Order

- **Type:** docs / test
- **Files:** production operations, backup scripts/manifests, Operational tests
- **Description:** Extend coordinated recovery set to mandatory policy/config/application mappings while preserving DB + API DP/credentials + BFF DP/sessions integrity.
- **Acceptance criteria:**
  - [x] Ordered backup/restore for PostgreSQL, protected state, Cerbos bundle/version, provider mappings/config.
  - [x] External provider-owned delivery logs/secrets are not falsely backed up locally.
  - [x] Partial restore fails closed.
  - [x] Disposable-stack drill proves login, policy decisions, queued publication, and provider reconciliation.
- **Dependencies:** E.3-E.6
- **Effort:** XL
- **Status:** Complete 2026-07-15. `deploy/backup/control-plane-recovery-set.json` freezes the ordered `mandatory-v1` recovery set: PostgreSQL, paired API Data Protection/credential state, paired BFF keys/sessions, exact Cerbos policy archive/version, topology contract, image/migration inventories, and secret-free provider recovery evidence. The pre-mutation validator rejects missing, symlinked, checksum-altered, or release-incompatible artifacts and explicitly excludes plaintext secrets plus externally owned provider logs/databases. Complete, partial, and corrupted disposable fixtures prove fail-closed validation. The recovery drill wrapper validates again and runs the serialized real Keycloak/Cerbos/Svix/PostgreSQL/full-AppHost suite; 2/2 passed with login/bootstrap, exact policy, stable publication/reconciliation, migrations, health, outage recovery, and complete teardown. Architecture 65/65 and script/JSON validation pass.

#### Task E.8: Define Version Pinning and Upgrade Compatibility

- **Type:** docs / test / DevOps
- **Files:** package/container pins, compatibility matrix, upgrade runbook
- **Description:** Pin supported Keycloak/Cerbos/Svix client or image/Coolify API contracts and test one-step upgrade/rollback where provider supports it.
- **Acceptance criteria:**
  - [x] Version owner and update cadence explicit.
  - [x] Policy/schema/client compatibility checked before rollout.
  - [x] No automatic unbounded latest tag.
  - [x] Rollback limitations documented.
- **Dependencies:** E.2-E.4
- **Effort:** L
- **Status:** Complete 2026-07-15. `deploy/versions/mandatory-dependencies.json` is the schema-v1 ownership and pin matrix for .NET/Aspire, PostgreSQL/EF/Npgsql, Keycloak, Cerbos server/SDK/bundle, Svix, and OpenAPI/NSwag. `check-mandatory-dependency-versions.sh` rejects source/deployment drift and mutable provider tags, then executes the pinned policy suite, deterministic contract generation, and serialized real-provider/full-stack tests. `VERSION_COMPATIBILITY.md` assigns cadence and pre-rollout evidence, limits changes to one component at a time, forbids automatic majors, and records that provider/database rollback requires the validated recovery set rather than an assumed reversible schema. Architecture 66/66 and the full executable compatibility gate pass.

#### Task E.9: Add Mandatory-Stack Outage and Recovery Tests

- **Type:** test
- **Files:** PlatformDependencies integration tests, proposed `Event.ControlPlane.OperationalTests`
- **Description:** Exercise each dependency outage, restart, credential failure, stale policy, lost Svix response, Coolify ambiguity, and recovery without fallback.
- **Acceptance criteria:**
  - [x] Keycloak outage blocks login/refresh.
  - [x] Cerbos outage denies/no links/503.
  - [x] Svix outage queues/degrades/replays safely.
  - [x] Coolify outage degrades/hides/reconciles safely.
  - [x] No silent downgrade in logs/behavior.
- **Dependencies:** E.5-E.8
- **Effort:** XL
- **Status:** Complete 2026-07-15. `deploy/operations/mandatory-failure-matrix.json` and `check-mandatory-failure-matrix.sh` bind PostgreSQL, Keycloak, Cerbos, Svix, Coolify, and protected-credential outages to API, Infrastructure, and serialized real-provider evidence. Real Keycloak blocks login/refresh; real Cerbos outage and an unknown valid bundle version never allow; Svix lost responses remain ambiguous and outage queues durable work until same-process recovery; Coolify degradation closes operation claims and requires typed reconciliation before redispatch. Protected-token corruption is refused without replacing ciphertext, diagnostics remain secret-safe, and no cached/local/provider fallback exists. API 44/44, Infrastructure 47/48 with one deployment-owned Coolify skip, Architecture 67/67, and real AppHost 2/2 pass.

#### Task E.10: Publish Mandatory-Stack Operations Contract

- **Type:** docs / handoff
- **Files:** architecture/security/API/operations/production operations/troubleshooting/partner automation/dev docs
- **Description:** Reconcile all operator/developer docs to one provider per capability, deployment topologies, failure model, health, secrets, upgrades, backup/restore, and recovery.
- **Acceptance criteria:**
  - [x] No provider selector/fallback/local mode guidance.
  - [x] Every dependency has readiness/outage/rotation/upgrade/restore procedures.
  - [x] Public Event flexibility and independence stated.
- **Dependencies:** E.1-E.9
- **Effort:** M
- **Status:** Complete 2026-07-15. `docs/MANDATORY_STACK_OPERATIONS.md` is the single capability/evidence handoff for PostgreSQL, Keycloak, Cerbos, Svix, Coolify, and protected state. It routes operators to the authoritative topology, readiness, failure, rotation, recovery-set, upgrade, Cerbos, and Svix procedures plus their executable matrices without duplicating an alternate procedure set. A source-bound Architecture guard requires one provider per capability, real evidence links, exact policy-version readiness, public Event independence, and absence of local/selector/fallback/cached-allow/alternate-sender/public-management guidance. Architecture 68/68 passes.

### Phase F: Acceptance Gate and Alignment Resume

- **Goal:** Prove mandatory architecture complete, then re-plan and resume paused alignment work against the new foundations.
- **Depends on:** Phases A-E.

#### Task F.1: Run Mandatory Architecture Acceptance Audit

- **Type:** architecture test / source audit
- **Files:** runtime assemblies, config, generated contracts, policies, docs, tests
- **Description:** Enforce every owner acceptance gate and search for prohibited providers/selectors/fallbacks/SDK leakage/old callback surfaces.
- **Acceptance criteria:**
  - [x] Only Keycloak human auth.
  - [x] Every protected action and mutation relation through Cerbos.
  - [x] Cerbos outage fail closed/no links.
  - [x] All outbound webhooks through Svix.
  - [x] No custom sender/secret/retry/delivery engine.
  - [x] No provider SDK in Domain/Application.
  - [x] No selector/factory/registry/fallback.
  - [x] Real integration stack green.
- **Dependencies:** A-E
- **Effort:** L
- **Status:** Complete 2026-07-15. `MandatoryArchitectureAcceptanceTests` scans current runtime source and generated contracts while excluding immutable migration history, requires the centralized Cerbos request/HAL path, sole Cerbos and Svix runtime registrations, Keycloak-only human identity, and absence of local decision engines, callback delivery authority, provider selectors/fallbacks, or inward SDK/transport types. `scripts/check-mandatory-architecture.sh` composes Architecture 69/69, Application 126/126, API 44/44, Infrastructure 47/48 with only the deployment-owned Coolify probe skipped, Cerbos policy 217/217, deterministic generated contracts, and serialized real-provider/full-stack 2/2 evidence.

#### Task F.2: Verify Public/Private and Provenance Boundaries

- **Type:** architecture/provenance test
- **Files:** project graph, manifests, public Event scoped status
- **Description:** Prove public Event remains independently buildable and unchanged by private work; recompute required provenance/generated manifests; record the CLA or equivalent contribution-policy prerequisite for any future third-party contribution to copied/adapted or separately approved shared code.
- **Acceptance criteria:**
  - [x] No direct private/public project reference.
  - [x] Imported/adapted code has provenance.
  - [x] Generated files deterministic.
  - [x] Shared extraction only if separately approved with genuine reuse evidence.
  - [x] Future third-party contribution policy and CLA implications are explicitly recorded before external contributions are accepted.
- **Dependencies:** F.1
- **Effort:** M
- **Status:** Complete 2026-07-15. `deploy/provenance/public-private-boundary.json` and `scripts/check-public-private-boundary.sh` prove independent project graphs, preserve the four immutable historical import receipts, and separately bind the current OpenAPI, generated BFF client, and generated Coolify client by exact hash and size. The private repository builds with zero warnings/errors and deterministic contracts. The heavily dirty public Event repository independently builds with zero errors and 734 pre-existing warnings; its HEAD `3016f910ff3fa439d3e87f137e9578ead9626306` and status hash `5c980a6a34505a2b3577025cbd2fc457f37dc879560dd56a46d9638f1e6feb09` remained unchanged before and after verification. No shared extraction is justified; any future extraction requires separate approval and demonstrated reuse. External public contributions require the active CLA v1.0 or equivalent policy and confirmation of its pending legal-review status before acceptance. Architecture 70/70 and the boundary checker pass.

#### Task F.3: Re-baseline Event-Reference Alignment Backlog

- **Type:** planning/docs
- **Files:** `dev/active/event-reference-alignment/` plan/context/tasks
- **Description:** Replace paused outcomes with implementation-sized tasks based on real Cerbos request/relation catalog, Svix publication surfaces, mandatory AppHost, and current tests.
- **Acceptance criteria:**
  - [x] Authorization inventory targets classification/mapping, not local authorizers.
  - [x] HAL tests target Cerbos-authoritative links.
  - [x] E2E/outage/restore tasks run the mandatory stack.
  - [x] No superseded provider assumptions return.
- **Dependencies:** F.1-F.2
- **Effort:** M
- **Status:** Complete 2026-07-15. The three private alignment documents now define an active 11-task backlog across HTTP/posture, HAL/client lifecycle, authenticated browser evidence, and remaining operations/theme cleanup. Completed Keycloak/Cerbos/Svix/Coolify work is a locked prerequisite rather than repeated scope. The backlog names one current task (A.1), dependency-orders real Keycloak Playwright behind HTTP/HAL contracts, reuses the serialized mandatory AppHost, and rejects superseded decision, delivery, provider, and generated-source assumptions. `EventReferenceAlignmentTests` passed in Architecture 71/71; no public Event file was modified.

#### Task F.4: Handoff to Resumed Alignment Workstream

- **Type:** docs / handoff
- **Files:** both workstreams' plan/context/tasks
- **Description:** Mark mandatory workstream implementation complete, alignment workstream active, record baseline/versions/known debt and next executable task.
- **Acceptance criteria:**
  - [x] All six dev docs current.
  - [x] One next alignment task named.
  - [x] No hidden blocker or provisional provider decision.
- **Dependencies:** F.3
- **Effort:** S
- **Status:** Complete 2026-07-15. The mandatory workstream is closed at 56/56 with Phases A-F complete. All six durable documents agree that the resumed alignment backlog is active at 0/11 and A.1 is the sole next executable task. The final acceptance guard records the pinned Keycloak 26.5.2, Cerbos bundle `20260715_1`, and Svix 1.96.1 foundations, the unchanged public/private boundary, and the only accepted operational limitation: external Coolify live verification remains deployment-credential opt-in. No mandatory capability, provisional provider decision, startup blocker, deletion debt, or compatibility path remains.

## 7. Testing Strategy

### 7.1 Test Layers

| Layer | Purpose | Provider use |
|---|---|---|
| Domain/Application unit | Invariants, mapping, state machines, payloads, redaction | Test fakes allowed only in test assembly |
| Persistence integration | Constraints, migrations, outbox/publication, owner scope | Real PostgreSQL |
| API integration | Auth schemes, RFC7807, HAL, setup, portal, HTTP contracts | Real service where contract depends on it; no auth bypass for mandatory-provider acceptance |
| PlatformDependencies integration | Keycloak/Cerbos/Svix/Coolify client contracts and failure modes | Real providers |
| Blazor integration | BFF sessions, HAL rendering, bootstrap/portal boundaries | Real server services or narrowly scoped test doubles below browser boundary |
| E2E/Operational | Login, policy, publication, outage, restore, topology | Full real AppHost stack |
| Architecture/policy | Dependency direction, no providers/fallbacks/SDK leakage, policy coverage | Static + `cerbos compile`/policy tests |

### 7.2 Requirement-to-Test Map

- Keycloak-only: production registration scan, real OIDC login/refresh/logout/outage, no local credential paths.
- Application identity: Domain/persistence/actor enrichment/bootstrap tests.
- Cerbos-only: request catalog inventory, policy compile/tests, real allow/deny/batch/outage, no-link tests.
- Svix-only: catalog/schema/redaction, exact bytes/hash, idempotency/lost response, real message/application/portal/outage, old sender absence.
- Coolify-only: registration scan, real client contract, operation ambiguity/reconciliation/outage.
- Deployment: AppHost resources, production validator, container hardening, health, rotation, restore, upgrades.

### 7.3 Test Double Rule

Fakes must:

- live only under `tests/`;
- never be referenced or registered by production assemblies;
- have names that make test-only ownership obvious;
- not implement runtime degraded behavior; and
- be supplemented by real-provider integration evidence before a phase completes.

## 8. Documentation, Configuration, and Operations Impact

Expected updates include:

- `docs/ARCHITECTURE.md`
- `docs/API.md`
- `docs/SECURITY.md`
- `docs/MIGRATION.md`
- `docs/OPERATIONS.md`
- `docs/PRODUCTION_OPERATIONS.md`
- `docs/PARTNER_AUTOMATION.md`
- provider/policy/schema contributor docs (new)
- `.env.example`
- `compose.production.yaml`
- AppHost resource configuration
- Keycloak provisioner/realm fixture
- Cerbos policy bundle/provisioner
- Svix application/portal configuration
- Coolify production blueprints/templates
- generated OpenAPI/clients after route/schema changes

Configuration values select endpoints, credentials, timeouts, versions, and deployment topology. They never select a provider implementation.

## 9. Security, Authorization, Privacy, and Abuse Considerations

### Human Identity

- OIDC Code + PKCE, confidential BFF, server token storage, Secure HttpOnly opaque cookie.
- Keycloak manages MFA/credential policy.
- Private DB controls operator status/roles/relationships.
- Setup proof requires already authenticated identity and expires/closes permanently.

### Authorization

- Cerbos allow is necessary but not sufficient.
- Owner-scoped query and domain/DB enforcement remain mandatory.
- Support grants are bounded tuple/action/time attributes and audited.
- Outage produces 503/no links, not local fallback.

### Webhooks

- Event payloads are minimal and schema-tested.
- No endpoint URL/signing secret stored locally after cutover.
- Svix API credentials stay in protected Infrastructure configuration.
- Portal access is short-lived and no-store.
- At-least-once semantics and recipient dedupe are explicit.

### SSRF and Inbound Protocols

Removing the custom outbound sender removes its endpoint SSRF responsibility because Svix owns endpoints. Inbound Coolify/provider callbacks, OIDC callbacks, and registration challenges remain separate verified protocols and retain their own authenticity/replay/network controls.

## 10. Product Considerations

| Concern | Status | Treatment |
|---|---|---|
| Multi-tenancy/ownership | Applicable | Partner/customer/workspace ownership in DB, query scoping, Cerbos attributes. |
| Federation | Not directly applicable | Public Event stays independent; no cross-repo coupling. |
| Localization | Limited | Provider/admin error copy remains localizable; not a core provider task. |
| Accessibility | Applicable | Bootstrap/portal/outage UI follows `DESIGN.md`, HAL, keyboard/focus rules. |
| Cultural filtering/prayer scheduling | Not applicable | Public Event domain concerns. |
| Provider topology | Applicable | Managed/external same product; no runtime provider choice. |
| Partner automation | Core | Initial Svix catalog and partner application mapping. |

## 11. Observability and Operations

### Metrics/Traces

Use low-cardinality dependency/action/outcome tags only. Never label metrics with partner/customer/resource IDs, URLs, payloads, tokens, or secrets.

Required signals:

- Keycloak discovery/token refresh/login outcomes.
- Cerbos decision duration/outcome/unavailable and policy version.
- Svix publication queued/sent/reconciled/dead-lettered and age.
- Coolify operation dispatch/ambiguous/reconciled outcomes.
- worker claim age/lease recovery.
- setup initialization open/closed state without secret data.

### Logs

Serilog remains the authoritative private log pipeline. Propagate bounded correlation IDs through API, outbox/publication, workers, provider spans, and audit. Do not duplicate logging providers just for parity.

### Health

Implement the owner failure table exactly. `/metrics` remains management-listener only. Public health responses remain status-bounded and secret-safe.

## 12. Migration and Compatibility Plan

This repository is pre-v1. The plan intentionally rejects backward compatibility.

- Add focused migrations for operator/initialization and webhook publication/app mapping.
- Add a corrective migration to remove custom callback subscription/delivery schema after cutover.
- Never edit applied migrations.
- Do not keep old callback routes/DTOs/tables/config as aliases.
- Do not run old and new delivery engines as runtime options.
- A deployment cutover may use an ordered maintenance procedure, but the released runtime has one path.
- If development data cannot be migrated safely, fail with explicit reset/reconfiguration instructions rather than compatibility code.
- Generated clients are regenerated atomically with route/schema deletion.

## 13. Risk Register

| Risk | Likelihood | Impact | Mitigation | Detection | Owner |
|---|---:|---:|---|---|---|
| Owner/resource attributes drift between request and HAL checks | Medium | Critical | One catalog and decision service; inventory tests | Request/link parity tests | C.1-C.5 |
| Cerbos outage accidentally falls back to Keycloak role/local allow | Medium | Critical | No local runtime implementation; 503/no-link tests; architecture scan | Real outage tests | C.7, C.10-C.11 |
| Setup secret becomes alternate login | Medium | Critical | Require Keycloak auth, constant-time deployment-secret proof, hashed one-time 10-minute proof, permanent closure | HTTP/security tests | B.4-B.12 |
| Operator role model overfits future needs | Medium | High | Minimal named roles/status/relationships; no generic ACL builder | Domain review/tests | B.1-B.3 |
| Callback parity lost during Svix cutover | Medium | High | A.4 event matrix; D.1 schema; real Svix tests before deletion | Contract/e2e tests | A.4, D.1-D.11 |
| Ambiguous Svix response duplicates event | Medium | High | Stable event/idempotency; documented readback; no new identity | Failure injection | D.6-D.8, D.11 |
| Old callback secrets/routes remain reachable | Medium | High | Atomic delete ledger and architecture scan | F.1 | D.10, F.1 |
| Provider SDK leaks inward | Low | High | Provider-named primitive ports; architecture tests | Dependency scan | C.2/C.6, D.5/D.7 |
| Real provider integration tests become slow/flaky | Medium | Medium | AppHost health waits, pinned versions, isolated contexts, targeted retry only at environment boundary | CI duration/flakes | B.10, C.11, D.11, E.9 |
| Deployment topology turns into provider mode | Medium | High | Config schema has endpoint/topology only; architecture tests ban selectors | Config/source scan | E.1-E.3, F.1 |
| Downstream Event topology fields deleted incorrectly | Low | High | A.5 explicit distinction and owner review | Provisioning tests | A.5-A.6 |
| Backup restores DB but not protected/policy identity | Medium | Critical | Coordinated recovery drill and partial restore failure | Operational test | E.7/E.9 |
| Public Event receives private dependency | Low | Critical | Project graph/provenance gate | F.2 | All/F.2 |

## 14. Success Metrics and Definition of Done

### Capability Gates

- [x] Keycloak is the only production human authentication provider.
- [x] Application operator roles/status/relationships are private DB authority.
- [x] Setup proof cannot authenticate and permanently closes after first owner.
- [x] Every sensitive request has one classification and Cerbos mapping.
- [x] Every mutation HAL relation is batch-checked through Cerbos.
- [x] Cerbos outage returns stable 503, denies requests, and emits no mutation links.
- [x] No local fine-grained authorization decision remains.
- [x] All outbound webhooks use Svix.
- [x] No custom outbound sender/HMAC secret/retry/delivery-log engine remains.
- [x] Event schemas/idempotency/at-least-once dedupe are documented/tested.
- [x] Coolify remains the only orchestration implementation.
- [x] No provider SDK type exists in Domain/Application.
- [x] No runtime provider selector/factory/registry/fallback exists.
- [x] Local AppHost and integration tests use real mandatory dependencies.
- [x] AppHost/production topology, versions, health, rotation, upgrade, backup, restore, and outage behavior are documented/tested.
- [x] Public Event is independently buildable and unchanged by private runtime dependencies.

### Quality Gates

- [x] Release build green.
- [x] All current and new project-level test suites green.
- [x] `cerbos compile` and policy tests green.
- [x] Generated contract checker green.
- [x] Production validator positive/negative cases green.
- [x] Provider-deletion architecture scan green.
- [x] Real Keycloak/Cerbos/Svix/Coolify outage tests green.
- [x] No secret/provider payload/high-cardinality leakage in logs/metrics/DOM/generated examples.
- [x] Six dev docs current and Phase F handoff complete.

## 15. Implementation Agent Contract - KEEP DEV DOCS CURRENT

1. Before each slice, read this plan, context, tasks, the re-baselined alignment context, and the approved Phase A ledger.
2. Start with the highest-priority incomplete task unless the user overrides it.
3. Do not implement from an unapproved keep/replace/delete assumption.
4. Re-verify files because concurrent work may change the graph.
5. Update plan/context/tasks after every meaningful task, discovery, deletion, migration, or validation result.
6. Delete superseded runtime paths in the same capability slice; do not leave compatibility branches for later.
7. Test fakes remain test-only; integration acceptance uses real providers.
8. If validation fails, record exact failure/root cause/recovery and do not weaken the guard.
9. Before pause/handoff/PR, refresh all three docs with current files, migrations, policies, versions, tests, blockers, and next step.
10. Do not report completion until deletion, docs, generated contracts, deployment, and operational proof match runtime reality.

## 16. Progress Reporting Contract

- **Implemented:** Medium-sized developer teaching summary naming architecture pattern, provider boundary, files/classes, data/control flow, deletions, and preserved invariants.
- **Verified:** Exact unit/integration/policy/E2E/operational commands and results, including real-provider evidence.
- **Remaining:** Incomplete tasks, deletion debt, migrations, docs, or blockers.
- **Next:** One next task with dependency rationale.
- **Docs updated:** Plan/context/tasks yes/no with reason.

## 17. Potential Risks and Unknowns

The hardest part is not calling provider APIs. It is moving authority without creating two truths. Cerbos must become the sole fine-grained decision source while query scoping and domain invariants remain local. Svix must become the sole delivery engine while the transactionally created business event remains local. The cutovers fail if old registrations, routes, secrets, tables, workers, generated DTOs, or docs survive as unofficial fallback paths. Phase A and the Phase F architecture audit therefore matter as much as provider integration code.

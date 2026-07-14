<!-- ABOUTME: Progressive audit of Event Control Plane alignment with the public Event API and Blazor reference implementation. -->
<!-- ABOUTME: Separates required parity, reusable patterns, Control Plane adaptations, and intentional exceptions such as Svix-only webhooks. -->

# Event Reference Alignment Report

> Status: Research complete. This decision-complete report was updated progressively at each evidence goalpost and reconciled after three research waves.
>
> Compared repositories:
> - Target: `/home/amir/ISLAMU/Github/Event-Control-Plane`
> - Reference: `/home/amir/ISLAMU/Github/Event`
> - Evidence snapshot opened: 2026-07-14

## 1. Purpose

This report identifies every material API and Blazor alignment opportunity between the private Event Control Plane and the public Event platform. It is an implementation guide, not a visual or architectural cloning mandate. Event is the mature reference for conventions and reusable implementation patterns; Control Plane remains a distinct private operator product with different trust boundaries, deployment assumptions, workflows, and visual identity.

This report provides:

1. A verified inventory of Event API conventions and their exact source locations.
2. A verified inventory of the current Control Plane implementation.
3. API and Blazor non-alignment matrices with severity, rationale, source paths, target paths, and acceptance criteria.
4. Exact copy, adapt, retain, or reject instructions for each recommendation.
5. A phased implementation roadmap ordered by dependency and operational risk.
6. Explicit intentional exceptions, especially the Svix-only webhook requirement.

## 2. Decision Categories

Every comparison finding will use exactly one of these categories.

| Category | Meaning | Required action |
|---|---|---|
| **Mandatory parity** | A security, correctness, contract, accessibility, or maintainability invariant should hold in both repositories. | Implement equivalent behavior in Control Plane; syntax and hosting model may differ. |
| **Reusable pattern** | Event has a mature implementation that can reduce bespoke Control Plane code. | Copy or extract the smallest applicable pattern while preserving provenance and private/public boundaries. |
| **Control Plane adaptation** | The reference behavior is valuable, but operator workflows or private topology require a different implementation. | Preserve the invariant and adapt the mechanism to Control Plane architecture and `DESIGN.md`. |
| **Intentional exception** | The divergence is deliberate and should remain. | Document and test the exception; do not import the Event implementation. |
| **Not applicable** | The Event feature exists for public/self-hosted requirements that Control Plane does not have. | Do not implement. Record why to prevent future accidental scope growth. |

## 3. Non-Negotiable Boundaries

### 3.1 Repository Direction

The public Event repository must remain independently self-hostable and must never reference private Control Plane code. Control Plane may consume public Event assets only through approved package, project, schema, or generated-client boundaries. Imported public code must preserve AGPL provenance and generated files must remain identified as generated.

### 3.2 Svix-Only Webhooks

Control Plane outgoing webhook delivery must use Svix only.

The following Event facilities are excluded from the Control Plane alignment target:

- Local webhook delivery provider.
- Composite Local plus Svix delivery.
- Generic provider plug-in infrastructure introduced solely to preserve Local-provider support.
- Public/self-hosted provider selection UI and configuration.
- Compatibility shims for Event webhook modes that Control Plane has never shipped.

The audit will still reuse applicable Event webhook invariants: durable acceptance, exact payload authority, idempotency, tenant/scope persistence, secret-safe logging, replay safety, failure classification, observability, and HAL-governed operator actions. The implementation recommendation will specialize those invariants directly for Svix.

### 3.3 UI Identity

Control Plane must not visually clone Event. Event's MudBlazor component structure, interaction handling, accessibility implementation, BFF integration, and HAL affordance patterns are reference material. Control Plane's visual language remains governed by `DESIGN.md`: a quiet fleet console, dark-mineral neutrals, restrained green command accents, Inter typography, 4px spacing, compact operator information density, and responsive behavior at 375px, 768px, and 1280px.

### 3.4 Architectural Equivalence

Event predominantly expresses its HTTP surface through controllers and mature API conventions. Control Plane uses endpoint-extension/minimal-API modules. Findings will compare behavior and governance, not demand controller syntax where endpoint modules provide an equivalent or stronger result.

## 4. Evidence Method

### 4.1 Source Priority

Evidence is ranked in this order:

1. Executed build, test, schema, or static-analysis output.
2. Current source code and generated contracts.
3. Architecture tests that enforce repository behavior.
4. Authoritative repository governance and design documents.
5. Archived plans and migration records.
6. Comments or descriptive documents not backed by current implementation.

### 4.2 Citation Convention

Repository evidence uses repo-relative paths and line anchors where stable:

- `[Event: path/to/file:line]`
- `[Control Plane: path/to/file:line]`
- `[Verification: artifact-name]`

Exact line anchors will be added during the detailed source passes. Directory-level instructions will name both the Event source territory to inspect and the Control Plane target territory to modify.

### 4.3 Working-Tree Caveat

The Control Plane comparison is against the current filesystem, which contains a substantial concurrent implementation not yet represented as one clean commit. The audit will not revert or modify that work. Claims about current behavior will cite files, generated contracts, and executable checks rather than infer completeness from Git history alone.

## 5. Preliminary Reality Check

The initial premise that Control Plane uses almost none of Event's mature conventions is directionally useful but too broad as a factual conclusion. Control Plane already implements several strong equivalents:

- Clean Architecture projects spanning Domain, Application, Persistence, Infrastructure, API, Blazor, AppHost, migration, and service defaults.
- Disjoint human, partner-machine, and registration-challenge authentication paths.
- Central HAL mutation registration with startup failure for unregistered mutations.
- RFC 7807 problem details and chained exception handling.
- Endpoint-scoped rate limits and timeouts.
- Generated OpenAPI and private clients with determinism/staleness checks.
- Opaque BFF sessions with server-held tokens, serialized refresh leases, and fail-closed rotation/logout.
- Idempotency, optimistic revisions, advisory-lock capacity controls, and append-only evidence.
- HAL-gated high-impact operator commands.

The deep audit therefore focuses on incomplete breadth, inconsistent application, missing enforcement, duplicated implementation, weaker testing, and missed reuse of mature Event Blazor patterns. Existing parity will be retained rather than rewritten.

### 5.1 First-Wave Reconciliation

The completed API, Blazor, security, persistence, operations, and webhook source passes materially narrow the opening hypothesis:

1. **Wholesale API immaturity is refuted.** Control Plane already has Clean Architecture, disjoint human and machine authority, RFC 7807, central HAL mutation registration, application-managed idempotency, transactions, leases, durable callback/outbox processing, deterministic generated contracts, and strong provider boundaries. The principal API gap is that these conventions are not yet governed by an Event-sized endpoint inventory, authorization matrix, HAL lifecycle matrix, and all-route contract suite.
2. **Wholesale BFF or UI replacement is refuted.** The private host's protected persistent tickets, serialized refresh lease, compare-and-swap token rotation, server-only bearer forwarding, antiforgery logout, no-replay reconnection contract, generated-client service boundary, and fleet-console design are strengths. Event should supply missing HAL target checks, state-management patterns, accessibility conventions, and test breadth, not a replacement host or visual identity.
3. **The webhook premise splits into three protocols.** Product/domain publication is not implemented and must be Svix-only if a concrete external event contract exists. Authenticated provider callback ingestion remains unavailable and must stay fail-closed until authenticity can be verified. Partner onboarding callbacks are already a separate HMAC-signed, SSRF-resistant, durable at-least-once automation protocol and should not be deleted by semantic accident.
4. **Several apparent gaps disappeared under direct inspection.** Transactions, operation leases, callback source, dead-letter handling, migration serialization, management-only metrics, generated-client determinism, and route-level HAL gating are implemented. Recommending replacements for them would create duplication rather than alignment.
5. **The remaining high-risk gaps are enforcement and evidence gaps.** These include complete endpoint/request authorization inventory, cross-owner matrices, resource-target HAL validation, all-relation UI lifecycle tests, actor-aware workload policies, product-domain Svix ambiguity recovery, and authenticated browser accessibility/responsive evidence.

This reconciliation is authoritative for the remainder of the report. Archived plans, stale worker observations, or superficial filename comparisons must not reintroduce claims contradicted by current source and executable tests.

### 5.2 Second-Wave Reconciliation

The focused endpoint, HAL, event-demand, runtime-evidence, and official Svix counter-audits produced five further corrections that control the final roadmap:

1. **The private authority surface is broad and countable.** The observed native OpenAPI document and generated client contain 74 API operations. Application authority includes 55 human-operator request types, 18 partner-machine request types, and one separately protected registration-completion command whose route/body identity, one-time challenge, dedicated security metadata, and registration rate policy form its boundary. This strengthens the conclusion that the architecture exists; the remaining gap is an executable route-by-route posture inventory and adversarial ownership matrix.
2. **HAL method correctness has a confirmed defect, not merely a missing defense.** `src/Event.ControlPlane.API/Infrastructure/ControlPlaneMutationRelations.cs` constructs every mutation link with method `POST`. `src/Event.ControlPlane.API/Customers/CustomerEndpointExtensions.cs` maps customer update with `MapPut`, then uses that shared helper. `FleetControlPlaneApiAdapter` preserves the advertised method. A representation-following client therefore receives `POST` for a `PUT` action. The final roadmap must first make method an explicit producer input and then enforce relation/href/method/resource identity through API and UI contract tests.
3. **Immediate product-domain Svix implementation is deferred, not mandatory.** Exhaustive current source, dependency, documentation, archive, generated-contract, test, and Git-history searches found no named product-event consumer, recipient, event catalog, or compatibility contract. The only concrete outbound event contract is the separate `client_onboarding.*` partner callback protocol. Svix remains the only permitted provider if a product-publication contract is later approved, but creating schemas, persistence, workers, credentials, portal surfaces, and operator UI now would be speculative.
4. **Official Svix guarantees are narrower than an exactly-once design.** Current first-party documentation states that POST `Idempotency-Key` responses are retained for up to 12 hours, delivery is at least once, and recipients must deduplicate the stable `webhook-id`. Default payload retention is 90 days and can be set per message. The report must not infer indefinite provider readback or exactly-once delivery; any future implementation must persist its own durable evidence and revalidate supported reconciliation APIs at that time.
5. **Runtime evidence is uneven by layer.** Worker leases, expiry recovery, retries, dead letters, idempotency, reconciliation, and health gates have strong source and test evidence. Concurrent migration-lock failure, coordinated restore, end-to-end request-to-worker/provider trace linkage, and authenticated browser axe/keyboard/reflow/forced-colors/reduced-motion/reconnect/visual behavior remain unproven by executable repository evidence.

These corrections remove product-domain Svix implementation from the current mandatory roadmap, elevate HAL verb integrity to a present contract defect, and focus the final expansion wave on route integrity, risk-weighted HTTP-edge tests, minimum operational drills, and authenticated browser evidence.

### 5.3 Final Expansion Reconciliation

The final mutation-integrity, operational-drill, browser-evidence, and security-weighted test passes produced no new research branch. They close the remaining questions as follows:

1. **Customer update is the sole current HAL verb defect.** The current API has one non-`POST` mutation: `PUT /api/customers/{customerAccountId}`. The shared `ControlPlaneMutationRelations.Add` helper advertises every mutation as `POST`, so customer update alone is wrong today. No `PATCH` or `DELETE` mutations were found. The immediate correction is method-aware link production plus an inventory test that compares every advertised relation to endpoint metadata.
2. **Registration completion is intentionally challenge-authenticated.** `POST /api/managed-event-instances/{id}/registration` is anonymous only with respect to bearer JWT. Its actual authentication boundary is the one-time `X-Registration-Challenge`, route/body managed-instance equality, dedicated OpenAPI security metadata, dedicated rate policy, scoped expiry/hash validation, challenge consumption, replay-safe receipt, and cleanup worker. The gap is HTTP-edge contract evidence, not a missing bearer requirement.
3. **Operational mechanisms exist, but six drills remain unexecuted.** The final roadmap must add concurrent migration-lock proof, failed-migration readiness proof, generic lease reclaim, management-port metrics isolation, end-to-end correlation, and coordinated restore. Source and runbook inspection cannot substitute for executing these failure modes.
4. **No authenticated real-browser evidence exists.** Current host, integration, characterization, and bUnit tests remain valuable. They do not prove keyboard operation, runtime focus, axe results, reconnect behavior, responsive reflow, forced colors, reduced motion, mixed direction, visual stability, or secret absence in a real authenticated browser. A small Playwright project over the existing AppHost/Keycloak topology is the minimum missing layer.
5. **HTTP-edge work should be risk-weighted.** The first dedicated suites should cover support-grant authority, registration completion, evidence export, callback one-time secrets, page action dispatch, deployment/provider effects, and Coolify connection lifecycle. Support-grant concepts already occur in application tests; the precise gap is the absence of a dedicated exhaustive feature and HTTP contract suite.

Research convergence is now reached. All first-wave leads were investigated through two expansion waves. The final wave produced no unchecked lead: remaining items are code corrections, executable tests, browser evidence, or operational drills. Sections 12 through 15 therefore replace provisional questions with a decision-complete implementation and verification plan.

## 6. Repository Maps

### 6.1 Event Reference Territories

To be expanded with exact files:

- API host, controllers, filters, middleware, exception handling, HAL, OpenAPI, rate limiting, caching, and ETags.
- Application commands, queries, handlers, validators, DTO mapping, specifications, authorization, and caching.
- Domain aggregates, lookup types, events, and invariants.
- Persistence repositories, query filters, migrations, interceptors, and outbox processing.
- Blazor host, BFF, generated client, services, shared components, pages, design tokens, CSS isolation, accessibility, reconnection, and tests.
- Aspire, health checks, telemetry, deployment, webhook delivery, and operational runbooks.
- Architecture, integration, unit, accessibility, and rendering tests.

### 6.2 Control Plane Target Territories

Current solution projects:

- `src/Event.ControlPlane.API`
- `src/Event.ControlPlane.AppHost`
- `src/Event.ControlPlane.Application`
- `src/Event.ControlPlane.Blazor`
- `src/Event.ControlPlane.Client`
- `src/Event.ControlPlane.Domain`
- `src/Event.ControlPlane.Infrastructure`
- `src/Event.ControlPlane.MigrationService`
- `src/Event.ControlPlane.Persistence`
- `src/Event.ControlPlane.ServiceDefaults`

Current test projects:

- `tests/Event.ControlPlane.API.IntegrationTests`
- `tests/Event.ControlPlane.Application.UnitTests`
- `tests/Event.ControlPlane.Architecture.Tests`
- `tests/Event.ControlPlane.Blazor.IntegrationTests`
- `tests/Event.ControlPlane.Infrastructure.IntegrationTests`
- `tests/Event.ControlPlane.Migration.CharacterizationTests`

## 7. Event API Reference Baseline

> Goalpost 1 completed from direct source inspection and the first dedicated API-architecture research lane. This is the reference baseline, not yet the Control Plane gap verdict. Section 8 will decide which behaviors already exist, which are missing, and which are intentionally different.

### 7.1 Baseline conclusion

Event's API strength does not come primarily from MVC controllers. It comes from a set of mutually reinforcing contracts:

1. The HTTP pipeline has an intentional and tested order.
2. Endpoint posture is explicit metadata rather than convention by memory.
3. RFC 7807 is the common failure protocol across validation, authentication, authorization, throttling, concurrency, and infrastructure failure.
4. HAL links are server-computed capabilities and the UI's action authority.
5. Authentication at the endpoint is backed by authorization inside the MediatR pipeline.
6. Tenant identity is resolved before authentication and bound again after authentication.
7. Side effects are accepted transactionally and dispatched through durable records.
8. Idempotency compares the full request, principal, and tenant identity rather than merely remembering a key.
9. OpenAPI and generated clients are build artifacts governed by executable invariants.
10. Architecture and integration tests fail when those contracts drift.

The Control Plane should align to those behaviors. It should not be rewritten into MVC merely to resemble Event syntactically. Its endpoint-extension/minimal-API organization is valid when it exposes equivalent metadata, failure contracts, authorization depth, HAL semantics, and tests.

### 7.2 Canonical source map

The following Event files are the primary source set for API alignment:

| Concern | Event source | Why it matters |
|---|---|---|
| Composition root and pipeline | `../Event/src/Explore.API/Program.cs` | Defines registrations, startup gates, background workers, OpenAPI, health checks, and middleware order. |
| API rules | `../Event/docs/API.md` and `../Event/docs/QUICK_REFERENCE.md` | States the intended controller, HAL, auth, cache, timeout, and error contracts. |
| Endpoint posture | `../Event/src/Explore.API/Attributes/EndpointClassificationAttribute.cs` | Metadata source consumed by OpenAPI and architecture tests. |
| OpenAPI posture export | `../Event/src/Explore.API/OpenApi/EndpointClassificationTransformer.cs` | Emits endpoint class, rate policy, cache policy, and tenant mode. |
| Operation ID governance | `../Event/src/Explore.API/OpenApi/OperationIdInvariantTransformer.cs` | Rejects missing, placeholder, and generated collision operation IDs. |
| Error mapping | `../Event/src/Explore.API/ExceptionHandling/` | Central RFC 7807 factories and exception handlers. |
| Command-result mapping | `../Event/src/Explore.API/ExceptionHandling/CommandResponseResultMapper.cs` | Maps application outcomes to stable HTTP status/problem contracts. |
| HAL assembly | `../Event/src/Explore.API/Hateoas/ResourceAssemblerBase.cs` | Batches authorization and materializes detail, item, collection, and pagination links. |
| HAL route authority | `../Event/src/Explore.API/Hateoas/RouteNames.cs` | Provides stable route names shared by endpoints and link policies. |
| HAL policy examples | `../Event/src/Explore.API/Hateoas/Policies/` | Encodes lifecycle- and authorization-sensitive affordances. |
| Tenant discovery | `../Event/src/Explore.API/Middleware/ApiTenantResolutionMiddleware.cs` | Resolves requested tenant before authentication without trusting API-key hints. |
| Tenant binding | `../Event/src/Explore.API/Middleware/ApiTenantPostAuthenticationMiddleware.cs` | Binds principal tenant after authentication and fails closed on mismatch. |
| Idempotency | `../Event/src/Explore.API/Middleware/IdempotencyMiddleware.cs` | Implements tenant-scoped semantic replay and conflict detection. |
| Conditional reads | `../Event/src/Explore.API/Middleware/ETagMiddleware.cs` | Adds weak SHA-256 ETags and 304 handling for bounded JSON/HAL responses. |
| Cache policy catalog | `../Event/src/Explore.API/Extensions/CachingExtensions.cs` | Centralizes no-cache defaults and explicit public/auth-aware output-cache policies. |
| Rate policy catalog | `../Event/src/Explore.API/Extensions/RateLimitingExtensions.cs` | Centralizes named policy, partition, retry, telemetry, and 429 behavior. |
| Timeout policy catalog | `../Event/src/Explore.API/Extensions/RequestTimeoutExtensions.cs` | Defines bounded Default, Lookup, Complex, and ControlPlane tiers. |
| Handler authorization | `../Event/src/Explore.Application/Behaviors/AuthorizationBehavior.cs` | Enforces resource/action authorization inside MediatR. |
| Representative transactional write | `../Event/src/Explore.Application/Features/Events/Handlers/Commands/CreateEventCommandHandler.cs` | Demonstrates manual validation, one transaction, outbox write, then cache invalidation. |
| Query composition | `../Event/src/Explore.Application/Specifications/Events/EventQuerySpecification.cs` | Keeps complex read criteria immutable and out of controllers. |
| Tenant query filters | `../Event/src/Explore.Persistence/ExploreDbContext.QueryFilters.cs` | Enforces tenant/soft-delete isolation centrally across mapped entities. |
| Durable outbox mapping | `../Event/src/Explore.Persistence/Configurations/Entities/OutboxMessageConfiguration.cs` | Defines polling, retry, correlation, and dedup indexes. |
| Idempotency mapping | `../Event/src/Explore.Persistence/Configurations/Entities/IdempotencyRecordConfiguration.cs` | Enforces unique key-per-tenant identity and cleanup indexes. |
| Incoming webhook evidence | `../Event/src/Explore.Persistence/Configurations/Entities/IncomingWebhookMessageConfiguration.cs` | Preserves exact bytes, hash, provenance, claims, leases, settlement, and redrive evidence. |
| HTTP contract enforcement | `../Event/tests/Event.API.IntegrationTests/Features/ContractInvariantsTests.cs` | Verifies OpenAPI, operation IDs, HAL schemas, enums, and posture metadata. |
| Endpoint auth enforcement | `../Event/tests/Event.API.IntegrationTests/Features/EndpointAuthorizationMatrixTests.cs` | Exercises explicit anonymous, user, tenant-admin, and instance-admin access. |
| Classification enforcement | `../Event/tests/Event.Architecture.Tests/EndpointClassificationArchitectureTests.cs` | Requires classifications and protects mutation/admin posture. |
| Idempotency enforcement | `../Event/tests/Event.API.IntegrationTests/Features/IdempotencyMiddlewareTests.cs` | Locks replay, conflict, tenant, and ephemeral-token behavior. |

All `../Event/...` paths above are repository-relative conceptual references from Control Plane to its sibling repository. Implementation work must inspect the absolute source under `/home/amir/ISLAMU/Github/Event`; it must not create a project reference from public Event back to private Control Plane.

### 7.3 Request-pipeline order is an API contract

`../Event/src/Explore.API/Program.cs:605-685` applies the relevant middleware in this order:

1. Exception handling.
2. Forwarded headers.
3. Security headers.
4. Correlation ID.
5. Structured request logging.
6. Response compression.
7. Optional HTTPS redirection.
8. RFC 7240 `Prefer` processing for HAL.
9. Routing.
10. Pre-authentication tenant resolution.
11. Request timeouts.
12. Conflicting-authentication detection.
13. Authentication.
14. Post-authentication tenant binding.
15. MCP runtime gating.
16. Localization.
17. Idempotency.
18. Rate limiting.
19. Authorization.
20. Support-access audit.
21. Scheduler integration.
22. Output caching.
23. ETag handling.
24. Controller and health endpoint mapping.

The order expresses dependencies. Tenant hints must exist before authentication selects or validates a credential, but principal-bound tenant authority cannot be established until after authentication. Idempotency must capture the authorized request identity but execute before the endpoint mutates state. Output cache and ETag operate only after authentication, tenant resolution, authorization, and write controls have established whether the response may be shared or reused.

#### Control Plane adaptation rule

Do not copy the list mechanically. Create an equivalent pipeline-order test for the middleware that Control Plane actually uses. The test must prove at least:

- exception handlers can normalize failures from later middleware;
- forwarded headers are accepted only from configured proxies before origin-sensitive controls run;
- authentication is established before application authorization;
- antiforgery protects cookie-authenticated unsafe BFF requests;
- rate limiting and timeouts wrap endpoint execution consistently;
- output caching, if introduced, cannot cache personalized HAL or sensitive responses;
- correlation and tracing context reaches endpoint, application, persistence, and outbound-provider operations.

### 7.4 Strict JSON and RFC 7807 failure semantics

`../Event/src/Explore.API/Program.cs:202-224` configures source-generated `System.Text.Json` metadata, camel-case naming, null omission, string enums, and `JsonUnmappedMemberHandling.Disallow`. Unknown input members therefore fail instead of silently disappearing. Model-state failures pass through a custom validation problem factory.

`../Event/src/Explore.API/Extensions/ExceptionHandlingExtensions.cs:9-57` installs `AddProblemDetails`, adds `traceId`, timestamp, and correlation metadata, and chains validation before global exception handling. The files under `../Event/src/Explore.API/ExceptionHandling/` specialize the same protocol for:

- model binding and unsupported media type;
- FluentValidation/application validation;
- authentication challenges and authorization forbids;
- domain/application conflict, not-found, gone, and unavailable outcomes;
- rate-limit and quota exhaustion;
- unexpected failures without leaking secret-bearing details.

`CommandResponseResultMapper.cs` is broad and mature, but its size is not itself a pattern to reproduce. The reusable pattern is one HTTP translation boundary with stable status/code semantics. Control Plane should extend its existing `ProblemDetails/ControlPlaneExceptionHandlers.cs` and application-result conversion rather than import Event's mapper wholesale.

#### Required equivalent behavior

- Every non-success response uses `application/problem+json` where an HTTP body is appropriate.
- Every stable machine-readable error has a code independent of the human title/detail.
- Validation errors preserve field-level information without exposing request secrets.
- Authentication and authorization failures do not fall back to framework HTML or empty bodies.
- Provider failures are translated into bounded categories; raw response bodies, credentials, signed URLs, and full callback destinations remain absent.
- Integration tests assert status, media type, stable code, trace/correlation metadata, and redaction.

### 7.5 Endpoint classification is executable governance

`EndpointClassificationAttribute.cs:8-32` is explicitly the source of endpoint-class metadata. `EndpointClassificationTransformer.cs:15-64` emits the effective posture into OpenAPI as:

- `x-endpoint-class`;
- `x-rate-limit-policy`;
- `x-output-cache-policy`;
- `x-tenant-mode=multi-tenant-required` where applicable.

`OperationIdInvariantTransformer.cs:11-110` rejects missing, HTTP-verb-only, and generated collision-suffix operation IDs in development. `ContractInvariantsTests.cs:55-452` separately proves uniqueness and schema shape. Event therefore makes generated-client quality a server responsibility.

Control Plane already has endpoint extension modules and native private OpenAPI generation. It should adapt this pattern as endpoint-builder metadata and startup/architecture validation rather than add MVC attributes solely for parity. Each endpoint should expose, in one inspectable place:

- stable operation ID;
- auth scheme/policy;
- actor kind where relevant;
- rate-limit policy;
- timeout policy;
- cache posture;
- sensitivity/redaction classification;
- idempotency requirement;
- HAL resource/relation classification;
- tenant, partner, customer, or managed-instance scope.

The generated OpenAPI document should carry the metadata that is safe and useful to client/tooling consumers. Architecture tests should compare endpoint inventory against the metadata registry and fail for unclassified endpoints.

### 7.6 HAL is authorization output, not decoration

`ResourceAssemblerBase<TDto,TListDto>` in `ResourceAssemblerBase.cs:13-347` implements four important behaviors:

1. It separates detail policy from collection policy.
2. It honors `Prefer: return=minimal` by omitting links and skipping authorization evaluation.
3. It flattens and deduplicates authorization checks for all collection items before materializing links.
4. It fails closed: denied capabilities and unresolved named routes produce no link.

The assembler creates detail links, per-item links, collection actions, and pagination links from named routes. This avoids per-row authorization calls and keeps representation policy out of controllers. The policy set under `../Event/src/Explore.API/Hateoas/Policies/` demonstrates that links can depend on both authorization and lifecycle state.

#### Control Plane copy/adapt instruction

Control Plane already has a central mutation-relation registry and startup failure for unregistered mutations. Preserve that stronger centralized invariant. Adapt Event's remaining strengths around it:

- define separate collection and detail relation producers when lifecycle context differs;
- batch application authorization where a fleet collection would otherwise cause N+1 checks;
- ensure all mutation affordances are absent when authorization, lifecycle, revision, capacity, or support-grant checks fail;
- keep mutation endpoints server-authorized even when `_links` was present;
- support a minimal representation only if it materially reduces operator/fleet payload size;
- generate links from stable endpoint names, not hand-built URL strings;
- test relation absence as aggressively as relation presence.

Never add client-side role/claim inspection to decide whether an action button appears. The Blazor client must use `_links` presence and must still handle a race where the server rejects a formerly advertised action.

### 7.7 Defense-in-depth authorization

Event does not treat `[Authorize]` as sufficient. `AuthorizationBehavior.cs:52-107` inspects cached `[AuthorizeResource]` metadata, obtains dynamic resource identity/attributes from `ISecureRequest`, enriches attributes, and then calls centralized enforcement. `EnforceAuthorizationAsync:334-370` records resource/action/request telemetry and throws on denial.

`CreateEventCommand.cs:1-39` demonstrates a secured request returning `BaseCommandResponse<Guid>`. The endpoint controls whether a caller may enter the operation; the MediatR behavior controls whether that actor may perform the action on the requested resource.

Control Plane's existing `Application/Behaviors/AuthorizationBehavior.cs` is conceptually aligned and in important ways stricter: it fails when actor context is missing, when no authorizer matches a protected request, or when authorization is ambiguous. The alignment goal is therefore not to copy Event's provider flexibility. It is to prove complete request coverage:

- every protected command/query has exactly one intended authorizer;
- human and partner-machine request families cannot cross-authorize;
- partner/customer/instance identifiers are verified against the actor context rather than accepted from payloads;
- background work restores persisted scope instead of ambient request state;
- support grants narrow authority and never become impersonation;
- architecture tests fail for protected requests lacking an authorizer.

### 7.8 Two-phase tenant and scope binding

`ApiTenantResolutionMiddleware.cs:29-117` resolves tenant slug/host before authentication. An API-key request records the requested tenant but does not make that caller-controlled value authoritative. `ApiTenantPostAuthenticationMiddleware.cs:27-270` then binds or compares the authenticated API-key tenant, emits safe metrics/logs, and returns a generic 404 on mismatch to resist tenant enumeration.

Control Plane's domain is partner/customer/managed-instance scope rather than Event's tenant context, so a literal tenant middleware copy would be wrong. The reusable invariant is two-source binding:

- route/body/query scope identifies the requested resource;
- authenticated actor claims identify the permitted scope;
- application authorization compares both and fails closed;
- persistence queries include the authorized scope rather than querying globally and filtering afterward;
- background jobs persist the authoritative scope alongside the work item;
- mismatch responses do not disclose whether an out-of-scope resource exists.

This should be reviewed per endpoint family in Section 8, especially partner automation, support grants, customer lifecycle, fleet operations, and evidence export.

### 7.9 Idempotency compares semantic request identity

`IdempotencyMiddleware.cs:49-203` applies only to write verbs with `Idempotency-Key`. It rejects malformed keys, resolves tenant identity, computes request identity, and looks up the key within the tenant. Replay occurs only if all stored identity dimensions match:

- HTTP method;
- normalized target;
- content type and body hash;
- principal fingerprint;
- tenant identity.

Same-key reuse with a different identity is a conflict rather than a replay. Eligible response status, content type, and body are persisted. Duplicate insertion races are tolerated without unsafe logging. Application-managed AI sends and short-lived Svix portal access are excluded because replaying an ephemeral token would be incorrect.

`IdempotencyRecordConfiguration.cs:10-45` enforces the unique `(Key,TenantId)` boundary and expiry cleanup index. The test suite verifies changed body, content type, route, method, principal, and tenant behavior, including semantically equivalent JSON replay and Svix portal bypass.

#### Control Plane adaptation rule

Control Plane already uses operation-specific idempotency and at-most-once provider mutation semantics. Do not replace those with a broad middleware blindly. Use Event's comparison dimensions as the minimum threat model for any generic idempotency facility, while preserving operation-ledger semantics where external provider acceptance may be ambiguous.

Specifically:

- a provider mutation must not be blindly retried after an ambiguous network result;
- idempotency cannot claim success until local acceptance/evidence is durable;
- ephemeral secrets, tickets, portal URLs, and one-time credentials must never be replay-cached;
- key ownership must include actor and partner/customer/instance scope;
- stored responses must be bounded and secret-safe;
- conflicts must be distinguishable from in-progress and previously completed operations.

### 7.10 Conditional requests, caching, rate limits, and timeouts

`ETagMiddleware.cs:10-116` handles successful JSON/HAL `GET` and `HEAD` responses up to 256 KiB. It hashes the response with SHA-256, truncates to eight bytes for a weak ETag, and returns 304 for matching `If-None-Match`. It uses recyclable streams and pooled buffers to bound allocation.

`CachingExtensions.cs:9-81` defaults toward no-cache and names explicit policies for public, lookup, list, detail, tenant-navigation, experience-shell, system-config, and sitemap data. Auth-aware HAL policies vary on authorization and relevant tenant/host/query/route dimensions. Sensitive and presigned responses remain no-store.

`RateLimitingExtensions.cs:40-452` defines Global, Authenticated, Write, PublicIngestion, SetupSecret, AnalyticsRelay, AiAssistant, and ControlPlane policies. Partitions prefer managed-instance identity, API-key identity, authenticated subject, and then proxy-aware client IP. Testing can replace policies with no-limit partitions. Rejections are RFC 7807 with stable code, retry metadata, metrics, and safe logs.

`RequestTimeoutExtensions.cs:8-67` defines Default, Lookup, Complex, and ControlPlane timeout tiers with configurable bounds and 504 behavior.

#### Control Plane adaptation rule

Build a small policy catalog around Control Plane's actual workloads rather than copying every Event policy. At minimum distinguish:

- human operator reads;
- human mutations;
- partner-machine automation;
- registration challenge/bootstrap;
- fleet-wide or evidence-export reads;
- provider-bound operations;
- health/readiness.

Partition partner traffic by verified partner identity, not caller IP alone. Scope ETags to safe read models and include revision semantics where mutation commands already use optimistic concurrency. Do not cache support, registration credentials, generated secrets, provider portal/ticket URLs, or personalized mutation affordances in a shared cache.

### 7.11 Transactional CQRS and durable side effects

`CreateEventCommandHandler.Handle:178-263` is the representative Event write flow:

1. Validate.
2. Resolve actor and publisher context.
3. Evaluate lifecycle readiness.
4. Execute aggregate and related writes inside `IUnitOfWork.ExecuteInTransactionAsync`.
5. Insert notification-fanout outbox work inside the same transaction.
6. Commit.
7. Invalidate detail/list caches after commit.

`ValidateRequestAsync:265-291` manually constructs the validator with required repositories/lookups. This manual-instantiation rule is project-specific and architecture-tested. Control Plane should retain its own established validator organization unless a concrete defect exists; the transferable behavior is that validation occurs before mutation and that authoritative checks are repeated inside the transactional/application boundary where races matter.

`EventQuerySpecification.cs:27-160` demonstrates immutable query composition for direct, junction/subquery, custom-property, module-aspect, and sort criteria. The transferable lesson is to keep complex query policy in typed application/persistence contracts rather than endpoint-local LINQ.

`OutboxMessageConfiguration.cs:10-44` configures JSONB payload, bounded type/error fields, retries, and indexes for polling, aggregate correlation, and deduplication. Side effects are therefore recoverable without holding a database transaction open across a network call.

Control Plane already has transactionally durable operations, audit/commercial facts, and at-most-once provider-mutation records. Section 8 must identify every write that still performs a remote call before local acceptance is durable, every background path that lacks a lease/fence, and every retry path that cannot distinguish safe retry from ambiguous acceptance.

### 7.12 Tenant filters and persistence boundaries

`ExploreDbContext.QueryFilters.cs` centrally applies named tenant and soft-delete filters across Event's mapped entities. Several resources have special global-plus-tenant semantics or inherit isolation through a parent relationship. `ExploreDbContext` exposes the ambient tenant filter value and defaults to a fail-closed posture.

The Control Plane must not invent an ambient Event tenant where its domain uses explicit partner/customer/managed-instance ownership. It should copy the enforcement principle:

- repository queries return entities, not transport DTOs;
- ownership/scope restrictions live in reusable repository/query specifications;
- unique and check constraints enforce invariants again in PostgreSQL;
- bypasses are explicit, narrow, and architecture-tested;
- privileged fleet views are separate queries, not accidental unscoped access;
- migrations add constraints/indexes without network calls or mutable external dependencies.

### 7.13 Durable webhook evidence that remains relevant under Svix-only delivery

Event's public/self-hosted product supports Local, Svix, Composite, DryRun, and disabled provider modes. Control Plane must not copy that mode matrix, local delivery processor, local retry scheduler, endpoint-safety policy, or local health checks.

The following Event invariants remain relevant even when Svix is the only product-domain delivery provider:

- canonical exact payload bytes;
- SHA-256 payload identity;
- immutable message/event identity;
- provider publication state distinct from canonical acceptance;
- external provider IDs treated as links, not local authority;
- idempotent publication and reconciliation;
- bounded payload retention and payload clearing;
- safe failure categories without response-body leakage;
- verified Svix consumer/application binding before exposing portal affordances;
- no-store behavior for short-lived portal URLs;
- canonical event-type catalog synchronized to Svix;
- signed callback intake with timestamp tolerance and fixed-time comparison where Svix operational callbacks are consumed.

Relevant Event sources include:

- `../Event/src/Explore.Domain/WebhookMessage.cs`;
- `../Event/src/Explore.Domain/WebhookProviderPublication.cs`;
- `../Event/src/Explore.Domain/WebhookProviderLink.cs`;
- `../Event/src/Explore.Application/Webhooks/DefaultWebhookPayloadBuilder.cs`;
- `../Event/src/Explore.Application/Webhooks/WebhookEventTypeRegistry.cs`;
- `../Event/src/Explore.Infrastructure/Webhooks/SvixWebhookDeliveryProvider.cs`;
- `../Event/src/Explore.Infrastructure/Webhooks/SvixAppPortalService.cs`;
- `../Event/src/Explore.Infrastructure/Webhooks/SvixEventTypeSyncService.cs`;
- `../Event/src/Explore.Infrastructure/Webhooks/WebhookSignatureService.cs`.

Section 11 will separately decide whether Control Plane's existing partner onboarding callback sender is a product-domain webhook that should move to Svix or a specialized automation callback that should retain its SSRF-hardened direct-delivery contract. It must not be silently classified from documentation alone.

### 7.14 OpenAPI and generated-client governance

Event's native OpenAPI registration in `Program.cs:249-268` combines security transformers, string-enum handling, HAL schema transformation, stable operation IDs, endpoint classification, managed-control-plane security, and upload-body correction. `Explore.API.csproj` emits the checked-in schema, while the Blazor client project regenerates `EventApiClient.g.cs` through NSwag.

`ContractInvariantsTests.cs` verifies that:

- OpenAPI is reachable;
- URL-segment versioning is absent;
- method/path pairs and operation IDs are unique;
- operation IDs are not placeholders;
- HAL collection schemas expose typed `_embedded`, `_links`, and pagination;
- HAL detail wrappers remain flattened;
- plain DTO schemas are not mutated with HAL members;
- public enums are strings;
- endpoint posture extensions are present;
- managed operations declare the dedicated credential scheme.

Control Plane already generates a private native OpenAPI document plus Blazor and Coolify clients through `scripts/generate-control-plane-contracts.sh`, with stale/determinism checks in `scripts/check-generated-contracts.sh`. The alignment work should enhance this existing chain, not replace it with Event's exact tool invocation. Generated files must remain generated and must never be manually edited.

### 7.15 Executable enforcement is the real maturity gap to measure

Event's reference strength is best visible in tests, not file count. Its enforcement suite includes:

- `ContractInvariantsTests.cs` for OpenAPI and HAL shape;
- `EndpointAuthorizationMatrixTests.cs` for explicit role/posture behavior;
- `EndpointClassificationArchitectureTests.cs` for classification and mutation/admin rules;
- `ApiContractArchitectureTests.cs` and `ApiConventionTests.cs` for route, response, versioning, and controller boundaries;
- `MiddlewareOrderTests.cs` for tenant/error pipeline behavior;
- `ProblemDetailsContractTests.cs` for real 401/403/415/429 and problem bodies;
- `IdempotencyMiddlewareTests.cs` for semantic replay and conflict;
- `ETagTests.cs` for conditional GET behavior;
- extensive per-resource HAL policy tests;
- fail-closed tenant-filter integration tests.

The Control Plane comparison must therefore ask two questions for every claimed convention:

1. Is the behavior implemented?
2. Will a test fail if a future endpoint or handler bypasses it?

Documentation parity without executable inventory checks is partial parity. Section 8 will grade existing Control Plane behavior against both questions.

### 7.16 What must not be copied mechanically

The following are explicit exclusions or adaptation points:

- Do not replace minimal API endpoint modules with MVC controllers solely for visual similarity.
- Do not import Event's Local, Composite, DryRun, disabled, or generic webhook-provider selection machinery.
- Do not import every public/self-hosted Event rate/cache/health policy into the private operator service.
- Do not add Cerbos/local/BYO authorization-provider fallback to Control Plane; its exact human/partner authorizers are intentionally stricter.
- Do not weaken Control Plane's first-class governed support grants into Event's session-reference model.
- Do not import Event's in-memory circuit token design over Control Plane's protected opaque server-ticket model.
- Do not copy `CommandResponseResultMapper.cs` as a monolith; extend Control Plane's existing result/problem boundary.
- Do not introduce Event tenant ambient state where explicit partner/customer/instance scope is the correct domain model.
- Do not hand-edit either repository's generated clients or schemas.
- Do not create a public Event dependency on private Control Plane code.

### 7.17 Baseline acceptance checklist for the next comparison

Section 8 will treat a Control Plane API area as fully aligned only when all applicable items are true:

- endpoint posture is explicit and inventory-testable;
- stable operation ID and generated-client shape are enforced;
- actor scheme and resource scope are checked at endpoint and application layers;
- mutation affordances derive from HAL and mutation execution reauthorizes;
- errors are stable, redacted RFC 7807 responses;
- idempotency/revision/at-most-once semantics match the operation's side effects;
- database acceptance is durable before network dispatch;
- background work has persisted scope, lease/fence, bounded retry, and terminal evidence;
- cache/ETag behavior is safe for identity and HAL variance;
- rate limit and timeout policies match actor/workload class;
- PostgreSQL constraints/indexes back application invariants;
- architecture/integration tests fail when a new endpoint bypasses the rule.

## 8. Control Plane API Non-Alignment Matrix

> Goalpost 2: direct current-source comparison completed. This section grades both implementation and enforcement. A behavior is only fully aligned when the current code implements it and an executable check prevents the next endpoint or handler from bypassing it.

### 8.1 Executive API assessment

The private Control Plane is not an empty or structurally primitive API. It already has substantial Clean Architecture boundaries, disjoint human and partner-machine authentication, fail-closed application authorization, RFC 7807 exception handling, strict mutation-relation registration, generated clients, durable idempotency records, transactional provisioning, owner leases, durable callback delivery, dead-letter evidence, support grants, and provider-client hardening.

The main non-alignment with Event is therefore not the absence of basic infrastructure. It is the breadth and automatic enforcement of API conventions. Event has repository-wide inventories and contract tests that make omissions fail immediately. Control Plane has strong feature-specific tests, but a new endpoint can still omit a stable operation posture, use a coarse rate/timeout policy, fail to declare application authorization, or expose incomplete HAL lifecycle affordances without one comprehensive test identifying the omission.

The implementation strategy should be:

1. Keep the current minimal API modules and private domain model.
2. Keep the existing stronger security and durability mechanisms.
3. Add small metadata and inventory layers around existing endpoints.
4. Expand contract and authorization matrices before adding optional response optimizations.
5. Add caching or ETags only after a specific safe read path demonstrates value.

### 8.2 Verified parity already present

The following capabilities are implemented and must not be re-created merely to resemble Event:

| Capability | Verified Control Plane implementation | Alignment verdict | Required action |
|---|---|---|---|
| Clean Architecture composition | `src/Event.ControlPlane.API/Program.cs`, `src/Event.ControlPlane.Application/ApplicationServicesRegistration.cs`, `src/Event.ControlPlane.Persistence/PersistenceServicesRegistration.cs`, and `src/Event.ControlPlane.Infrastructure/InfrastructureServicesRegistration.cs` | Aligned | Preserve project direction and private/public boundary. |
| Human versus partner-machine authority | `src/Event.ControlPlane.API/Authentication/ControlPlaneJwtAuthenticationExtensions.cs`, `src/Event.ControlPlane.Application/Authorization/HumanOperatorRequestAuthorizer.cs`, and `PartnerMachineRequestAuthorizer.cs` | Stronger private adaptation | Expand matrices; do not merge schemes or infer machine authority from human roles. |
| Application authorization | `src/Event.ControlPlane.Application/Behaviors/AuthorizationBehavior.cs` fails closed for `IAuthorizedRequest` when zero or multiple authorizers match | Aligned when requests opt in | Add an inventory test proving every sensitive request opts in. |
| RFC 7807 failures | `src/Event.ControlPlane.API/ProblemDetails/ControlPlaneExceptionHandlers.cs` maps authorization, validation, transport, concurrency, timeout, and unexpected failures with redaction | Aligned | Add broad real-endpoint contract tests; do not import Event's monolithic result mapper. |
| HAL mutation registry | `src/Event.ControlPlane.API/Infrastructure/ControlPlaneMutationRelations.cs` validates every mapped mutation has an allowlisted relation at startup | Stronger enforcement than the baseline minimum | Preserve and extend with lifecycle/detail/collection affordance tests. |
| Unit of work | `src/Event.ControlPlane.Persistence/Repositories/ControlPlaneUnitOfWork.cs` uses EF execution strategy and explicit transactions, including nested use | Aligned | Keep provider calls outside transaction scopes. |
| Provisioning leases | `src/Event.ControlPlane.Persistence/Repositories/OperationLeaseManager.cs` claims with owner, expiry, and optimistic concurrency | Aligned for correctness | Benchmark before considering `SKIP LOCKED`; current race handling is safe. |
| Provider-step transaction boundary | `src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.cs` persists attempt state, heartbeats, performs remote work outside the transaction, then persists outcome | Aligned | Add failure-injection and ambiguous-acceptance tests per provider operation. |
| Durable callback outbox | `ClientOnboardingCallbackEnqueuer.cs`, `ClientOnboardingCallbackDeliveryProcessor.cs`, `Domain/Messaging/Messaging.cs`, and `Persistence/Configurations/MessagingConfigurations.cs` | Aligned specialized delivery | Classify separately from Svix product-domain webhooks; do not delete based on naming alone. |
| Bounded retries and dead letters | `OutboxMessage.MarkFailed`, callback processor incident creation, and worker readiness state | Aligned | Verify terminal audit and operator recovery paths. |
| Application idempotency | `src/Event.ControlPlane.Application/Persistence/IdempotencyService.cs` plus unique `(route, actor, key)` persistence constraint | Aligned where adopted | Add a complete write inventory; do not force one global middleware over distinct side-effect semantics. |
| Deterministic generated contracts | `scripts/generate-control-plane-contracts.sh` and `scripts/check-generated-contracts.sh` build, regenerate, detect stale artifacts, and reject nondeterminism | Aligned | Extend the schema invariants inside the existing generation chain. |
| Strong production identity configuration | `tests/Event.ControlPlane.Architecture.Tests/ProductionIdentityConfigurationTests.cs` | Aligned | Preserve exact issuer/audience/client/mapping checks. |
| Partner authentication matrices | `tests/Event.ControlPlane.API.IntegrationTests/PartnerMachineAuthenticationTests.cs` | Aligned for covered endpoints | Expand from authentication into resource-ownership and all-endpoint authorization matrices. |

### 8.3 Prioritized non-alignment matrix

| ID | Area | Current Control Plane behavior | Event reference | Category | Gap/risk | Exact source to inspect | Exact target to change | Acceptance criteria | Priority |
|---|---|---|---|---|---|---|---|---|---|
| API-001 | Endpoint inventory | Endpoint modules commonly declare names, rate limits, timeouts, problem responses, and mutation relations, but no single inventory verifies the complete posture of every route | `../Event/tests/Event.API.IntegrationTests/Features/ContractInvariantsTests.cs`; `../Event/tests/Event.Architecture.Tests/EndpointClassificationArchitectureTests.cs` | Mandatory parity | A future endpoint can be valid at runtime while omitting security, workload, ownership, or contract metadata | All files named `*EndpointExtensions.cs`; `Program.cs`; `ControlPlaneMutationRelations.cs` | Add `ControlPlaneEndpointContractTests.cs` in API integration tests and, if useful, one small metadata record/extension under `API/Infrastructure` | Enumerate all endpoints and fail on missing unique operation name, auth posture, actor type, rate policy, timeout policy, success/problem contracts, ownership scope, idempotency posture for writes, or mutation relation | P0 |
| API-002 | Application authorization coverage | `AuthorizationBehavior` checks only `IAuthorizedRequest`; unmarked requests intentionally pass through | `../Event/src/Explore.Application/Behaviors/AuthorizationBehavior.cs`; Event authorization matrix tests | Mandatory parity | A sensitive request can accidentally bypass application authorization even if the HTTP endpoint is currently protected | `Application/Behaviors/AuthorizationBehavior.cs`; all MediatR request files; `Application/Authorization/AuthorizationContracts.cs` | Add `AuthorizationCoverageArchitectureTests.cs`; optionally add explicit marker for intentionally public/non-authorized requests | Every mutation and protected query is either `IAuthorizedRequest` with exactly one matching authorizer or an explicit documented exception; duplicate and zero-authorizer cases fail | P0 |
| API-003 | Resource-ownership authorization matrix | Authentication schemes and selected features are strongly tested; no broad matrix covers every customer, partner, instance, support, and operator boundary | `../Event/tests/Event.API.IntegrationTests/Features/EndpointAuthorizationMatrixTests.cs`; `CrossTenantIsolationTests.cs` | Mandatory parity | Correct authentication can still access an object owned by another partner/customer if one repository specification or authorizer omits scope | Partner, customer, deployment, managed-instance, onboarding, evidence, fleet, support endpoint/handler/authorizer files | Add table-driven `EndpointAuthorizationMatrixTests.cs` and `CrossOwnerIsolationTests.cs` to Control Plane API integration tests | For every endpoint class, test unauthenticated, wrong scheme, insufficient scope/role, wrong owner, governed support grant, expired/revoked grant, and allowed owner/operator paths | P0 |
| API-004 | Stable operation IDs | Most minimal endpoints use `.WithName`, and generated contracts are deterministic, but no broad test proves every operation name is present, semantic, and unique | `../Event/src/Explore.API/OpenApi/OperationIdInvariantTransformer.cs`; Event contract invariant tests | Mandatory parity | Generated client method names can drift or collide without a focused explanation | `API/OpenApi/ControlPlaneOpenApiExtensions.cs`; all endpoint modules; checked-in `API/schemas/openapi.json` | Add an OpenAPI operation-ID invariant transformer or test; prefer a test if runtime transformation is unnecessary | Every operation has a unique non-placeholder semantic ID; generated clients remain deterministic after two regenerations | P0 |
| API-005 | Endpoint posture in OpenAPI | Security schemes and special evidence/secret schemas are transformed, but rate, timeout, ownership, idempotency, sensitivity, and mutation relation are not exposed consistently | `../Event/src/Explore.API/OpenApi/EndpointClassificationTransformer.cs` | Reusable pattern | Operators and generated-client reviewers cannot audit the full runtime posture from the contract | `API/OpenApi/ControlPlaneOpenApiExtensions.cs`; proposed endpoint metadata from API-001 | Add `x-actor-kind`, `x-ownership-scope`, `x-rate-limit-policy`, `x-request-timeout-policy`, `x-idempotency`, `x-mutation-relation`, and `x-sensitive-response` where applicable | Checked-in OpenAPI contains expected extensions for every operation; contract tests compare endpoint metadata with schema extensions | P1 |
| API-006 | Rate-limit identity | Three fixed-window policies exist, but rate limiting runs before authentication and is not partitioned by operator, partner, registration challenge, customer, or managed instance | `../Event/src/Explore.API/Extensions/RateLimitingExtensions.cs` | Control Plane adaptation | Shared/global buckets can let one actor exhaust another actor's allowance and cannot express machine versus human workload economics | `API/Platform/ControlPlaneApiPlatformExtensions.cs`; auth actor resolution; endpoint policy assignments | Move identity-dependent limiting after authentication and use partitioned policies keyed by validated actor/partner/challenge identity with proxy-aware IP fallback | Tests prove actor isolation, wrong/untrusted identity fallback, forwarded-header trust, `Retry-After`, stable RFC7807 429, and testing-mode behavior | P1 |
| API-007 | Timeout classes | One 30-second timeout is attached broadly | `../Event/src/Explore.API/Extensions/RequestTimeoutExtensions.cs` | Control Plane adaptation | Evidence export, provider reconciliation, ordinary reads, writes, and health/config endpoints have different bounded execution requirements | `API/Platform/ControlPlaneApiPlatformExtensions.cs`; every `.WithRequestTimeout` call | Define a small catalog such as `Lookup`, `Mutation`, `ProviderOperation`, and `EvidenceExport`; avoid copying unused Event policies | Every operation declares an appropriate named timeout; 504 responses are RFC7807; cancellation reaches handlers and outbound clients | P1 |
| API-008 | Idempotency inventory | Feature handlers opt into `IdempotencyService`; no central middleware covers all writes, which is acceptable when semantics differ | `../Event/src/Explore.API/Middleware/IdempotencyMiddleware.cs`; Event idempotency tests | Mandatory behavioral parity | A new remote-effecting write may omit idempotency, hash incomplete authority, or scope a key too broadly/narrowly | `Application/Persistence/IdempotencyService.cs`; `Persistence/Configurations/MessagingConfigurations.cs`; all write handlers/endpoints | Add an explicit idempotency posture to endpoint metadata and a table-driven inventory test; retain application-managed reservations | Tests cover exact replay, payload conflict, route conflict, actor/owner isolation, in-progress response, expiry, insertion race, failed outcome, and exclusion of ephemeral secrets/URLs/tickets | P1 |
| API-009 | HAL lifecycle breadth | Every mutation endpoint has a registered relation, and resources expose selected HAL actions; generation is distributed across endpoint record factories | `../Event/src/Explore.API/Hateoas/ResourceAssemblerBase.cs`; `Hateoas/Policies/`; broad Event HATEOAS tests | Mandatory parity with adapted implementation | Startup relation validation proves mutation declarations, not that each resource state exposes exactly the authorized actions or that all links resolve | `API/Infrastructure/ControlPlaneMutationRelations.cs`; endpoint response factories; Blazor consumers | Keep registry; introduce reusable per-resource lifecycle link producers only where duplication exists; add detail/collection state matrices | For every resource lifecycle, tests assert required/forbidden links by state, owner, role/scope, support grant, and ambiguous provider state; all links resolve to named endpoints | P1 |
| API-010 | HAL authorization batching | Distributed factories can evaluate or construct links independently; no Event-style common batch evaluator was found | Event `ResourceAssemblerBase.cs` and `HateoasAuthorizationEvaluator.cs` | Reusable pattern | Large fleet collections can create repeated authorization work or inconsistent item actions | Fleet/evidence/customer/instance endpoint response assembly and authorizers | First measure repeated evaluations; if present, add one batch authorization path for collection items rather than a universal abstraction | Collection authorization count is bounded independently of item count where possible; denied links remain omitted; no local UI role inspection is introduced | P2 |
| API-011 | `Prefer: return=minimal` | No RFC 7240 Prefer handling was found | `../Event/src/Explore.API/Middleware/PreferHeaderMiddleware.cs`; assembler behavior | Optional adaptation | Full HAL authorization/link work is always performed, even for callers needing only data | API platform and selected high-volume read assemblers | Add only if generated clients or fleet workflows will use it; do not add as parity theater | Supported endpoints return the same data without `_links`/affordance evaluation when explicitly requested and emit correct `Preference-Applied`; default remains full HAL | P3 |
| API-012 | Strict unknown JSON members | Many inbound DTOs opt into `[JsonUnmappedMemberHandling(Disallow)]`, but global API JSON options do not reject unknown members and no inventory proves all request DTOs are strict | Event `Program.cs:202-224`; Event contract conventions | Mandatory contract consistency | Some endpoints may silently accept misspelled or obsolete properties while adjacent endpoints reject them | `API/Platform/ControlPlaneApiPlatformExtensions.cs`; request DTOs in endpoint files; generated schema | Prefer global `UnmappedMemberHandling.Disallow` after compatibility review, or architecture-test every inbound DTO for the attribute | Unknown members fail with stable validation/JSON RFC7807 on every write; generated clients and callbacks remain compatible; tests cover nested input | P1 |
| API-013 | Real endpoint problem contracts | Exception handlers are comprehensive, but most tests exercise selected onboarding/profile paths rather than every status family and authentication scheme | Event `ProblemDetailsContractTests.cs`; `ExceptionHandlingIntegrationTests.cs` | Mandatory parity | Middleware-produced 401/403/404/409/415/429/504/500 responses can diverge from handler-produced errors | `API/ProblemDetails/ControlPlaneExceptionHandlers.cs`; platform status-code pages; API integration tests | Add one matrix using representative endpoints for each middleware/exception status and each auth scheme | Content type is `application/problem+json`; type/code/title/status/trace/correlation are stable; secrets, provider bodies, tokens, and full callback URLs never appear | P1 |
| API-014 | Conditional reads and ETags | No ETag/`If-None-Match` implementation found | `../Event/src/Explore.API/Middleware/ETagMiddleware.cs`; Event ETag tests | Optional adaptation | Repeated stable fleet/config reads transfer full representations, but broad ETags could expose or incorrectly cache personalized HAL | Candidate immutable/versioned lookup, profile, deployment-revision, and evidence-manifest endpoints | Add endpoint-scoped ETags only after identifying stable, non-secret, correctly varied responses; prefer domain revision ETags where available | Conditional GET returns 304 only for the same representation and actor-independent visibility; no ETag on secrets, portal URLs, evidence streams, or rapidly mutable personalized HAL | P3 |
| API-015 | Output caching | No output cache implementation found | Event `CachingExtensions.cs` | Not automatically required | Adding parity caching to private mutable operator data can create authorization and staleness bugs larger than the performance benefit | Candidate read-only shared catalog/config endpoints only | Do nothing until measurement identifies a safe expensive read; then use endpoint-specific variation and invalidation | Cache varies on all authority/ownership/representation inputs, excludes sensitive/HAL-personalized data, and has invalidation tests | P3 |
| API-016 | Scope enforcement without global query filters | DbContext intentionally has no Event tenant filters; repositories and authorizers carry explicit partner/customer/instance scope | Event `ExploreDbContext.QueryFilters.cs` | Intentional adaptation | A single unscoped repository method can become a cross-owner leak because there is no final EF safety net | `Persistence/Repositories/ControlPlaneRepositories.cs`; `Application/Specifications/QuerySpecifications.cs`; authorizers | Add cross-owner repository/integration tests and architecture rules for scoped methods; consider explicit privileged fleet query types, not ambient tenant state | Every partner/customer-scoped read/write proves owner predicate; privileged fleet paths are named and authorized distinctly; no accidental unscoped reuse | P0 |
| API-017 | Background scope freshness | Workers create fresh DI scopes and durable records carry domain IDs; processor re-loads current state before effects | Event background-scope and persisted-tenant rules | Aligned with tests needed | Future workers could capture request actor state or process stale ownership/provider bindings | Callback/provisioning/cleanup workers and processors | Add architecture/integration checks that workers use fresh scopes, load persisted authority, and never trust request ambient context | Restart, lease-expiry, owner-change, revoked-binding, and shutdown-drain tests prove fail-closed behavior | P1 |
| API-018 | Ambiguous provider acceptance | Provisioning has durable attempts and retries; provider-specific ambiguous acceptance must be checked operation by operation | Event webhook/provider reconciliation conventions | Mandatory parity | Blind retry after timeout can create duplicate provider resources or callbacks | `ProvisioningOperationProcessor*.cs`; provider clients under `Infrastructure/Coolify`, `Infrastructure/EventManagement`, and `Infrastructure/Callbacks`; provider resource/binding repositories | Classify every remote mutation as safely idempotent, reconcile-before-retry, or terminal/manual-review; persist provider idempotency keys where supported | Failure-injection tests prove no blind duplicate mutation after ambiguous timeout; incidents expose safe recovery action | P0 |
| API-019 | Outbox claim throughput | Outbox and operation claims select then save with optimistic concurrency; races return no work | Event worker-poll indexes and durable processing | Aligned correctness, optimization ceiling | Under high worker concurrency, repeated claim races may reduce throughput, but no correctness defect is established | `OperationLeaseManager.cs`; outbox repository in `ControlPlaneRepositories.cs`; worker metrics | Do not rewrite now. Add claim-race metrics/load test; use atomic SQL/`SKIP LOCKED` only when contention is measured | Current concurrency tests show one owner; future optimization has equivalent ownership/fencing tests and measurable throughput gain | P3 |
| API-020 | Callback channel classification | Partner onboarding callbacks use direct HMAC-signed, SSRF-hardened, durable delivery | Event's product-domain Svix implementation is a different concern | Intentional decision required | Calling both systems “webhooks” can cause accidental duplication or removal of a valid partner automation protocol | Callback subscription/enqueuer/processor/sender; Section 11 evidence | Decide by protocol ownership: migrate product-domain customer event delivery to Svix only; retain direct callback only if it is a distinct negotiated partner automation contract | Architecture docs, code names, endpoint contracts, runbooks, and tests clearly separate Svix product events, inbound provider callbacks, and partner automation callbacks | P0 decision |
| API-021 | Generated contract breadth | Scripts reject stale and nondeterministic OpenAPI/clients; feature tests inspect selected routes | Event contract invariant suite | Mandatory parity | Deterministic generation can deterministically preserve a bad or incomplete contract | Existing generation/check scripts; OpenAPI schema; generated clients; API integration tests | Add invariant tests before generation and keep scripts unchanged except to invoke those tests if needed | Build fails for missing operation ID, wrong security, undocumented idempotency header, malformed HAL schema, integer enum, or secret-readable property | P0 |
| API-022 | Endpoint/repository file concentration | Several endpoint modules are 20-35 KB; `ControlPlaneRepositories.cs` is approximately 75 KB with many repository implementations | Event feature folders and per-repository implementations | Maintainability adaptation | Review scope and merge conflicts increase, but splitting without cohesive boundaries creates more boilerplate | Large endpoint modules and `Persistence/Repositories/ControlPlaneRepositories.cs` | Split only when touching a feature: one endpoint module per bounded resource/lifecycle and one repository file per cohesive aggregate family; preserve interfaces and DI | No behavior or generated-contract change; tests stay green; each split has a concrete ownership boundary and reduces concurrent-edit collision | P2 |

### 8.4 Exact implementation sequence for API alignment

#### Phase API-A: Make endpoint posture executable

Start in the tests, not by rewriting endpoint modules.

1. Create the proposed `tests/Event.ControlPlane.API.IntegrationTests/ControlPlaneEndpointContractTests.cs`.
2. Boot the current API through its real test host and enumerate `EndpointDataSource`.
3. For every route endpoint, record method, route, endpoint name, authorization metadata, rate policy, timeout policy, mutation relation, request/response metadata, and proposed ownership/idempotency metadata.
4. Exclude only framework endpoints such as OpenAPI/health using a small explicit allowlist.
5. Fail with a diagnostic listing every incomplete endpoint in one run.
6. Read the generated OpenAPI and correlate method/route to operation ID and security requirements.
7. Run `scripts/check-generated-contracts.sh` after the invariant suite.

Use Event's `ContractInvariantsTests.cs` and `EndpointClassificationArchitectureTests.cs` as implementation examples, but adapt the inspected metadata to minimal APIs. Do not add MVC attributes or controllers.

The first version does not need a universal metadata framework. Reuse ASP.NET Core metadata already attached by `.WithName`, `.RequireAuthorization`, `.RequireRateLimiting`, `.WithRequestTimeout`, `.Produces*`, and `.WithMutationRelation`. Add one compact metadata type only for facts ASP.NET Core does not already represent: actor kind, ownership scope, idempotency posture, and sensitive-response classification.

#### Phase API-B: Close the application-authorization opt-in gap

Add the proposed `tests/Event.ControlPlane.Architecture.Tests/AuthorizationCoverageArchitectureTests.cs`.

The test should:

- discover concrete MediatR request types;
- identify mutations and protected queries;
- require `IAuthorizedRequest` unless the request implements an explicit intentionally-unrestricted marker;
- resolve all closed `IRequestAuthorizer<TRequest>` registrations;
- require exactly one authorizer for every authorized request;
- fail if one authorizer accidentally claims both human and partner-machine authority for the same request without an explicit composite design;
- report request type, feature folder, and missing/duplicate authorizer registrations.

Then add table-driven integration matrices covering actor scheme, authority, ownership, and lifecycle. Follow the breadth of Event's `EndpointAuthorizationMatrixTests.cs`, but use Control Plane actors: unauthenticated, human operator roles, partner machine scopes, registration challenge, governed support grant, wrong partner, wrong customer, wrong managed instance, expired/revoked support grant, and allowed privileged fleet operator.

#### Phase API-C: Align rate limits and timeouts with workloads

Keep the catalog deliberately small.

Proposed rate partitions:

| Policy | Partition key | Intended operations |
|---|---|---|
| HumanRead | validated human subject | ordinary operator reads |
| HumanWrite | validated human subject | operator mutations |
| PartnerRead | validated partner ID plus client ID | partner-owned reads |
| PartnerWrite | validated partner ID plus client ID | idempotent partner mutations |
| RegistrationChallenge | challenge identity plus trusted network fallback | registration proof flow |
| EvidenceExport | validated actor plus export scope | bounded NDJSON export |
| ProviderControl | validated operator plus provider connection | reconciliation/discovery/control actions |

Authentication must run before policies that use trusted actor identity. Anonymous or failed authentication must fall back to a proxy-aware IP partition without accepting arbitrary headers as authority. Keep health/readiness behavior explicit and prevent probes from consuming ordinary actor quotas.

Proposed timeout tiers:

| Policy | Initial intent | Notes |
|---|---|---|
| Lookup | short | database-only bounded reads |
| Mutation | medium | durable acceptance; remote execution should normally be asynchronous |
| ProviderOperation | longer but bounded | provider discovery/reconciliation that cannot be queued |
| EvidenceExport | longest bounded streaming policy | cancellation must stop enumeration promptly |

Do not copy Event's exact durations. Derive values from current provider timeouts, ingress limits, worker drain timeout, and production SLOs.

#### Phase API-D: Inventory idempotency and ambiguous remote effects

For every POST/PUT/PATCH/DELETE endpoint, classify one of:

- not repeatable and rejected without a precondition;
- naturally idempotent by resource identity/revision;
- protected by `IdempotencyService`;
- durable asynchronous acceptance returning an operation resource;
- provider mutation with provider-supported idempotency key;
- provider mutation requiring reconciliation before retry;
- intentionally ephemeral and never replayed.

The classification belongs in endpoint metadata and tests. It does not require replacing feature-specific logic with middleware. A global middleware would be harmful if it replayed short-lived registration credentials, secret rotations, callback secrets, signed URLs, or mutable provider discovery results.

For remote mutations, inspect the clients under `src/Event.ControlPlane.Infrastructure/Coolify`, `src/Event.ControlPlane.Infrastructure/EventManagement`, and `src/Event.ControlPlane.Infrastructure/Callbacks`, plus each call site in `ProvisioningOperationProcessor*.cs`. Persist enough evidence to answer:

- Was the local operation durably accepted?
- Was a remote request attempted?
- Was a provider idempotency key used?
- Did the provider definitely reject, definitely accept, or leave acceptance ambiguous?
- What read/reconciliation can establish the result before another mutation?
- Which terminal state requires human intervention?

#### Phase API-E: Expand HAL from mutation registration to lifecycle proof

Do not replace `ControlPlaneMutationRelations`. It is a valuable startup invariant.

Add per-resource matrices for:

- partner;
- customer account;
- provisioning profile;
- onboarding order;
- deployment and deployment revision;
- managed instance;
- provider reconciliation state;
- provisioning operation;
- support grant;
- callback subscription/delivery;
- evidence export and incident resources.

Each matrix should enumerate domain state and actor posture, then assert the exact relation set. Test both positive and negative affordances. An absent relation is as important as a present relation. Resolve every `href` through the real route table so a renamed endpoint breaks the test.

Only extract a common assembler if repeated source shows genuine duplication. Event's detail/collection policy split and batched authorization are patterns to adopt; its dozens of public-product resource policies are not files to import wholesale.

#### Phase API-F: Complete strict contract behavior

Move unknown-member rejection from a feature-by-feature convention to a mechanically complete rule.

The smallest safe path is:

1. Inventory every request-body DTO and its strictness.
2. Run compatibility tests against checked-in generated clients and known partner payloads.
3. Set global `JsonSerializerOptions.UnmappedMemberHandling` to `Disallow` if no protocol requires extensible inputs.
4. If a protocol intentionally permits extension data, annotate that DTO explicitly and document the extension property.
5. Verify nested unknown members, integer enums, missing required members, malformed JSON, unsupported media type, and oversized bodies through real endpoints.

Use existing `ControlPlaneExceptionHandlers` for output. Do not create another response mapper unless a repeated unmapped result family actually exists.

### 8.5 Persistence and worker assessment

Control Plane's persistence/background implementation is materially closer to Event than the initial hypothesis suggested.

#### Transactions

`ControlPlaneUnitOfWork.ExecuteInTransactionAsync` uses EF's execution strategy, a real transaction, and one commit. The provisioning processor persists attempt state and performs provider I/O outside that transaction. This is the correct fundamental shape.

Required follow-up is test breadth, not new infrastructure:

- crash after durable attempt start but before remote request;
- timeout after remote acceptance but before local completion;
- crash after remote response but before local completion;
- lease expiry while a worker still runs;
- owner mismatch during completion;
- cancellation during shutdown drain;
- database concurrency race between workers;
- provider reconciliation discovering an already-created resource.

#### Outbox and callbacks

`MessagingConfigurations.cs` adds worker-poll and dedup indexes plus retry/claim check constraints. `ControlPlaneRepositories.cs` recovers expired processing claims and uses concurrency handling to select one owner. `ClientOnboardingCallbackHostedService` creates a fresh scope for every bounded batch and reports worker readiness. The delivery processor keeps transport outside transactions and records retry/dead-letter outcomes.

These are strong controls. Remaining questions belong in Section 11:

- whether direct partner callback delivery is still a supported protocol;
- whether product-domain customer webhooks exist elsewhere and must consolidate on Svix;
- how an operator replays or resolves a dead-lettered callback;
- whether callback destination updates revoke or invalidate already-enqueued deliveries;
- whether secret rotation has a defined overlap window;
- whether outbound DNS/IP revalidation is performed on every connection attempt.

#### Explicit ownership instead of Event tenant filters

The absence of Event's global tenant filters is not automatically a defect. Control Plane is a privileged fleet service with cross-customer workflows, so ambient tenant filtering could obscure intended fleet operations. The equivalent safety contract is explicit ownership:

- partner-facing repositories always require partner/customer scope;
- human fleet queries are separate and visibly privileged;
- authorizers compare persisted resource ownership, not caller-supplied IDs alone;
- background work reloads persisted partner/customer/instance bindings;
- support grants narrow access and expire/revoke independently;
- cross-owner integration tests cover every aggregate family.

### 8.6 Security-specific alignment decisions

Control Plane must preserve the following private-service improvements rather than downgrade to Event's broader public deployment flexibility:

- Exact disjoint human, partner-machine, and registration-challenge schemes.
- Exact issuer, audience, authorized-party, scope, and UUIDv7 partner-binding validation.
- Fail-closed selection when zero or multiple request authorizers match.
- Protected opaque server-side BFF tickets rather than browser-held access/refresh tokens.
- First-class governed support grants with audit evidence.
- Bounded and redacted provider failures.
- SSRF-resistant outbound callback and provider clients.
- No public Event dependency on private Control Plane code.

The alignment work should add proof around these controls, not substitute Cerbos, a generic authorization provider, or Event's public self-hosted fallback modes.

### 8.7 API changes explicitly not recommended

- Do not rewrite minimal APIs as MVC controllers.
- Do not add a generic repository or generic endpoint framework.
- Do not replace feature-specific idempotency with replay middleware until every ephemeral/remote-effect case is proven safe.
- Do not add output caching globally.
- Do not add ETags to evidence streams, secret-bearing responses, short-lived URLs, or personalized HAL by default.
- Do not import Event's Local/Composite webhook providers, local queue processor, or provider-selection modes.
- Do not replace direct partner callbacks with Svix until Section 11 proves they are the same product-domain contract.
- Do not replace optimistic-concurrency claims with custom SQL before contention is measured.
- Do not split files solely to meet a line-count target.
- Do not manually edit `ControlPlaneApiClient.g.cs`, `CoolifyApiClient.g.cs`, or checked-in OpenAPI output.
- Do not edit applied migrations to retrofit conventions; add forward migrations only when schema changes are approved.

### 8.8 Goalpost acceptance criteria

The API alignment phase is complete when:

- one endpoint inventory covers every API route and produces actionable failures;
- operation IDs are present, semantic, unique, and generation-stable;
- every sensitive request has exactly one application authorizer;
- broad actor/resource ownership matrices pass;
- rate limits partition on trusted actor identity where appropriate;
- timeout classes match workload behavior;
- every mutation has explicit idempotency/revision/remote-effect posture;
- HAL lifecycle matrices prove both presence and absence of actions;
- every HAL link resolves to a real named endpoint;
- strict JSON behavior is complete and tested;
- all common error families are stable, redacted RFC 7807 responses;
- remote mutations have persisted acceptance evidence and no blind ambiguous retry;
- background workers prove fresh scopes, ownership, leases, cancellation, retry, and terminal evidence;
- generated contracts remain fresh and deterministic;
- no Event Local/Composite webhook implementation appears in Control Plane;
- no public Event project is changed or made dependent on private code.

## 9. Event Blazor Reference Baseline

> Goalpost 3: verified from the current Event documentation, host, client, former embedded Control Plane pages, shared components, CSS, and tests.

### 9.1 Baseline conclusion

Event's useful Blazor reference is not a palette, a public-site shell, or a set of isolated MudBlazor examples. It is an end-to-end UI contract:

1. the browser authenticates with an opaque, HttpOnly BFF session and never owns an API bearer token;
2. the server host forwards authority through narrowly scoped proxy handlers and enforces antiforgery on mutations;
3. the generated API client is transport infrastructure behind typed UI services and adapters;
4. API-provided HAL relations are the sole authority for whether an action exists;
5. action links are checked against the intended resource before a mutation is sent;
6. pages model loading, unavailable, empty, content, busy, success, and failure as explicit states;
7. stale asynchronous responses and stale confirmations are rejected rather than allowed to overwrite current state;
8. shared MudBlazor wrappers, dialog presets, design tokens, and CSS isolation keep behavior and appearance consistent;
9. semantic landmarks, focus movement, live announcements, directionality, and reduced-motion support are part of the component contract; and
10. bUnit, integration, architecture, and source-governance tests make important parts of that contract executable.

Control Plane should substantially adapt this implementation discipline. It should not clone Event's public-facing navigation, consumer-event pages, localization breadth, palette, or visual density. The target remains the quiet, restrained fleet console specified by Control Plane `DESIGN.md`.

### 9.2 Canonical Event source map

The following sources are the primary copy/adapt references for the private Blazor comparison. Paths are relative to the Event repository unless stated otherwise.

| Concern | Event source | What Control Plane should learn from it |
|---|---|---|
| Blazor/BFF architecture | `../Event/docs/BLAZOR.md` | Security boundary, render modes, service boundary, generated clients, HAL authority, antiforgery, and test expectations. |
| Layer ownership | `docs/ARCHITECTURE.md` | Blazor does not reference backend projects and consumes generated `IEventApiClient` through UI services. |
| Design system | `../Event/docs/DESIGN_SYSTEM.md` | CSS layer ordering, three-tier tokens, wrapper components, MudBlazor override governance, 4px spacing, and dialog presets. |
| Accessibility | `../Event/docs/ACCESSIBILITY.md` | WCAG 2.2 AA target, semantic shell, focus/live-region services, directionality, motion, contrast, and test conventions. |
| Server/BFF composition | `src/Explore.Blazor/Program.cs` | OIDC/cookie session, YARP, antiforgery, trusted-header transforms, security middleware, render modes, and endpoint ordering. |
| Root document and render policy | `src/Explore.Blazor/Components/App.razor` | Nonce-based CSP, language/direction, global providers/error boundary, dedicated admin-host routing, and server/WASM mode separation. |
| Client composition | `src/Explore.Blazor.Client/Program.cs` | Same-origin cookie clients, antiforgery and unauthorized handlers, generated-client registration, and UI service composition. |
| Main application shell | `src/Explore.Blazor.Client/Layout/MainLayout.razor` and `.razor.cs` | Skip link, landmarks, live regions, focus-on-navigation, Mud providers, and shell state. |
| Focus management | `src/Explore.Blazor.Client/Services/Accessibility/AccessibilityFocusService.cs` | Navigation focus, save/restore around dialogs, preferred-motion query, lazy JS loading, and safe disconnect handling. |
| Announcements | `src/Explore.Blazor.Client/Services/Accessibility/AccessibilityAnnouncerService.cs` | Polite/assertive announcements that fail safely without breaking the workflow. |
| HAL helpers | `src/Explore.Blazor.Client/Contracts/ControlPlane/ControlPlaneHal.cs` | Relation-presence checks and resource-target validation before mutations. |
| HAL relation catalog | `src/Explore.Blazor.Client/Contracts/ControlPlane/ControlPlaneLinkRelations.cs` | Stable relation constants shared by pages and tests. |
| UI transport adapter | `src/Explore.Blazor.Client/Services/ControlPlane/ControlPlaneApiAdapter.cs` | Generated client behind typed services, request mapping, HAL preservation, cancellation, and transport-error propagation. |
| Route catalog | `src/Explore.Blazor.Client/Routing/ControlPlane/ControlPlaneRouteCatalog.cs` | Central top-level, detail, and tenant route descriptors without duplicate route strings. |
| Page header primitive | `src/Explore.Blazor.Client/Components/ControlPlane/ControlPlanePageHeader.razor` and `.razor.css` | Semantic header, one `h1`, metadata/actions, tokenized fluid type, logical properties, and container-query collapse. |
| Panel primitive | `src/Explore.Blazor.Client/Components/ControlPlane/ControlPlanePanel.razor` and `.razor.css` | Semantic labelled section, stable heading ID, compact mode, responsive actions, and tokenized surface. |
| Action primitive | `src/Explore.Blazor.Client/Components/ControlPlane/ControlPlaneActionButton.razor` and `.razor.css` | Transparent MudButton wrapper, consistent intent states, accessible name, target size, and scoped third-party styling. |
| General wrappers | `src/Explore.Blazor.Client/Components/Common/AppButton*`, `AppCard*`, `AppTextField*`, `AppIconButton*`, `AppDialogShell*` | Small, reusable behavioral wrappers rather than page-local MudBlazor parameter repetition. |
| Dialog presets | `src/Explore.Blazor.Client/Services/DialogOptionsFactory.cs` | Central Small, Medium, Confirmation, LoginPrompt, and Editor options. |
| CSS layers/tokens | `src/Explore.Blazor/wwwroot/css/layers.css`, `tokens.css`, `reset.css`, `base.css`, `mudblazor-overrides.css`, `components.css`, `utilities.css` | Predictable cascade, token ownership, approved override location, and accessibility utilities. |
| Lifecycle page | `src/Explore.Blazor.Client/Pages/Admin/Instance/ControlPlane/ControlPlaneOperationsPage.razor` | Server-allowed target plus HAL relation, explicit states, typed confirmation, busy handling, safe errors, and reload after mutation. |
| High-risk configuration page | `src/Explore.Blazor.Client/Pages/Admin/Instance/InstanceTenantConfiguration.razor` | Per-resource links, sensitive-value suppression, stale-load fencing, focus/announcement behavior, and stale-confirmation revalidation. |
| Shell tests | `tests/Explore.Blazor.Client.Tests/Layout/MainLayoutTests.cs` | Skip link, landmarks, live regions, and navigation focus. |
| High-risk page tests | `../Event/tests/Explore.Blazor.Client.Tests/Pages/Admin/InstanceTenantConfigurationTests.cs` | Positive and negative affordance tests, secret masking, stale/resource safety, focus, announcements, and failures. |
| Control Plane overview tests | `../Event/tests/Explore.Blazor.Client.Tests/Pages/Admin/ControlPlaneOverviewPageTests.cs` | Fail-closed errors, relation-gated navigation, unavailable states, warnings, and remediation. |
| Adapter tests | `tests/Explore.Blazor.Client.Tests/Services/ControlPlane/ControlPlaneApiAdapterTests.cs` | Generated HAL preservation, request mapping, cancellation, transport failures, and DI registration. |
| Route tests | `tests/Explore.Blazor.Client.Tests/Routing/ControlPlaneRouteCatalogTests.cs` | Main-navigation and parameterized-route separation. |
| Client antiforgery guard | `tests/Explore.Blazor.Client.Tests/ProgramApiClientAntiforgeryRegistrationTests.cs` | Generated API client cannot silently lose the antiforgery handler. |
| Accessibility conventions | `../Event/tests/Event.Architecture.Tests/AccessibilityConventionTests.cs` | Executable page/shell rules, with known advisory-only CSS checks. |
| Shared accessibility tests | `tests/Explore.Blazor.Client.Tests/Accessibility/SharedComponentAccessibilityTests.cs` | Status/alert/alternative-text/encoding behavior, with one documented skipped MudBlazor interaction case. |

This source map is guidance, not a dependency plan. Private Control Plane may adapt public Event code under its provenance rules, but public Event must never reference private Control Plane.

### 9.3 BFF is the browser security boundary

`src/Explore.Blazor/Program.cs` and `docs/BLAZOR.md` establish a real Backend for Frontend rather than a UI that happens to be server-hosted.

The host:

- keeps OIDC access and refresh tokens in server-held authentication state;
- exposes an opaque HttpOnly cookie to the browser;
- proxies API traffic through YARP or server handlers;
- removes caller-supplied trusted headers before adding authoritative values;
- issues and validates antiforgery tokens for state-changing routes;
- forwards the current server-held bearer token rather than accepting one from JavaScript;
- keeps setup, tenant, support-session, and storage-upload authority in dedicated handlers;
- applies host classification and optional network allowlisting to dedicated admin surfaces;
- avoids pooled `CookieContainer` state that could leak cookies between requests; and
- serializes only display-safe authentication state to interactive components.

The root application and client bootstrap reinforce the boundary. `Components/App.razor` selects render policy at the server host. `Explore.Blazor.Client/Program.cs` registers same-origin clients with browser credentials, antiforgery, and unauthorized-response handling. The generated `IEventApiClient` calls the BFF; it does not receive a bearer token.

#### Control Plane adaptation rule

Private Control Plane already uses an Interactive Server BFF and protected opaque tickets. Section 10 must therefore compare exact behavior, not demand Event's YARP topology by name. The required outcomes are:

1. no access or refresh token is accessible to browser code or storage;
2. caller-supplied authority headers are stripped;
3. state-changing browser requests require antiforgery protection;
4. ticket refresh and rotation fail closed;
5. generated-client calls preserve the BFF boundary;
6. logout and refresh do not leak or replay authority;
7. reconnection does not replay mutations; and
8. every security-critical handler has an integration test proving both forwarding and stripping behavior.

Event's public-site tenant routing, setup flow, broad localization, support-session UI, and dynamic render-policy breadth are not automatically Control Plane requirements.

### 9.4 Render-mode separation and `HttpContext` discipline

Event deliberately separates server-host decisions from portable client components:

- `Components/App.razor` may inspect `HttpContext` because it runs at the server root and chooses host/render policy.
- Dedicated control-plane admin routes use Interactive Server mode.
- General product routes can use the configured server/WASM policy.
- Shared pages, components, and services do not assume an active HTTP request.
- Auth state required by components is serialized through a constrained provider rather than read directly from `HttpContext`.

Control Plane should preserve its simpler Interactive Server choice unless a measured deployment requirement demands another mode. It should copy the boundary, not Event's render-mode complexity. A component architecture test should reject `HttpContext`, server-only authentication handlers, backend project references, or direct database access from reusable Razor components.

### 9.5 Generated client behind UI services

Event's generated API client is intentionally not a page programming model.

`ControlPlaneApiAdapter.cs` demonstrates the expected layering:

```text
Razor page/component
    -> narrow UI service interface
    -> ControlPlaneApiAdapter
    -> generated IEventApiClient
    -> same-origin BFF
    -> Event API
```

The adapter:

- builds generated request DTOs;
- preserves generated HAL resources rather than flattening links away;
- passes cancellation tokens;
- exposes feature-oriented methods instead of one giant generic gateway;
- lets generated transport exceptions cross a single boundary where UI-safe handling can occur; and
- is tested for mapping, cancellation, link preservation, and DI registration.

#### Control Plane adaptation rule

Pages in `src/Event.ControlPlane.Blazor` should consume feature-oriented services, not `ControlPlaneApiClient.g.cs` directly. Do not create one speculative repository-like frontend abstraction over every endpoint. Prefer one adapter per coherent operator workflow or existing generated-client group. The generated client remains replaceable output and must never be hand edited.

### 9.6 HAL is action authority, not decoration

Event's former embedded Control Plane UI contains at least 34 direct uses of `ControlPlaneHal.HasLink` or `HasLinkForResource`. The practical rule is stronger than “hide a button if a link is absent.”

For a mutation to be offered and executed:

1. the latest server representation must contain the exact relation;
2. the relation must have a nonblank target;
3. resource-specific actions must target the expected resource identifier;
4. any server lifecycle projection, such as an `Allowed` transition, must also permit the action;
5. the confirmation must still describe the current resource and transition;
6. the action must be revalidated immediately before dispatch if page state could have changed; and
7. failure or partial loading must remove the action, not preserve a stale optimistic affordance.

`ControlPlaneLinkRelations.cs` prevents relation-string drift. `ControlPlaneHal.HasLinkForResource` prevents a stale link from one assignment or tenant from being reused against another. This is especially important for operator consoles where tabs, route parameters, and asynchronous reloads can change while a dialog is open.

#### Copy/adapt instruction

Control Plane should have one relation catalog and one tested HAL helper layer. Adapt `HasLinkForResource` semantics for every resource-targeted mutation. Do not duplicate `if (_links.ContainsKey(...))` and URI parsing across pages. The helper should remain small: relation presence, URI validity, expected-resource matching, and no local role interpretation.

### 9.7 Lifecycle pages model explicit states

`ControlPlaneOperationsPage.razor` and `InstanceTenantConfiguration.razor` are the strongest page-level references because they model operator risk rather than merely render fields.

Expected page states are explicit:

- initial loading;
- loaded content;
- loaded but empty;
- unavailable or unauthorized representation;
- recoverable safe error;
- action confirmation;
- action in progress;
- successful mutation followed by authoritative reload; and
- failed mutation without falsely updating local state.

Event does not treat an exception string as UI copy. Raw generated-client/provider errors are logged safely and replaced with bounded operator-facing messages. `ControlPlaneOverviewPageTests.cs` explicitly proves generated-client error text is not exposed.

Lifecycle actions require both data and authority. For example, deployment-mode transitions require the server-projected target to be `Allowed` and the matching HAL relation. Typed confirmation and reason input are used where consequence warrants them. Busy state disables repeat submission. Success reloads the server representation rather than assuming the requested transition completed exactly as expected.

#### Control Plane adaptation rule

Each private operator page should have a small, explicit state model. It need not introduce a state-management framework. A few fields or one discriminated page-state type are sufficient. What matters is that unavailable and empty are not conflated, stale actions disappear, success reloads authority, and failure never manufactures local truth.

### 9.8 Stale asynchronous work is rejected

`InstanceTenantConfiguration.razor` demonstrates several defenses that should be copied into any Control Plane page whose route/resource can change while work is in flight:

- a load generation is captured and compared before committing results;
- the requested tenant/resource identifier is compared with the current one;
- the server-returned resource identity must match the request;
- cancelled work does not overwrite newer state;
- old confirmation state is revalidated before mutation;
- per-resource HAL targets are checked at dispatch time; and
- component disposal cancels outstanding work.

This is preferable to broad optimistic UI in a fleet console. The operator needs authoritative state more than a momentarily faster transition illusion.

#### Minimum tests

For every route-parameterized operator page with asynchronous loading, add tests for:

1. response A arriving after navigation to resource B;
2. a server response carrying the wrong resource identifier;
3. cancellation during load;
4. disposal during load;
5. a confirmation opened for A and submitted after state changed to B; and
6. a HAL relation removed between initial rendering and confirmation.

### 9.9 MudBlazor wrappers are behavioral primitives

Event's wrappers are deliberately small. They reduce repeated MudBlazor parameter/style decisions without hiding the underlying control model.

#### `ControlPlaneActionButton`

The wrapper centralizes:

- variant, color, size, disabled, busy, icon, and accessible-label behavior;
- warning and destructive intent classes;
- minimum target sizing;
- restrained transition behavior;
- normal-state shadow avoidance; and
- scoped styling of the direct MudButton child.

Its CSS uses `display: contents` so the wrapper does not alter layout, then a scoped wrapper plus `::deep` for the direct third-party internals. This is the correct exception for CSS isolation, not permission for page-level global `.mud-*` overrides.

#### `ControlPlanePageHeader`

The header owns page-title semantics and layout:

- semantic `<header>`;
- one `h1`;
- optional eyebrow, description, metadata, and actions;
- fluid tokenized typography;
- logical inline/block properties;
- action wrapping; and
- container-query collapse for narrow embedding contexts.

#### `ControlPlanePanel`

The panel owns section semantics:

- semantic `<section>`;
- stable `aria-labelledby` connection to its heading;
- optional description, metadata, and actions;
- compact mode;
- tokenized surface, border, and spacing; and
- responsive action stacking.

#### General wrappers and dialogs

`AppButton`, `AppCard`, `AppTextField<T>`, `AppIconButton`, and `AppDialogShell` provide equivalent general-purpose consistency. `DialogOptionsFactory` prevents each page from inventing width, close, escape, full-width, and backdrop behavior. Control Plane should adapt only wrappers it repeatedly needs. Do not port the entire public component library speculatively.

### 9.10 CSS architecture and visual adaptation

Event's CSS architecture is a reusable governance pattern:

```css
@layer reset, base, tokens, mudblazor-overrides, components, utilities;
```

The layer contract is:

| Layer | Responsibility |
|---|---|
| `reset` | Browser normalization and low-level reset. |
| `base` | Root typography, body, links, and document behavior. |
| `tokens` | Primitive, semantic, and component design tokens. |
| `mudblazor-overrides` | The only approved global `.mud-*` exceptions, each justified. |
| `components` | Shared non-isolated component classes. |
| `utilities` | Intentionally high-priority helpers, including accessibility utilities. |

Blazor CSS isolation remains unlayered so component-owned rules can win intentionally. Wrapper components use colocated `.razor.css`, BEM-like class names, logical properties, and scoped `::deep` only after a local wrapper. `!important` and bare page-local MudBlazor overrides are not the default escape hatch.

Event uses a three-tier token model:

1. primitives for raw scales;
2. semantic tokens for meaning such as surface, text, border, focus, warning, and danger; and
3. component tokens for narrowly scoped defaults.

Spacing follows a 4px grid and typography uses bounded fluid scaling. Accessibility states include visible focus, reduced motion, high contrast, forced colors, and minimum target sizes.

#### Preserve Control Plane identity

Control Plane already specifies a neutral/dark-mineral fleet-console language, restrained green command accents, Inter, a 4px grid, a 72rem content maximum, a 15.5rem navigation rail, and responsive shell collapse below 780px. Section 10 must compare implementation against that contract.

The adaptation rule is:

- copy Event's cascade architecture, token tiers, wrapper anatomy, state coverage, semantic markup, and responsive techniques;
- translate values and visual decisions into Control Plane's existing tokens;
- do not copy Event's public palette, consumer marketing chrome, footer, decorative imagery, elevation habits, or public navigation density; and
- update `DESIGN.md` first if an adapted primitive introduces a genuinely new token, state, or motion rule.

### 9.11 Responsive behavior belongs to components

Event's control-plane primitives use container queries because panels and headers can appear inside different shell widths. Page-level shell changes still use viewport rules.

This split is appropriate for private Control Plane:

- viewport queries control rail collapse, global shell, and page gutters;
- container queries control panel action stacking, header metadata/actions, record rows, and form groups;
- tables must have an explicit small-width strategy rather than horizontal overflow by accident;
- technical identifiers may use deliberate direction/isolation without forcing the full page to LTR; and
- loading, empty, error, and action states must remain readable at 375, 768, and 1280px.

Control Plane should reuse Event's method, not its exact breakpoints, where `DESIGN.md` already sets the shell breakpoint.

### 9.12 Route catalogs and navigation

`ControlPlaneRouteCatalog.cs` separates:

- top-level routes suitable for main navigation;
- parameterized detail routes;
- tenant/resource-specific routes; and
- route construction from templates.

`ControlPlaneRouteCatalogTests.cs` proves detail templates do not accidentally appear in primary navigation. This prevents string drift and broken deep links without requiring an elaborate routing framework.

Private Control Plane should adapt this if route strings or navigation descriptors are currently duplicated. Keep it data-oriented and small. Do not create a generic route DSL.

### 9.13 Accessibility is a runtime workflow concern

Event's accessibility contract extends beyond adding ARIA attributes.

#### Shell contract

`MainLayout` provides:

- a skip link as the first meaningful interactive element;
- semantic `header`, `nav`, `main`, and `footer` landmarks;
- a stable focusable `main#main-content`;
- permanent polite and assertive live regions;
- focus transfer on navigation; and
- direction-aware rendering.

Each routable page is expected to provide a `PageTitle`, exactly one `h1`, and sequential headings.

#### Workflow contract

`AccessibilityFocusService` saves focus before a dialog or destructive workflow and restores it afterward. It also focuses the main content after navigation and exposes preferred-motion state. `AccessibilityAnnouncerService` provides polite success/status and assertive error announcements without allowing JS failures to break the operator workflow.

`InstanceTenantConfiguration.razor` proves the combined pattern:

- focus is saved/restored around confirmation;
- success is announced politely;
- errors are announced assertively;
- status and alert regions remain in the DOM contract;
- sensitive values are masked and their actions suppressed; and
- mixed-direction technical values use explicit direction handling.

#### Control Plane adaptation rule

Accessibility services should be infrastructure used by high-impact workflows, not optional helpers that each page remembers independently. Page primitives should make the correct heading and labelling structure the easiest path. Every icon-only control needs an accessible name. Status cannot rely on color alone. Focus styling, reduced motion, forced colors, and high contrast must be verified against the Control Plane token set.

### 9.14 Test layers and honest limitations

Event's Blazor tests are broader than a page snapshot suite:

| Test layer | Event proof | Value |
|---|---|---|
| Component/page bUnit | `tests/Explore.Blazor.Client.Tests/**` | Rendering states, relation-gated actions, masking, confirmations, focus calls, announcements, safe errors, and request mapping. |
| Service/adapter unit | `ControlPlaneApiAdapterTests.cs` | Generated contract preservation, cancellation, typed mapping, and transport failure behavior. |
| Route catalog | `ControlPlaneRouteCatalogTests.cs` | Navigation/detail route separation and stable construction. |
| Client composition source guard | `ProgramApiClientAntiforgeryRegistrationTests.cs` | Generated client cannot silently bypass mutation antiforgery. |
| BFF integration | `tests/Explore.Blazor.IntegrationTests/**` | Endpoint, handler, middleware, and BFF service behavior. |
| Architecture convention | `AccessibilityConventionTests.cs` and Blazor architecture tests | Layer boundaries, routable-page headings, shell landmarks, and live regions. |

The reference has known limits and they must remain visible in this report:

- physical-direction CSS checks in `AccessibilityConventionTests` are advisory and explicitly do not fail the build;
- one retry-button accessibility test in `SharedComponentAccessibilityTests` is skipped because of a MudBlazor v9/EventCallback interaction;
- browser-driven axe/Playwright accessibility testing is documented as future work rather than current enforcement;
- not every Event control-plane page uses the announcement service uniformly; and
- broad visual regression and responsive screenshot coverage are not proven by the inspected suite.

Therefore Section 10 should recommend Event's strongest test patterns and close these known gaps. It should not present Event as a perfect endpoint.

### 9.15 Patterns to adapt substantially

Private Control Plane should copy or closely adapt the following, subject to provenance and current-code comparison:

1. BFF-only token ownership and antiforgery enforcement.
2. Generated client behind feature-oriented UI adapters.
3. Stable HAL relation constants.
4. Resource-target-aware HAL mutation checks.
5. Fail-closed action rendering.
6. Explicit loading/unavailable/empty/content/busy/success/failure states.
7. Authoritative reload after mutation.
8. Stale-load generation/resource checks and cancellation.
9. Stale-confirmation revalidation.
10. Semantic page header, panel, and action primitives.
11. `display: contents` wrapper anatomy and scoped `::deep` for direct MudBlazor internals.
12. Central dialog presets.
13. CSS layer and three-tier token governance.
14. Container-query component responsiveness.
15. Skip link, landmarks, focus-on-navigation, and permanent live regions.
16. Focus save/restore and polite/assertive announcement services.
17. Secret masking with action suppression.
18. Logical properties and mixed-direction handling.
19. Route catalog tests.
20. Positive and negative HAL affordance tests.
21. Adapter mapping/cancellation/error tests.
22. BFF middleware and header-stripping integration tests.

### 9.16 Patterns not to copy mechanically

Do not copy these Event concerns unless a separate Control Plane requirement proves they are needed:

- InteractiveAuto/WASM complexity when Interactive Server satisfies the private console;
- public event-discovery pages and consumer navigation;
- Event's public palette, imagery, footer, hero, cards, or marketing density;
- broad public localization and tenant-host routing;
- setup-secret UI intended for public self-hosting;
- public support-session presentation details where private support grants already provide stronger governance;
- every common wrapper regardless of actual reuse;
- public service-worker/offline behavior;
- optimistic mutation state that would weaken operator truth;
- role/claim checks as a substitute for HAL;
- direct generated-client calls from pages;
- global `.mud-*` overrides outside the approved layer;
- page-local `DialogOptions` repetition;
- Local/Composite webhook UI or provider selectors; or
- browser storage of credentials, tickets, bearer tokens, secrets, or sensitive provider responses.

### 9.17 Section 10 comparison checklist

The private Control Plane Blazor audit must answer each of these with current source and tests:

- Does the browser ever receive or persist access/refresh tokens?
- Are opaque tickets protected, rotated, expired, and failed closed?
- Are all browser mutations antiforgery-protected?
- Are trusted authority headers stripped and replaced server-side?
- Can reconnection or retry replay a mutation?
- Do components avoid `HttpContext` and backend project dependencies?
- Do pages call generated clients directly or through feature services?
- Are generated HAL links preserved through the service boundary?
- Is every action gated by an exact server relation?
- Are resource-targeted links checked against the intended UUID?
- Are local roles/claims ever used to manufacture an action?
- Are loading, unavailable, empty, content, busy, success, and failure distinct?
- Are raw transport/provider exceptions hidden from operator-visible content?
- Do successful mutations reload authoritative state?
- Are route changes, cancellation, disposal, and stale responses fenced?
- Are confirmations revalidated before dispatch?
- Are destructive/high-impact actions typed or otherwise consequence-aware?
- Are sensitive values masked and their actions suppressed?
- Are page headers, panels, actions, forms, status records, and dialogs shared primitives?
- Do wrappers use Control Plane tokens and scoped isolation rather than page-local Mud overrides?
- Does CSS follow an explicit cascade/layer policy?
- Do tokens implement the existing `DESIGN.md` visual contract?
- Are shell and component responsiveness tested at 375, 768, and 1280px?
- Is there one `h1`, a `PageTitle`, landmarks, skip link, focus-on-navigation, and live regions?
- Do high-impact workflows save/restore focus and announce results?
- Do icon buttons, validation, statuses, and tables remain accessible without color or pointer input?
- Are logical properties, RTL/mixed-direction values, reduced motion, high contrast, and forced colors supported?
- Do bUnit tests prove action presence and absence for lifecycle states?
- Do adapter tests prove mapping, cancellation, HAL preservation, and safe failures?
- Do BFF integration tests prove token/header/antiforgery behavior?
- Do browser tests cover keyboard workflows, responsive layouts, axe violations, and visual regressions?
- Does the implementation preserve Control Plane's fleet-console identity rather than clone Event's public site?

## 10. Control Plane Blazor Non-Alignment Matrix

> Goalpost 4: current private host, RCL, generated-client adapter, all six routed pages, shared primitives, CSS, and test projects were compared with the verified Event baseline.

### 10.1 Executive assessment

The private Control Plane Blazor implementation is substantially more mature than a first-pass admin console. It already has the highest-value architectural pieces from Event:

- a confidential Interactive Server host that keeps OIDC access and refresh tokens out of the browser;
- protected, persistent, opaque server tickets with serialized refresh leases and compare-and-swap rotation;
- a server-side bearer-token handler that removes caller-provided authorization before forwarding;
- antiforgery-protected POST logout;
- generated private API clients behind narrow feature-service contracts;
- a centralized route catalog;
- centralized HAL relation constants;
- HAL-gated mutation buttons and dispatch-time relation rechecks;
- a reconnect experience that explicitly forbids automatic mutation replay;
- shared page-header, panel, action-button, and typed-confirmation primitives;
- a coherent tokenized fleet-console design matching `DESIGN.md`;
- responsive shell and component layouts;
- route focus, skip navigation, status/error semantics, and reduced-motion support; and
- executable host-security, route-catalog, page-rendering, transport, and representative HAL tests.

The correct conclusion is therefore **not** “replace the private UI with Event's Blazor application.” The correct conclusion is:

1. Preserve the private BFF/session design because it is already purpose-built and stronger than a copied public-host abstraction.
2. Preserve the private fleet-console visual identity and existing shared primitives.
3. Copy or adapt Event's missing enforcement patterns, especially resource-target HAL validation, complete lifecycle matrices, consistent asynchronous state fencing, accessibility conventions, and generated-adapter mapping tests.
4. Expand the private surface from six strong operational routes only when the API exposes a real operator workflow; do not import Event pages merely to increase page count.
5. Treat browser-level accessibility and responsive visual verification as a release requirement rather than inferred quality.

### 10.2 Current private source map

| Concern | Current Control Plane source | Assessment |
|---|---|---|
| Host composition | `src/Event.ControlPlane.Blazor/Program.cs` | Strong Interactive Server composition, private OIDC, protected tickets, MudBlazor, RCL services, generated API client, health, security headers, and authorized root mapping. |
| Root document and reconnect | `src/Event.ControlPlane.Blazor/Components/App.razor` | Strong private root and mutation-safe reconnect guidance; no automatic command replay. |
| Operational shell | `src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor` | Strong semantic shell, skip link, navigation, main target, sign-out form, and Mud theme. Theme values duplicate CSS tokens. |
| Authentication endpoints | `src/Event.ControlPlane.Blazor/Endpoints/ControlPlaneAuthEndpointExtensions.cs` | Strong POST-only authorized antiforgery logout and explicit forbidden route. |
| Server token forwarding | `src/Event.ControlPlane.Blazor/Services/UserAccessTokenHandler.cs` | Strong removal of inbound authorization and server-only token injection. |
| Session refresh | `src/Event.ControlPlane.Blazor/Authentication/OidcSessionTokenService.cs` | Strong bounded refresh lease, reload-after-lock, invalid-session cleanup, refresh, and compare-and-swap ticket rotation. |
| Protected session store | `src/Event.ControlPlane.Blazor/Authentication/ProtectedTicketStore.cs` | Strong protected persistent tickets, restricted file modes, UUIDv7 sessions, lease ownership, and versioned replacement. |
| Generated-client adapter | `src/Event.ControlPlane.Blazor/Services/FleetControlPlaneApiAdapter.cs` | Correct boundary but very broad. Mapping tests do not cover every feature or HAL relation. |
| Feature contracts | `src/Event.ControlPlane.Client/Services/` | Good narrow page-facing service interfaces; preserve this boundary. |
| HAL helper | `src/Event.ControlPlane.Client/Contracts/ControlPlaneHal.cs` | Correct relation-presence authority but lacks href, method, and intended-resource validation. |
| HAL relation catalog | `src/Event.ControlPlane.Client/Contracts/ControlPlaneLinkRelations.cs` | Good single vocabulary shared by all pages. |
| Route catalog | `src/Event.ControlPlane.Client/Routing/ControlPlaneRouteCatalog.cs` | Good explicit catalog for all six routes and five navigation destinations. |
| Shared primitives | `src/Event.ControlPlane.Client/Components/Common/` | Strong `ControlPlanePageHeader`, `ControlPlanePanel`, `ControlPlaneActionButton`, typed confirmation, and one bounded confirmation preset. |
| Pages | `src/Event.ControlPlane.Client/Pages/` | Six real routes: overview, fleet, customers, customer detail, connections, deployments. HAL/state rigor is highest in Overview and Connections and lighter elsewhere. |
| Design contract | `DESIGN.md` | Clear canonical atmosphere, palette, typography, spacing, primitive anatomy, motion, accessibility, and known verification debt. |
| Global CSS | `src/Event.ControlPlane.Blazor/wwwroot/css/control-plane.css` | Coherent `--cp-*` token and shell system with Event semantic aliases, 4px grid, responsive shell, focus, targets, and reduced motion. |
| Isolated CSS | `src/Event.ControlPlane.Client/**/*.razor.css` | Broad use of tokens, logical properties, container queries, and scoped wrappers. One project-owned `::deep` boundary should be tightened. |
| Host integration tests | `tests/Event.ControlPlane.Blazor.IntegrationTests/` | Strong host/session/token/boundary coverage; adapter coverage is focused, not exhaustive. |
| Page characterization | `tests/Event.ControlPlane.Migration.CharacterizationTests/ControlPlanePageRenderingCharacterizationTests.cs` | All routes render, shell landmarks are checked, and one relation-presence case is covered. Not a complete behavior suite. |
| Client contract characterization | `tests/Event.ControlPlane.Migration.CharacterizationTests/ControlPlaneClientContractCharacterizationTests.cs` | Strong route discovery and model semantics; HAL assertion stops at relation presence. |

### 10.3 Prioritized non-alignment matrix

| ID | Concern | Current Control Plane behavior | Event reference | Category | Copy/adapt instruction | Control Plane target | Acceptance criteria | Priority |
|---|---|---|---|---|---|---|---|---|
| UI-001 | HAL resource-target safety | `ControlPlaneHal.HasLink` checks only relation presence. A stale or cross-resource href can still render a high-impact action. | `src/Explore.Blazor.Client/Contracts/ControlPlane/ControlPlaneHal.cs` validates relation, nonblank href, and intended resource identity. | Mandatory parity | Add the smallest helper needed to validate relation, expected method, and resource UUID for resource-targeted mutations. Keep ordinary relation-only checks for collection links that have no resource ID. | `src/Event.ControlPlane.Client/Contracts/ControlPlaneHal.cs` and characterization tests. | Restart, redeploy, archive, restore, rotate, revoke, approve, provision, cancel, and registration actions are absent when href is blank, method mismatches, or the link targets another resource. | P0 |
| UI-002 | Dispatch-time target validation | Pages recheck relation presence before dispatch but do not consistently validate the advertised target. | Event tenant configuration revalidates the exact assignment/resource link immediately before dispatch. | Mandatory parity | At each high-impact command boundary, validate the latest authoritative resource, relation, method, and target ID after confirmation and before service invocation. | All six pages, concentrated in Overview, Connections, Customer Detail, Deployments, and Fleet. | A link changed while a dialog is open fails closed; no command is issued; an assertive safe message is rendered. | P0 |
| UI-003 | Complete lifecycle affordance matrices | Existing page tests prove route rendering and one customer archive relation. | Event page tests exercise action presence and absence across lifecycle states and per-resource links. | Mandatory parity | Add table-driven tests for every relation consumed by each page. Test positive, missing, malformed, wrong-method, wrong-resource, stale-after-confirmation, busy, and terminal-state cases. | New focused tests beside private Client characterization or a dedicated `Event.ControlPlane.Client.Tests` project if test growth warrants it. | Every `ControlPlaneLinkRelations.*` reference in routed pages is represented by at least one positive and one negative assertion. | P0 |
| UI-004 | BFF/session boundary | Private host uses protected opaque tickets, server token forwarding, refresh leases, CAS rotation, and fail-closed behavior. | Event uses a broader public BFF/YARP stack. | Intentional exception | Preserve the private implementation. Import only missing outcome tests, not Event's hosting package, public tenant forwarding, or InteractiveAuto complexity. | Existing host/authentication/services and integration tests. | Browser receives no bearer or refresh token; caller Authorization is discarded; expired/invalid refresh fails closed; concurrent refresh cannot overwrite a newer ticket. | Preserve |
| UI-005 | Mutation replay after reconnect | Reconnect modal explicitly warns that a command may have reached the target and forbids replay. | Event also treats the API as authoritative after reconnect. | Mandatory parity already met | Preserve the current copy and behavior. Add an integration or component test so future reconnection changes cannot silently add automatic replay. | `src/Event.ControlPlane.Blazor/Components/App.razor`; host tests. | Reconnect performs only circuit recovery and authoritative reload; no mutation callback is automatically re-invoked. | P0 guardrail |
| UI-006 | Generated-client boundary | RCL pages consume narrow services; host adapter wraps the generated client. No direct generated-client use was found in pages. | Event pages consume UI services/adapters over generated `IEventApiClient`. | Mandatory parity already met | Add an architecture test prohibiting generated-client types in Razor pages/components. Preserve feature interfaces. | Architecture tests and `src/Event.ControlPlane.Client/Pages/`. | A direct generated-client injection or backend project reference fails the build. | P0 guardrail |
| UI-007 | Adapter mapping breadth | `FleetControlPlaneApiAdapter.cs` is approximately 1,500 lines and current tests focus transport failure, strict enums/HAL, cancellation, and timeout behavior. | Event adapter tests cover typed requests, embedded resources, links, cancellation, propagation, and service registration across feature groups. | Reusable pattern | Add mapping tests per existing feature-service boundary. Split the adapter only where those existing interfaces form natural ownership seams. | Host adapter and `tests/Event.ControlPlane.Blazor.IntegrationTests/ControlPlaneApiAdapterTests.cs`. | Every generated DTO family used by a route has success, HAL preservation, problem mapping, cancellation, and strict-enum coverage. | P1 |
| UI-008 | Authoritative reload after mutation | Overview and Connections generally reload authoritative resources. Rigor varies across pages. | Event pages reload after successful mutations and reject stale asynchronous responses. | Mandatory parity | Standardize mutation completion: clear stale status, invoke service, map safe result, reload the authoritative resource/collection, then announce/focus. Never patch local lifecycle truth optimistically. | All mutation methods across six pages. | Every successful mutation produces a subsequent read; failed or cancelled mutations do not manufacture server state. | P1 |
| UI-009 | Stale async response fencing | Overview has generation and resource-identity checks. Other pages use cancellation/disposal with less uniform generation fencing. | Event tenant configuration combines generation, route identity, resource identity, cancellation, and disposal checks. | Control Plane adaptation | Apply generation fencing only to pages with nested or overlapping loads. Do not add ceremony to single-request pages. | Connections and Deployments first; Customers/Fleet only if overlapping requests exist. | A delayed response from a previous selection/route cannot overwrite current content, links, or status. | P1 |
| UI-010 | Error redaction | Adapter maps safe result kinds and pages generally render bounded messages. Coverage is not exhaustive for every page/provider failure. | Event tests prove raw generated-client/provider exceptions are not rendered. | Mandatory parity | Add per-page tests with canary exception text and provider payloads; assert safe problem detail only. | Page behavior tests and adapter tests. | No raw URL, token, secret, provider body, stack trace, or exception canary reaches rendered markup or logs outside approved safe fields. | P0 |
| UI-011 | Accessibility operation semantics | Pages use direct focus and `role=status/alert`; implementation is repeated and uneven. No shared announcer/focus service was found. | Event has shared focus and announcer services plus permanent shell live regions. | Control Plane adaptation | First extract a tiny shared operation-result component or service only if repeated code cannot be tested consistently. Do not import Event's full public accessibility layer automatically. | `src/Event.ControlPlane.Client/Components/Common/` and routed pages. | Every async command has a deterministic polite success or assertive failure announcement and a tested focus destination. | P1 |
| UI-012 | Shell live regions | Routes provide focus-on-navigation and an assertive auth/error region; pages own operation regions. Layout does not expose permanent global polite/assertive regions. | Event main layout provides permanent global live regions. | Reusable pattern | Decide one authority: either retain page-owned status regions with a common component or add global announcers. Avoid duplicate announcements. | `Routes.razor`, `ControlPlaneLayout.razor`, common components. | Screen readers hear each state transition once; route focus reaches the new h1; no duplicate live messages. | P1 |
| UI-013 | Browser accessibility verification | No private axe/Playwright/Lighthouse accessibility suite was found. Current bUnit checks are shell and smoke oriented. | Event has bUnit and architecture conventions but also lacks browser axe/Playwright; its docs mark this as future work. | Mandatory improvement beyond reference | Add authenticated browser tests for keyboard order, dialogs, visible focus, live regions, zoom/reflow, and axe at all six routes. Do not wait for Event to implement it first. | New Playwright/browser test project or the existing integration test project if it already owns browser infrastructure. | Zero serious/critical axe findings; every route is keyboard-operable; typed dialog traps/restores focus; results are captured at 375/768/1280px. | P0 before release |
| UI-014 | Accessibility convention enforcement | No private equivalent to routable-page h1/landmark/live-region convention tests was found. | `../Event/tests/Event.Architecture.Tests/AccessibilityConventionTests.cs`. | Reusable pattern | Adapt architecture/source tests to require `PageTitle`, one h1 through `ControlPlanePageHeader`, no forbidden raw icon buttons, and an explicit status/error strategy. Make logical-property violations enforceable where practical, unlike Event's advisory check. | Architecture tests. | A new route missing title/h1/status semantics or introducing physical-direction layout fails CI. | P1 |
| UI-015 | High contrast and forced colors | Reduced motion exists; no private forced-colors or contrast preference rules were found. | Event design/accessibility system defines reduced motion, high contrast, and forced-color behavior. | Mandatory parity | Add minimal token-preserving forced-color overrides for focus, borders, links, buttons, statuses, and dialogs. Add only tested rules. | `control-plane.css` and affected isolated CSS. | Commands, focus, status, selected navigation, and dialog boundaries remain perceivable in Windows High Contrast/forced colors. | P1 |
| UI-016 | Theme token single source | MudTheme duplicates canonical hex values also defined in `control-plane.css`/`DESIGN.md`. | Event uses a broader token/theme system, though CSS and C# still require governance. | Control Plane adaptation | Move MudTheme creation into one small theme class/options source and add a parity test against canonical design values. Keep `DESIGN.md` and current colors unchanged. | Proposed `src/Event.ControlPlane.Blazor/Theming/ControlPlaneTheme.cs`; layout consumes it. | No raw palette hex values remain in layout markup; theme and CSS token parity is mechanically checked. | P1 |
| UI-017 | CSS cascade governance | Current single global token/shell file plus isolated CSS is coherent; no `@layer` is used. | Event uses six explicit CSS layers because its public surface is much larger. | Intentional exception for now | Do not copy the full layer stack until global CSS growth or override collisions justify it. Document current precedence: Mud theme/component params, utilities, isolated CSS, approved global shell rules. | `DESIGN.md` and `control-plane.css`. | New global overrides have a named ownership rule; no unscoped `.mud-*` override or specificity escalation is introduced. | P2 governance |
| UI-018 | Project-owned `::deep` boundary | Connections isolated CSS reaches into project-owned nested row markup using `::deep`. | Event reserves `::deep` primarily for direct third-party internals behind a wrapper. | Reusable pattern | Move project-owned row styling into the row component's own isolated CSS or expose an explicit class/slot. Keep `::deep` for MudBlazor internals that cannot be styled through parameters/tokens. | Connections page and its row component. | Parent CSS no longer depends on child-internal project markup; visual behavior remains unchanged at three breakpoints. | P2 |
| UI-019 | Dialog consistency | `ControlPlaneConfirmation` already centralizes one bounded Small/full-width/non-backdrop preset and exact phrase semantics. | Event `DialogOptionsFactory` has several public-app presets. | Mandatory parity already met | Preserve the single private preset. Add another preset only when a second repeated dialog shape exists. | Existing confirmation helper and dialog. | No page-local `DialogOptions`; typed phrase remains bounded, exact, LTR for code text, and unavailable when HAL authority disappears. | Preserve |
| UI-020 | Confirmation stale authority | Pages recheck relation presence around confirmation, but target validation is absent and test breadth is narrow. | Event revalidates server authority and resource identity after confirmation. | Mandatory parity | Re-fetch or validate the latest resource after the dialog for destructive/provider commands. Treat confirmation as user intent, never authorization. | Overview, Fleet, Customer Detail, Connections, Deployments. | Revoked or changed HAL authority during an open dialog prevents dispatch and explains the safe reason without raw detail. | P0 |
| UI-021 | Responsive verification | CSS contains shell media rules and component container queries; no authenticated screenshot/reflow matrix was found. | Event documents responsive rules but has limited browser evidence. | Mandatory improvement beyond reference | Test every route and open dialog at 375, 768, and 1280px with realistic long IDs, errors, statuses, and action groups. | Browser test suite and release evidence. | No clipping, horizontal page scroll, overlap, unreachable action, or layout shift on state replacement. | P0 before release |
| UI-022 | Visual regression | No private screenshot baseline or visual-diff gate was found. | Event has design contracts but no comprehensive visual-regression proof. | Control Plane adaptation | Add a small stable screenshot set for shell, each route's primary state, a degraded/error state, and typed confirmation. Avoid snapshotting volatile timestamps/IDs without deterministic fixtures. | Browser test assets. | Intentional design changes update reviewed baselines; accidental token/layout regressions fail CI. | P1 |
| UI-023 | Route catalog coverage | Catalog and reflection characterization cover all six routes and navigation membership. | Event centralizes route descriptors and tests navigation/detail separation. | Mandatory parity already met | Preserve the explicit catalog. Keep customer detail out of main navigation. Do not add a route DSL. | Existing route catalog/tests. | Every routable component appears exactly once; every navigation route is non-parameterized and implemented. | Preserve |
| UI-024 | Page-state completeness | Pages represent loading, empty, operation status, and errors, but state tests are mostly smoke-level and uneven. | Event representative pages explicitly test loading, unavailable, empty, content, success, and failure. | Mandatory parity | Define the state matrix per route and render each state with safe semantics. Avoid generic skeleton infrastructure unless multiple pages truly share it. | All six page tests. | Every route has tests for loading, empty, content, denied/unavailable, failure, and mutation busy/result states that are applicable. | P1 |
| UI-025 | Sensitive-value presentation | Typed confirmation and provider/service workflows avoid echoing secrets; complete page-level negative tests were not found. | Event tenant settings mask secrets and suppress actions on sensitive values. | Mandatory parity | Inventory every credential, callback secret, registration challenge, provider token, and connection field. Render only masked metadata or one-time bounded values where the API contract explicitly allows it. | Connections, Overview, generated adapter, page tests. | Secret canaries never appear in DOM, serialized component state, logs, screenshots, or exception messages. | P0 |
| UI-026 | Mixed-direction technical values | Typed confirmation uses `dir=auto` description and LTR required phrase. Broader identifier/URL direction behavior is not comprehensively tested. | Event tests `dir` handling for technical and mixed RTL/LTR values. | Reusable pattern | Use `dir="ltr"` for IDs, hashes, URLs, versions, and code phrases; `dir="auto"` for user/provider prose. Add targeted tests, not global forced LTR. | Shared status/record components and page tests. | Arabic/English mixed content remains readable without changing shell direction or breaking identifier order. | P2 |
| UI-027 | MudBlazor wrapper coverage | Header, panel, action, and confirmation primitives exist. Forms and repeated operational records remain mostly page-specific. | Event wraps common controls but does not mandate a wrapper for every Mud component. | Control Plane adaptation | Extract a fleet record, operation result, or workflow field primitive only after at least two pages duplicate the same behavior and accessibility states. | `Components/Common/`. | New primitives remove real duplicated state/accessibility code and preserve direct MudBlazor capabilities; no one-use abstractions. | P2 |
| UI-028 | Direct local role/claim gating | No page-level local role/claim action manufacturing was found; HAL is used broadly. Host authorization still protects the app. | Event mandates HAL as the action authority. | Mandatory parity already met | Add a source/architecture test prohibiting role/claim checks in RCL pages for mutation visibility. Authentication state may control sign-in shell only. | Architecture tests and RCL pages. | Introducing `IsInRole`, claim checks, or local policy logic for an action fails CI. | P0 guardrail |
| UI-029 | Antiforgery outcome coverage | Host signout has strong metadata and invalid-request tests. Interactive Server event commands call server-side API services rather than browser mutation endpoints. | Event has explicit browser-to-BFF antiforgery handlers because it supports WASM/InteractiveAuto proxy calls. | Intentional architectural difference | Do not copy Event's client antiforgery handler unless browser HTTP mutations are introduced. Preserve signout and any future browser endpoint antiforgery tests. | Host auth endpoints and integration tests. | Every browser-originating mutation endpoint requires antiforgery; server-side circuit calls never expose tokens or a reusable mutation endpoint to JavaScript. | Preserve/test |
| UI-030 | Render-mode complexity | Private UI is Interactive Server only. | Event needs Server+WASM/InteractiveAuto for its public product and dedicated admin host. | Intentional exception | Keep Interactive Server. Add WASM/InteractiveAuto only after a measured product requirement, reconnect/offline model, and security design. | Host Program/App. | No shared component relies on request-lifetime `HttpContext`; server-only services remain in host. | Preserve |
| UI-031 | Test-project ownership | Page tests live in migration characterization while host tests live in Blazor integration. This obscures the long-term quality boundary. | Event has dedicated Client and Blazor integration projects. | Control Plane adaptation | When migration characterization is retired, move enduring route/page/HAL/accessibility tests into a durable Client or Blazor test project. Do not duplicate them during transition. | Tests project structure and migration plan. | No permanent product behavior is lost when characterization tests are removed; test ownership is explicit. | P1 |
| UI-032 | Existing visual identity | Private mineral rail, neutral surfaces, green command accent, restrained depth, Inter, and 4px grid already implement `DESIGN.md`. | Event's public visual identity serves different users and content. | Intentional exception | Copy component anatomy and state behavior, not Event palette, marketing shell, cards, imagery, navigation density, or footer. | All private UI. | Design review confirms every token traces to private `DESIGN.md`; no public Event branding or consumer chrome appears. | Preserve |

### 10.4 Exact adaptation sequence

The following order minimizes rework and preserves the current architecture.

#### UI-A: Harden HAL helpers before expanding pages

Reference:

- `../Event/src/Explore.Blazor.Client/Contracts/ControlPlane/ControlPlaneHal.cs`
- `../Event/src/Explore.Blazor.Client/Contracts/ControlPlane/ControlPlaneLinkRelations.cs`

Target:

- `src/Event.ControlPlane.Client/Contracts/ControlPlaneHal.cs`
- `tests/Event.ControlPlane.Migration.CharacterizationTests/ControlPlaneClientContractCharacterizationTests.cs`

Implement only these additional checks:

1. The relation exists using the current case-insensitive dictionary behavior.
2. The href is nonblank and parses as the expected relative or allowed same-origin path shape.
3. The advertised method equals the command method, normally `POST`, `PUT`, `PATCH`, or `DELETE`.
4. For resource commands, the normalized path contains the intended UUID as a complete route segment, not a substring.
5. Query strings and fragments cannot substitute for the required resource segment.
6. A malformed link fails closed without throwing into rendering.

Do not turn this helper into a client-side authorization engine. It validates that the API-provided affordance is internally consistent; the server remains authoritative.

#### UI-B: Build a relation-to-page coverage ledger

Create a test data table from every `ControlPlaneLinkRelations.*` reference in the six routed pages. For each row, record:

- route and page component;
- resource type and intended ID;
- relation and expected method;
- button/link label;
- positive lifecycle state;
- negative lifecycle state;
- stale-resource case;
- post-confirmation revalidation behavior; and
- service method expected on dispatch.

Use this ledger to generate compact bUnit cases. Do not create one test class per button unless failure diagnosis requires it.

#### UI-C: Establish durable page-test ownership

Keep existing migration characterization tests green while the migration remains active. Before retiring that project:

1. Move route discovery, route catalog, model semantics, shell landmarks, and representative rendering into a durable Client test project.
2. Move host/session/token/security behavior into Blazor integration tests, where it already mostly lives.
3. Put feature behavior and HAL matrices next to Client page tests.
4. Put real-browser keyboard, axe, responsive, and screenshot verification in one browser suite.
5. Avoid testing MudBlazor internals; assert rendered semantics and user-visible outcomes.

#### UI-D: Standardize asynchronous command completion

Adapt Event's strongest page behavior, not its exact classes:

1. Capture the current route/resource/generation before a load.
2. Cancel superseded work where the service contract permits it.
3. Reject a result if route, selected resource, generation, or disposal state changed.
4. Recheck the latest HAL link before dispatch.
5. Keep confirmation separate from authorization.
6. Execute through the feature service.
7. Map errors to bounded operator text.
8. Reload authoritative state after success.
9. Focus and announce the result.

Apply all nine steps only to overlapping or high-impact workflows. A simple one-shot list load does not need a generation framework.

#### UI-E: Unify design tokens without changing the design

Reference concepts:

- `../Event/src/Explore.Blazor/wwwroot/css/tokens.css`
- `../Event/src/Explore.Blazor.Client/Components/Common/`
- `../Event/src/Explore.Blazor.Client/Components/ControlPlane/`

Private targets:

- `DESIGN.md`
- `src/Event.ControlPlane.Blazor/wwwroot/css/control-plane.css`
- `src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor`
- proposed `src/Event.ControlPlane.Blazor/Theming/ControlPlaneTheme.cs`

`DESIGN.md` remains canonical. The extraction is mechanical: move the existing MudTheme object, reuse the same values, and test parity. Do not replace `--cp-*` with Event's public tokens or introduce a runtime theme framework.

#### UI-F: Add browser evidence before adding more UI breadth

Authenticate through the real private host and exercise:

- all six routes at 375, 768, and 1280px;
- keyboard-only navigation and signout;
- all typed confirmations;
- connection rotate/disable/revoke;
- instance refresh/restart/redeploy/registration challenge;
- deployment preview/approve/provision/cancel;
- customer create/update/archive/restore;
- fleet bootstrap/capacity;
- loading, empty, degraded, denied, conflict, timeout, and unexpected failure;
- circuit reconnect without mutation replay;
- reduced motion and forced colors; and
- long UUIDs, URLs, versions, provider messages, and mixed-direction content.

Capture axe output, screenshots, focus traces, console errors, and failed network requests. The release decision must use this evidence rather than source inspection alone.

### 10.5 Per-route assessment

#### 10.5.1 Overview: `/admin/instance`

**Current strengths**

- Mature managed-instance dashboard with status, compatibility, registration, trust, connection, deployment, and operation context.
- HAL-gated refresh, restart, redeploy, registration challenge, server, and deployment actions.
- Rechecks relations before dispatch.
- Uses `_instanceGeneration` and resource identity to reject stale nested loads and commands.
- Uses typed confirmation for restart/redeploy.
- Reloads authoritative state and focuses operation results.

**Required additions**

- Validate href method and managed-instance UUID for every resource action.
- Test all action-presence and absence cases, not only representative rendering.
- Test stale generation after a selected instance changes during nested connection/deployment loads.
- Test stale authority after confirmation.
- Test raw management/provider exception redaction and registration-secret handling.
- Browser-test long version/compatibility text, degraded status, reconnect, keyboard ordering, and live announcements.

#### 10.5.2 Fleet: `/admin/instance/fleet`

**Current strengths**

- Uses partner context and fleet summaries rather than local claim-derived authority.
- Gates bootstrap and capacity commands with collection/context HAL links.
- Uses typed confirmation for high-impact fleet behavior.
- Has reduced-motion CSS support.

**Required additions**

- Verify partner-context links cannot be reused after the active partner/authority changes.
- Test capacity boundary values, conflict/rate-limit outcomes, and authoritative refresh.
- Test bootstrap as an idempotent/durable workflow rather than a replayable UI action.
- Add complete loading/empty/degraded/partial-fleet state coverage.
- Browser-test dense fleet records, long customer/instance names, and narrow action wrapping.

#### 10.5.3 Customers: `/admin/instance/customers`

**Current strengths**

- Uses collection HAL for create authority.
- Has explicit empty state and narrow customer service boundary.
- Route and representative rendering are characterized.

**Required additions**

- Test create presence/absence and link validity.
- Cover validation, duplicate/conflict, rate limit, and safe unexpected failure.
- Verify successful creation navigates or reloads only from authoritative returned state.
- Test pagination and long customer names/references at all breakpoints.
- Ensure no local partner role or status creates the button when the collection relation is absent.

#### 10.5.4 Customer detail: `/admin/instance/customers/{CustomerId:guid}`

**Current strengths**

- Gates update, archive, and restore using customer HAL.
- Uses centralized typed confirmation.
- Displays related instance and operation summaries through feature services.
- Existing characterization proves archive visibility follows relation presence.

**Required additions**

- Upgrade archive/restore/update checks to resource-target validation.
- Re-fetch/revalidate after confirmation and before dispatch.
- Test wrong customer ID in HAL href, changed revision, archived/restored terminal states, and cross-customer data isolation.
- Test missing customer, denied customer, and safe operation-summary partial failure independently.
- Test focus/announcement and authoritative customer/summary reload after every mutation.

#### 10.5.5 Connections: `/admin/instance/connections`

**Current strengths**

- Broadest HAL surface: create, validate, rotate credential, disable, revoke, projects, environments, services, deployments, and servers.
- Rechecks relations before lifecycle calls and again after destructive confirmations.
- Uses typed confirmation for disable/revoke.
- Separates discovery/read operations from mutations through the infrastructure service.
- Represents many explicit operation status and error states.

**Required additions**

- Build the most comprehensive relation/method/resource matrix here because this page has the largest attack and stale-state surface.
- Validate connection UUID in every mutation link and parent connection identity in discovery links.
- Fence nested discovery results when selection changes.
- Treat credential rotation output as one-time sensitive data; prove it never survives reload, log, screenshot fixtures, or error paths.
- Move project-owned nested row styles out of parent `::deep` selectors.
- Test SSRF-safe URL errors as bounded messages without rendering blocked addresses or provider bodies.
- Browser-test large project/service/server collections and keyboard navigation through nested disclosures.

#### 10.5.6 Deployments: `/admin/instance/deployments`

**Current strengths**

- HAL-gates create preview, re-preview, approve, provision, and cancel.
- Uses typed confirmations for high-impact transitions.
- Uses a dedicated deployment specification form and container-query responsive CSS.
- Separates deployment, revision, and operation resources.

**Required additions**

- Validate the deployment, revision, and operation UUID independently for each relation.
- Test that an approval relation on one revision cannot authorize another revision.
- Revalidate revision/operation state after confirmation and before provision/cancel.
- Cover preview validation, stale revision, optimistic concurrency conflict, ambiguous provider acceptance, in-progress operation, terminal operation, and cancellation races.
- Keep previews authoritative; do not derive provider plans or cost truth in the component.
- Browser-test full forms, validation summary, preview diffs, long provider fields, and command groups at all breakpoints.

### 10.6 Host and BFF decision record

The private host should **not** copy Event's YARP/InteractiveAuto/WASM topology. Current private outcomes already satisfy the security boundary:

- confidential authorization-code flow with PKCE;
- saved tokens only in protected server tickets;
- non-sliding HttpOnly SameSite cookie;
- persistent `SessionStore`;
- protected ticket storage with restricted file access;
- bounded OIDC discovery and refresh;
- serialized refresh lease;
- reload-after-lock and compare-and-swap rotation;
- fail-closed invalid/expired session handling;
- server-side bearer injection after removing inbound authorization;
- authorized, antiforgery-protected POST signout;
- bounded forwarded-header trust;
- CSP/frame/content-type protections; and
- tests prohibiting public Event runtime dependencies.

The correct alignment work is to keep those controls and add architecture/outcome tests for:

- no token or protected ticket data in component serialization;
- no raw Authorization forwarding;
- no refresh race overwriting a newer ticket;
- no browser mutation endpoint without antiforgery;
- no circuit reconnect mutation replay;
- no open redirect in login/logout return URLs; and
- no generated client from any schema except the private Control Plane schema.

### 10.7 Design-system decision record

The private design system already satisfies the requested direction. Its canonical values are defined in `DESIGN.md`:

- `#18211d` mineral navigation;
- `#f4f6f5` neutral work surface;
- `#0d7668` restrained command/focus accent;
- status colors that require text or icon reinforcement;
- Inter/system typography;
- 4px spacing grid;
- 15.5rem rail and 72rem content maximum;
- 780px shell collapse;
- 8px maximum ordinary radius;
- no ordinary content shadows;
- 120-200ms meaningful motion only; and
- WCAG 2.2 AA with 375/768/1280px reflow.

Event should contribute implementation anatomy, not visual values. Specifically adapt:

- transparent MudBlazor wrappers;
- semantic headers and panels;
- token-only isolated CSS;
- container-query component adaptation;
- standardized action and dialog states;
- logical properties and mixed-direction handling;
- focus/live-region behavior; and
- executable accessibility conventions.

Do not import Event's public palette, imagery, footer, hero composition, consumer navigation, marketing cards, public localization density, or general page chrome.

### 10.8 Testing plan

The current test suite is valuable but needs a layered completion model.

#### Layer 1: architecture and source conventions

Fail when:

- a Razor page injects the generated API client directly;
- a page references backend Application/Domain/Persistence/API projects;
- a mutation action checks roles/claims instead of HAL;
- a route is absent from the catalog;
- a route lacks the standard page header/title strategy;
- a page introduces an unscoped global MudBlazor override;
- a permanent input DTO or page exposes sensitive values; or
- a public Event runtime dependency enters the private host.

#### Layer 2: bUnit component behavior

For each route, cover:

- loading;
- empty;
- content;
- denied/unavailable;
- validation/conflict/rate-limit/timeout/unexpected failure;
- every HAL action present and absent;
- malformed/wrong-method/wrong-resource HAL;
- busy and double-submit suppression;
- stale response;
- stale authority after confirmation;
- safe error rendering;
- authoritative reload;
- focus and announcement; and
- sensitive-value suppression.

#### Layer 3: adapter and host integration

Cover:

- every feature mapping;
- HAL relation preservation;
- strict enum/JSON failures;
- problem-details mapping;
- cancellation and timeout;
- cookie/session/token behavior;
- refresh races and ticket rotation;
- antiforgery;
- return URL normalization;
- CSP/security headers; and
- private schema/client provenance.

#### Layer 4: authenticated browser verification

Cover keyboard, focus, axe, responsive reflow, screenshots, reconnect, dialogs, reduced motion, forced colors, network failures, and console errors. Run all routes at 375, 768, and 1280px against deterministic fixtures.

### 10.9 Explicit non-recommendations

Do not:

- replace the protected ticket store with Event's public BFF package;
- add YARP merely to resemble Event;
- add InteractiveAuto or WASM without a measured requirement;
- expose bearer or refresh tokens to browser code;
- use roles/claims to render mutation buttons;
- add a generic client-side authorization engine;
- trust confirmation as authorization;
- optimistic-update provider or fleet lifecycle truth;
- copy Event's public visual identity;
- mandate a six-layer CSS system while the current smaller cascade remains coherent;
- add wrapper components for one-use MudBlazor controls;
- split the adapter or pages only because of line count;
- duplicate characterization tests before moving their ownership;
- weaken the no-replay reconnect behavior;
- add browser storage for credentials or sensitive state;
- import Event's Local/Composite webhook settings or UI; or
- manually edit the generated API client.

### 10.10 Goalpost acceptance criteria

Goalpost 4 is implemented only when:

- all six routes remain cataloged and render under the private authorized host;
- no page calls the generated client directly;
- no action is manufactured from local role/claim inspection;
- every routed action has positive and negative HAL tests;
- high-impact resource actions validate relation, href, method, and intended UUID;
- authority is rechecked after confirmation and immediately before dispatch;
- successful mutations reload authoritative state;
- overlapping async loads reject stale route/resource/generation results;
- raw transport/provider/secret canaries never enter rendered content;
- every command has tested busy, success, failure, focus, and announcement semantics;
- the private session/token controls remain unchanged or stronger;
- reconnect never replays a mutation;
- MudTheme and canonical CSS/design values cannot drift silently;
- global CSS ownership and isolated CSS boundaries are documented and enforced;
- project-owned child styling no longer depends on fragile parent `::deep` selectors;
- every route passes keyboard and axe checks;
- every route and typed dialog passes 375/768/1280 reflow and visual comparison;
- reduced motion, forced colors, long technical values, and mixed-direction content are verified;
- enduring page tests have a destination before migration characterization is removed;
- no Event public UI branding or consumer chrome is copied; and
- no Local/Composite/generic webhook provider UI is introduced.

## 11. Cross-Cutting Integrations

> Goalpost 5: direct source, test, deployment, and operations comparison completed against the 2026-07-14 working-tree snapshot.

### 11.1 Executive Assessment

The cross-cutting comparison does not support replacing the Control Plane's current operational foundation with Event infrastructure. The private repository already has a well-formed Aspire topology, a one-shot advisory-locked migrator, internal-only metrics, low-cardinality provider telemetry, hardened containers, durable leased workers, protected credential and BFF ticket storage, provider reconciliation, and a specialized partner-callback protocol with SSRF and DNS-rebinding defenses.

The missing capability is narrower and more important: the current Control Plane source does not implement product/domain event publication through Svix. No Svix package, client, publication aggregate, product-event catalog, application binding, or delivery worker was found in the current source tree. If private Control Plane customers or partners need product/domain events, that capability must be added as a separate Svix-only subsystem. It must not be simulated by the existing partner-onboarding callback sender, and it must not inherit Event's Local, Composite, DryRun, Disabled, or runtime provider-selection infrastructure.

The resulting architecture has three deliberately separate protocols:

| Protocol | Current state | Decision | Reason |
|---|---|---|---|
| Product/domain event publication | Not implemented in current Control Plane source | Add only when the product contract requires it; implement Svix-only | The user explicitly requires Svix and the private hosted product has no self-hosted Local-provider requirement |
| Provider callbacks received by Control Plane | Unsupported capabilities currently fail closed | Keep absent until a provider supplies a verifiable authenticated callback contract | An unsigned or weakly authenticated ingestion endpoint would reduce security relative to the current polling/reconciliation model |
| Partner onboarding automation callbacks | Implemented as a specialized HMAC, SSRF-resistant, durable at-least-once protocol | Preserve unless product requirements explicitly migrate this contract | It has distinct recipients, payloads, key lifecycle, stable event IDs, replay expectations, status surfaces, and operational evidence |

This distinction is mandatory. A class or route being called a callback or webhook does not make the protocols interchangeable.

### 11.2 Cross-Cutting Source Map

| Concern | Event reference source | Control Plane current source | Transfer decision |
|---|---|---|---|
| Product event acceptance | `../Event/src/Explore.Application/Webhooks/DefaultWebhookEventPublisher.cs` | No equivalent found | Adapt the acceptance/materialization ordering, not Event's provider abstraction |
| Fail-closed publication authority | `../Event/src/Explore.Application/Webhooks/FailClosedWebhookDeliveryPlanResolver.cs` | No product-event resolver found | Add a direct Svix eligibility/binding resolver that fails closed |
| Exact payload construction | `../Event/src/Explore.Application/Webhooks/DefaultWebhookPayloadBuilder.cs` and event schema/catalog sources | No product-event payload catalog found | Define a private Control Plane event catalog and deterministic canonical payloads |
| Durable publication materialization | `../Event/src/Explore.Persistence/Services/WebhookDeliveryPlanMaterializer.cs` and webhook configurations | Existing generic outbox infrastructure, but no product webhook entities | Reuse Control Plane durability conventions; add only Svix-specific publication evidence |
| Svix delivery | `../Event/src/Explore.Infrastructure/Webhooks/SvixWebhookDeliveryProvider.cs` and `SvixWebhookClient.cs` | No Svix client/package found | Adapt exact-byte/idempotency/link behavior; simplify to one provider |
| Svix application binding | Event Svix application, portal, binding, and eligibility services | No Svix application binding found | Add verified customer/partner binding with exact external application identity |
| Svix event catalog synchronization | Event event-type catalog and Svix sync service/worker | No equivalent found | Add only if Svix event-type management is part of the chosen contract |
| Local/self-hosted delivery | Event Local provider, local safety, local retry, and runtime provider resolver | No equivalent | Prohibited in Control Plane |
| Specialized partner callbacks | Not the product-domain reference | `src/Event.ControlPlane.Infrastructure/Callbacks/ClientOnboardingCallbackSender.cs` | Preserve as a distinct protocol |
| Callback durability | Event outbox patterns are broadly reusable | Application onboarding callback enqueuer/processor and Domain messaging aggregate | Already strong; retain and test at-least-once semantics honestly |
| Provider callbacks | Event incoming-webhook exact-byte/effect-receipt framework | Current Coolify capability reports authenticity unavailable | Keep fail-closed until an authenticated provider contract exists |
| Aspire topology | `../Event/src/Explore.AppHost/AppHost.cs` and service defaults | `src/Event.ControlPlane.AppHost/Program.cs` | Preserve private topology and dependency ordering |
| Migration ownership | Event applies migrations according to its public topology | `src/Event.ControlPlane.MigrationService/Program.cs` and `DatabaseMigrationWorker.cs` | Preserve dedicated one-shot migrator |
| Telemetry | `../Event/src/Explore.ServiceDefaults/Extensions.cs` | `src/Event.ControlPlane.ServiceDefaults/ControlPlaneServiceDefaultsExtensions.cs` | Keep private low-cardinality/internal-boundary choices; add only missing operational signals |
| Provider telemetry | Event has broad provider/business meters | `src/Event.ControlPlane.Infrastructure/Observability/ProviderTelemetryHandlers.cs` | Preserve bounded labels and redaction |
| Production topology | Event supports public/self-hosted optional infrastructure | `compose.production.yaml`, `docs/PRODUCTION_OPERATIONS.md` | Preserve private hosted topology; do not copy optional public infrastructure |
| Security boundary | Event supports several public deployment modes | `docs/SECURITY.md` plus auth, BFF, callback, support, and provider source/tests | Preserve private fail-closed controls |

Paths beginning with `../Event/` are reference locations in the sibling public repository. They are not dependency instructions. Any source adaptation into the private repository must follow the provenance rules in `AGENTS.md` and `docs/provenance/`.

### 11.3 Webhooks and Svix

#### 11.3.1 Product/Domain Publication Is a New Svix-Only Capability

Current source inspection found no Control Plane product-event publication implementation and no Svix package reference. The correct recommendation is therefore not "finish" or "switch" an existing provider. It is to introduce a narrowly scoped capability only after the private event contract and recipients are known.

The minimum safe flow is:

1. A committed business transition creates a deterministic product-event intent in the same database transaction as the authoritative aggregate change.
2. The application maps that intent to a versioned event name and exact canonical UTF-8 payload bytes.
3. The transaction persists the exact bytes, SHA-256 hash, stable event ID, subject identity, schema version, retention version, recipient binding identity, and Svix application identity.
4. A background worker claims the publication using the existing Control Plane lease/worker conventions and a fresh dependency-injection scope.
5. The worker checks for an existing synchronized provider link before performing a network request.
6. The worker sends the exact persisted bytes to Svix with the stable Control Plane event ID as the provider idempotency identity.
7. Successful provider acceptance persists the exact Svix application/message identity and response classification.
8. A timeout, connection loss, or database failure after possible provider acceptance enters an ambiguous state. The worker must reconcile/read back by stable identity before retrying.
9. Retryable failures use bounded backoff and dead-letter evidence. Authentication, immutable identity conflicts, invalid binding, and unsupported contract errors fail nonretryably.
10. Operator status surfaces show safe state and remediation without payloads, secrets, full destination URLs, or provider response bodies.

This is intentionally smaller than Event's provider framework. The Control Plane does not need a provider interface with Local and Svix implementations, a composite plan, a runtime mode selector, or disabled/dry-run provider implementations. A single Svix publication service behind an application port is enough.

#### 11.3.2 Exact Event Sources to Adapt

Use the following Event sources as behavioral references:

| Event source | Reusable behavior | Control Plane adaptation |
|---|---|---|
| `src/Explore.Application/Webhooks/DefaultWebhookEventPublisher.cs` | Resolve authority before materialization; persist before provider dispatch | Keep the ordering but call a direct Svix-only publication planner |
| `src/Explore.Application/Webhooks/FailClosedWebhookDeliveryPlanResolver.cs` | No verified plan means no publication | Resolve an exact active Svix binding; never guess a recipient/application |
| Event payload builder and event registry/catalog | Versioned names and deterministic payload | Define Control Plane-specific names; do not copy public Event event names |
| `../Event/src/Explore.Persistence/Services/WebhookDeliveryPlanMaterializer.cs` | Exact bytes/hash, immutable identity, frozen plan, semantic idempotency | Materialize one Svix publication and remove all local-target branches |
| `src/Explore.Infrastructure/Webhooks/SvixWebhookDeliveryProvider.cs` | Existing-link short circuit, stable idempotency, exact bytes, failure classification | Add explicit ambiguous-acceptance reconciliation before resend |
| `src/Explore.Infrastructure/Webhooks/SvixWebhookClient.cs` | Bounded provider client and typed provider operations | Generate or hand-write the smallest typed Svix client required; no generic provider layer |
| Event Svix application/portal eligibility services | Exact consumer/application authority | Bind Svix applications to the Control Plane customer/partner owning the subscription |
| Event Svix event-type sync worker | Catalog convergence | Include only if operators require managed Svix event-type metadata |
| Event provider health checks | Readiness/degraded provider signal | Add a bounded Svix readiness/dependency health signal that does not expose secrets |
| Event webhook publication and provider tests | Exact bytes, idempotency, link reuse, retry classification | Copy the test ideas with private entities and explicit ambiguity cases |

Do not copy Event's public event catalog. Event names such as event publication, registration, moderation, organization verification, and test events describe the public product. The private catalog should be derived from actual Control Plane contracts, for example managed-instance lifecycle, deployment/revision lifecycle, onboarding completion, capacity allocation, support-governance changes, or incident lifecycle, only where an external consumer requirement exists.

#### 11.3.3 Proposed Control Plane Ownership

The following are proposed locations, not existing files:

| Proposed path | Responsibility |
|---|---|
| `src/Event.ControlPlane.Domain/Webhooks/ProductWebhookPublication.cs` | Publication state, stable identity, retry/dead-letter/ambiguous status, and invariants |
| `src/Event.ControlPlane.Domain/Webhooks/ProductWebhookBinding.cs` | Exact owner, Svix application identity, active state, and version |
| `src/Event.ControlPlane.Application/Webhooks/ProductWebhookEvents.cs` | Private event names and schema versions |
| `src/Event.ControlPlane.Application/Webhooks/IProductWebhookPublisher.cs` | Narrow application port for transactional intent/materialization |
| `src/Event.ControlPlane.Application/Webhooks/ISvixPublicationGateway.cs` | Narrow provider port for send and reconciliation/readback |
| `src/Event.ControlPlane.Application/Webhooks/ProductWebhookPublicationProcessor.cs` | Claim, classify, send outside transaction, reconcile ambiguity, and commit outcome |
| `src/Event.ControlPlane.Infrastructure/Webhooks/SvixPublicationGateway.cs` | Svix HTTP/API integration only |
| `src/Event.ControlPlane.Persistence/Configurations/ProductWebhookConfigurations.cs` | Binding/publication/link constraints and poll indexes |
| `src/Event.ControlPlane.Persistence/Repositories/ProductWebhookRepository.cs` | Entity-returning persistence operations and claims |
| `src/Event.ControlPlane.API/Webhooks/ProductWebhookWorker.cs` | Fresh-scope hosted worker and readiness state |
| `tests/Event.ControlPlane.Application.UnitTests/ProductWebhookPublicationTests.cs` | Materialization, exact bytes/hash, authority, idempotency, retry/ambiguity behavior |
| `tests/Event.ControlPlane.Infrastructure.IntegrationTests/SvixPublicationGatewayTests.cs` | Exact provider request, link reconciliation, bounded response, failure classification |
| `tests/Event.ControlPlane.Persistence.IntegrationTests/ProductWebhookPersistenceTests.cs` | Constraints, claims, races, recovery, and migration behavior |

Do not create these files until a concrete product-event requirement exists. The architecture is specified here so the first implementation cannot drift into Event's generic provider framework.

#### 11.3.4 Required Database Evidence

For each accepted product publication persist at least:

- Control Plane publication ID, generated as UUIDv7;
- event name and schema version;
- stable external event ID;
- subject type and immutable subject ID;
- customer or partner ownership identity;
- exact canonical payload bytes;
- payload SHA-256 and byte length;
- Svix binding ID and immutable external application ID;
- configuration, credential, event-contract, and retention versions;
- status, attempt count, next retry, lease owner, and lease expiry;
- ambiguity classification and reconciliation state;
- external Svix message ID after confirmed acceptance;
- safe bounded failure code;
- created, accepted, processed, failed, and dead-letter timestamps as applicable.

Database constraints should reject mismatched payload hashes, invalid state/claim combinations, duplicate stable publication identity, missing external application identity, and provider links that do not belong to the same owner/binding/publication. Indexes should support due claims, ambiguity reconciliation, stable event lookup, and operator history without scanning payload bodies.

#### 11.3.5 Ambiguous Provider Acceptance

Event's current Svix provider implementation is a useful starting point but not the final private requirement. The provider network call occurs before the provider link is persisted. A connection loss, process crash, or commit failure can therefore leave an accepted Svix message without a local link.

Control Plane already treats unknown provider effects conservatively in provisioning. Apply the same rule here:

- never infer success from a timeout;
- never immediately resend after a timeout or post-acceptance commit failure;
- reuse the stable Control Plane event ID/provider idempotency key;
- query or otherwise reconcile the Svix message/application by stable identity using supported Svix semantics;
- persist reconciled provider identity before returning to normal delivery state;
- dead-letter with an operator-visible safe reason if authoritative reconciliation is unavailable;
- never adopt a message by display name, payload similarity, or destination URL.

The verification suite must inject failures before send, during send, after provider acceptance, before local link commit, and after local link commit. It must prove that every resulting state is either one synchronized provider message, a safely reconciled ambiguity, or a dead letter requiring explicit intervention.

#### 11.3.6 Specialized Partner Callbacks Remain Separate

The existing onboarding callback subsystem has a coherent specialized contract:

- exact partner/customer/subscription ownership;
- one-time secret issuance and protected secret storage;
- versioned key rotation;
- stable callback event ID;
- canonical HMAC-SHA256 signature input;
- explicit schema/key/timestamp/signature headers;
- HTTPS-only endpoint policy;
- public-address DNS validation and connect-time re-resolution;
- no redirects, cookies, or proxy;
- bounded request timeout, headers, and response body;
- safe transient/permanent failure classification;
- durable outbox and delivery records;
- lease ownership, bounded retries, dead letters, incident creation, and audit evidence.

Direct tests in `ClientOnboardingCallbackSenderTests.cs`, `ClientOnboardingCallbackFeatureTests.cs`, and `ClientOnboardingCallbackDeliveryTests.cs` verify these properties. Preserve this implementation unless the product owner explicitly changes the partner automation contract to Svix.

Its delivery semantics must be described accurately as at least once, not exactly once. A crash after the partner accepts a request but before Control Plane commits completion can produce a repeated request with the same stable event ID. Recipient implementations must deduplicate that ID. Control Plane must document this and retain the stable ID across every retry.

If a future decision migrates this protocol to Svix, perform a real contract migration: recipient authentication model, replay identity, secret rotation, payload schema, delivery status, retention, portal/API workflow, coexistence period, and historical evidence. Do not silently route the existing HTTP sender through Svix while claiming compatibility.

#### 11.3.7 Provider Callback Ingestion Remains Fail-Closed

Current Control Plane source does not expose an unsigned Coolify callback endpoint. It reports authenticated webhook authenticity as unavailable and relies on provider operations/read-only reconciliation. This is safer than approximating authenticity.

Only add inbound provider callbacks when all of the following exist:

- a provider-defined verifiable signature or mutually authenticated transport contract;
- exact raw-byte preservation before parsing;
- bounded body size and content-type allowlist;
- timestamp/replay-window validation;
- provider message identity and semantic deduplication;
- ownership resolution that does not trust caller-supplied customer/instance IDs;
- durable acceptance before effects;
- effect receipts preventing duplicate side effects;
- fresh background scope with persisted authority;
- redrive evidence and bounded retention;
- no payload, signature, secret, response body, or full URL logging.

Event's incoming-webhook message/effect-receipt/redrive framework is the reference if such a provider contract becomes available. Until then, "unsupported" is the correct capability state.

#### 11.3.8 Explicitly Prohibited Event Webhook Code

Do not copy or recreate:

- `LocalWebhookDeliveryProvider`;
- `RuntimeWebhookDeliveryProvider`;
- `DryRunWebhookDeliveryProvider`;
- `DisabledWebhookDeliveryProvider`;
- Composite provider plans;
- runtime provider-mode selectors;
- local endpoint safety/allowlist machinery for product delivery;
- local delivery queues, retry processors, or drain services;
- Local-provider health checks;
- provider settings whose only purpose is selecting Local versus Svix;
- UI controls for Local, Composite, DryRun, or Disabled delivery modes;
- compatibility shims accepting old provider modes;
- a generic provider plugin interface built "for later."

The private hosted product has one product-domain provider: Svix. Encode that architectural fact directly.

### 11.4 Observability

#### 11.4.1 Current Strengths

`ControlPlaneServiceDefaultsExtensions.cs` already establishes a restrained operational contract:

- one low-cardinality activity source and meter, `Event.ControlPlane`;
- ASP.NET Core, HTTP client, runtime, and Prometheus metrics;
- application, ASP.NET Core, HTTP client, and Npgsql tracing;
- optional OTLP export;
- operational-route trace exclusion;
- liveness and OIDC discovery health checks;
- health bodies containing status only;
- unhealthy readiness returning 503;
- management metrics available only on listener port 9090;
- public listener requests to `/metrics` returning 404.

`ProviderTelemetryHandlers.cs` is also correctly constrained. It records provider, HTTP method, bounded outcome category, and duration while deliberately excluding URLs, resource IDs, tenant IDs, headers, bodies, and credentials.

Do not replace this with Event's broader meter catalog or publicly exposed metrics endpoint. Event is public/self-hosted and observes more product domains. The private Control Plane should expose only operator-useful, bounded-cardinality signals.

#### 11.4.2 Logging Decision

Event configures OpenTelemetry logging. Control Plane uses structured Serilog and OpenTelemetry for traces/metrics. This is an intentional implementation difference, not a parity defect. Running duplicate logging pipelines can duplicate events, increase cost, and make redaction inconsistent.

Keep one authoritative structured logging pipeline. Route it to Loki, OTLP logs, or the operator's chosen sink at deployment configuration level. Require every error and workflow log to carry trace/correlation identity where available, but do not add OpenTelemetry logging only to match Event.

#### 11.4.3 Missing Operational Signals to Verify or Add

Add or prove bounded signals for:

| Signal | Required dimensions | Forbidden dimensions |
|---|---|---|
| Provisioning claim and completion | operation kind, bounded outcome | operation ID, customer ID, provider resource ID |
| Provisioning ambiguity/reconciliation | provider, operation kind, bounded drift/outcome | provider response text, URL, resource name |
| Callback queue depth/age | callback kind, bounded status | endpoint URL, partner/customer ID |
| Callback retry/dead letter | bounded failure class | response body, destination, secret/key ID |
| Product Svix publication, if added | event family, bounded state/outcome | payload, application/message ID, customer/partner ID |
| Worker heartbeat/readiness | worker name, ready/not-ready | claim owner or operation identity |
| BFF session refresh | bounded outcome | session key, subject, token metadata |
| Support grant use | action family and bounded result if policy permits | support target IDs or justification text as labels |
| Reconciliation drift | bounded drift code/provider | raw observed/expected values |

Counters and histograms must use bounded enums or normalized categories. IDs belong in traces/log fields where access controls and retention are appropriate, not metric labels.

#### 11.4.4 Trace and Correlation Requirements

Verify one trace can connect:

1. incoming API or operator command;
2. application handler and authorization decision;
3. transactionally persisted operation/outbox/publication;
4. background claim in a later process/scope;
5. outbound provider or callback request;
6. reconciliation or retry;
7. final status and audit evidence.

Persist a safe trace-parent or correlation reference only when it remains useful and does not become an authorization source. Background work must establish a new activity linked to the persisted parent context rather than pretending it is the same synchronous span.

#### 11.4.5 Health Contract

Preserve the distinction between liveness and readiness. Readiness should cover dependencies required for safe claims and commands: PostgreSQL/schema, OIDC metadata where needed, protected stores, required Coolify connections, migration completion, and worker heartbeat. Optional or temporarily degraded provider capabilities may report degraded without making unrelated read surfaces unavailable, but workers must not claim work whose dependency gate is closed.

Health responses must remain status-only on public/application listeners. Detailed dependency diagnostics belong in protected operator logs or an authenticated operator surface, never anonymous health JSON.

### 11.5 Aspire and Deployment

#### 11.5.1 Preserve the Current Private Topology

`src/Event.ControlPlane.AppHost/Program.cs` already models the correct local dependency graph:

1. pinned Keycloak and PostgreSQL dependencies start;
2. the one-shot migration service waits for PostgreSQL;
3. the API waits for migration completion and Keycloak readiness;
4. Blazor waits for Keycloak and API;
5. application and management listeners remain distinct;
6. API JWT and Blazor OIDC clients remain distinct;
7. Data Protection, credentials, and BFF session stores use explicit persistent locations;
8. local partner machine binding must resolve to exactly one UUIDv7.

This is stronger and more product-specific than copying Event's broader public AppHost. Preserve it.

#### 11.5.2 Keep Migrations Out of API Startup

The dedicated migration service is a critical intentional difference from Event's API-startup migration behavior. `DatabaseMigrationWorker.cs`:

- waits for PostgreSQL with bounded retry;
- acquires a fixed PostgreSQL advisory lock;
- executes EF migrations once;
- reconciles the exact bootstrap partner machine identity;
- fails on active identity mismatch;
- releases the lock and connection in all terminal paths;
- exits nonzero on failure/interruption;
- stops after successful completion.

Do not move this work into API startup for superficial parity. A dedicated one-shot migrator gives production orchestration a clear gate, avoids several API replicas racing migrations, and keeps bootstrap reconciliation auditable.

Add executable tests for advisory-lock exclusivity, interrupted migration restart, mismatched partner identity, failed migration preventing API readiness, and successful no-op rerun. Test the orchestration contract rather than duplicating EF migration internals.

#### 11.5.3 Production Container Boundary

Preserve the production Compose controls:

- pinned runtime/build inputs and locked restore;
- non-root users;
- read-only root filesystems;
- dropped Linux capabilities;
- `no-new-privileges`;
- explicit writable volumes only for required protected state;
- internal management port;
- one-shot migrator dependency;
- no bundled production Keycloak, Event deployment, observability stack, backup platform, or reverse proxy.

The root development Compose file does not need every production hardening flag if it is not the deployment artifact. Verification should target `compose.production.yaml`, Dockerfiles, and deployment manifests that actually ship.

#### 11.5.4 Recovery Is a Coordinated State Set

The Control Plane cannot be restored safely from PostgreSQL alone. Recovery must coordinate:

- PostgreSQL data;
- API Data Protection keys and protected credential material;
- Blazor Data Protection keys and protected session tickets;
- configuration identifying provider endpoints and Keycloak authority/client identities;
- compatible application/schema versions.

The runbook should retain restrictive permissions, checksums, quarantine restore, schema/version validation, and post-restore reconciliation. A partial restore can make encrypted credentials unreadable, sessions invalid, or provider state ambiguous. Direct SQL edits are not a recovery mechanism.

Add a periodic recovery drill that restores this set into an isolated environment and proves: schema readiness, protected credential decryptability, expected ticket invalidation/preservation policy, provider reconciliation, worker gates, and no accidental provider mutation during validation.

#### 11.5.5 Configuration Validation

Production startup should continue to fail before network/provider mutation when required configuration is absent or inconsistent. Validate at least:

- exact OIDC/JWT authorities, audiences, client IDs, and allowed `azp` values;
- production HTTPS metadata requirement;
- bounded forwarded proxy networks;
- distinct human/partner/registration credentials and scopes;
- one valid bootstrap partner UUIDv7 binding;
- protected-store paths and safe permissions;
- required Coolify connections and management listener separation;
- Svix credentials/binding policy only when the product publication capability is enabled;
- worker poll, lease, retry, drain, and batch bounds;
- callback public-endpoint policy and secret-store availability.

Do not add a generic feature-flag platform. A small typed options validator per existing subsystem is sufficient.

### 11.6 Security and Authorization

The Control Plane is stronger than Event in several private-hosted concerns. Preserve these as intentional architecture:

- disjoint human bearer, partner-machine bearer, and registration-challenge authentication;
- exact issuer, audience, authorized-party, scope, and UUIDv7 partner binding;
- fail-closed application request authorizer selection;
- protected opaque BFF session references rather than browser tokens;
- persistent encrypted server tickets;
- serialized token refresh lease and compare-and-swap ticket rotation;
- fail-closed invalid/expired session cleanup;
- antiforgery-protected POST logout;
- HAL-only operator mutation affordances;
- exact tuple/action/time-bounded support grants with transactional evidence;
- provider clients with bounded same-authority transport and safe failure mapping;
- SSRF and DNS-rebinding defenses for partner callbacks;
- one-time secret issuance and purpose-specific protected storage;
- fixed-time secret comparisons inside Infrastructure;
- read-only provider reconciliation with exact ownership/provider identity;
- immutable bounded snapshots and closed drift codes;
- private/public repository dependency tests.

Cross-cutting security work should close enforcement gaps rather than replace these controls.

#### 11.6.1 Scope Is Persisted Authority, Not Ambient Input

Every background item must persist the authoritative owner and resource identities required to re-establish scope. Workers must load entities through scoped repositories/authorizers in a fresh scope. They must not trust a customer ID, partner ID, managed-instance ID, or provider resource ID copied from an unverified payload as authority.

For product webhooks, persist the verified binding and owner identity at materialization. For callbacks, continue checking subscription/delivery partner and customer equality immediately before send. For provisioning, continue loading exact operation/resource/provider references and reconciling unknown effects.

#### 11.6.2 Secrets and Sensitive Evidence

Never store or emit plaintext access tokens, refresh tokens, registration credentials, callback keys, Svix tokens, setup secrets, provider credentials, or decrypted secret values in:

- database columns not explicitly encrypted/protected;
- idempotency response bodies;
- audit descriptions;
- exception details;
- logs or trace tags;
- metrics labels;
- status/HAL resources;
- OpenAPI examples;
- product webhook/callback payloads;
- screenshots or browser storage.

One-time secret responses must never be replayed from ordinary idempotency records. The existing callback feature correctly replays the operation without replaying the secret. Apply the same pattern to any future Svix portal or secret-rotation surface.

#### 11.6.3 Support Grants

Support access must remain an augmentation of an authenticated human identity, never an alternate authentication scheme. The grant should continue to bind exact actor, target, allowed actions, reason/evidence, issue/expiry/revocation, and every use. HAL links should reflect the resulting server authorization; the client must not inspect support claims to synthesize actions.

Add negative tests for expired, revoked, wrong-target, wrong-action, wrong-actor, cross-customer, and concurrent revocation cases. Audit creation, use, denial, expiry, and revocation without exposing unnecessary support justification in metric labels or public responses.

#### 11.6.4 SSRF and Outbound HTTP

The callback sender demonstrates the required outbound pattern for user-configured destinations: HTTPS shape validation, DNS classification, connect-time re-resolution, all-address public requirement, no proxy/cookies/redirects, bounded timeout/headers/body, and safe error codes. Keep this implementation specific to user-configured callbacks.

Do not indiscriminately apply destination-URL SSRF logic to fixed-authority provider clients such as Svix or Coolify. Fixed provider clients should instead pin/configure the allowed authority, reject cross-authority redirects, bound requests/responses/timeouts, and avoid caller-controlled base URLs. The two trust models are different.

### 11.7 Persistence and Background Work

#### 11.7.1 Current Durability Is Strong

Direct source inspection verified:

- `ControlPlaneUnitOfWork` uses EF execution strategy and explicit transactions and supports nested transaction usage safely;
- provisioning operations persist attempts before remote work, heartbeat leases, execute provider calls outside database transactions, and commit success/failure afterward;
- `OperationLeaseManager` uses owner/expiry checks and optimistic concurrency to make competing claims safe;
- callback event creation persists one stable delivery and outbox pointer;
- callback processing claims outbox and delivery records, revalidates ownership/subscription state, sends outside transactions, and atomically records outcome;
- `OutboxMessage` enforces owner-protected completion/failure/dead-letter and bounded retry state;
- outbox/idempotency configurations enforce unique identities, claim consistency, retry bounds, and poll/expiry indexes;
- workers create fresh scopes, honor readiness, use stable process owners, validate poll/lease/retry/drain options, and distinguish stop from drain;
- generated contracts are checked for stale output and nondeterministic regeneration;
- provider ambiguity is handled through persisted references and reconciliation rather than name adoption.

Do not introduce another generic outbox, worker framework, transaction wrapper, or lease abstraction. Extend the existing conventions for any Svix publication entities.

#### 11.7.2 Claim Throughput Is an Optimization Question

Current claims select a due record and then save a concurrency-token change. Competing workers can race, but optimistic concurrency makes the losing claim return no work rather than double-owning the record. This is correct at current scale.

Only replace it with PostgreSQL `FOR UPDATE SKIP LOCKED`, an atomic update-returning statement, or another specialized claim query after measurements show contention, wasted retries, or claim latency. If changed, retain the aggregate lease invariants and add multi-worker database tests. Do not optimize from file size or theoretical throughput alone.

#### 11.7.3 Failure-Injection Matrix

Every durable remote workflow should be tested at these boundaries:

| Failure point | Required result |
|---|---|
| Before durable intent commit | No network call and no orphan work |
| After intent commit, before claim | Due work remains recoverable |
| After claim, before attempt start | Expired lease makes work reclaimable without consuming a remote attempt |
| After attempt start, before network | Retry evidence is consistent and bounded |
| During DNS/connect/send | Safe classified retry/permanent outcome; no raw transport data |
| Provider rejects deterministically | Nonretryable or bounded policy according to exact code |
| Provider returns retryable status | Bounded backoff and next-attempt evidence |
| Provider may accept, response lost | Ambiguous state and reconciliation before resend |
| Provider accepts, local commit fails | Same stable identity; reconcile before resend |
| Local outcome commits, worker crashes | Completed item is not sent again |
| Lease expires during slow call | Original worker cannot commit with lost ownership; reconciliation resolves effect |
| Cancellation/SIGTERM | Bounded cleanup/drain and recoverable persisted state |
| Retry ceiling reached | Dead letter plus operator-visible incident/remediation |
| Dependency readiness closes | Worker stops claiming new work |

#### 11.7.4 Explicit Ownership Instead of Event Tenant Filters

Control Plane intentionally does not use Event's tenant global query filters. It is a privileged fleet service that must perform cross-customer operations. This is an acceptable architectural difference only if repository specifications, request authorizers, background-item ownership fields, and cross-owner tests provide complete enforcement.

Do not add Event ambient tenant state or global query filters mechanically. Add executable repository/handler matrices proving that partner-machine and ordinary customer-scoped operations cannot read or mutate foreign customer/instance/deployment/callback/publication state, while explicit fleet/admin workflows can cross those boundaries only through authorized commands.

#### 11.7.5 Migration Governance

Applied migrations are immutable historical evidence. Add new migrations for every schema change. Keep downgrade guards when rollback would discard operational evidence. Generated migration/source hashes and architecture checks should distinguish an intentional new migration from edits to an applied one.

Product webhook migrations, if added, must include exact uniqueness, foreign-key ownership, payload/hash checks, claim/retry consistency, provider-link identity, and downgrade behavior. A downgrade that would erase unreconciled ambiguity or delivery evidence should fail rather than silently delete it.

### 11.8 Prioritized Cross-Cutting Non-Alignment Matrix

| ID | Priority | Finding | Evidence | Required action | Acceptance evidence |
|---|---|---|---|---|---|
| CROSS-001 | P0 | Product/domain webhook publication is absent | No Svix/product webhook source or package found | Decide concrete external event requirements; if required, implement one Svix-only durable path | Event catalog, exact-byte publication tests, provider integration tests |
| CROSS-002 | P0 | Event's Local/Composite provider machinery conflicts with the explicit private product constraint | User direction and public/self-hosted Event source | Record prohibited providers in architecture/tests and never import them | Architecture/source test rejects Local/Composite/runtime provider types |
| CROSS-003 | P0 | Provider acceptance can become ambiguous around network/commit boundaries | Event Svix ordering and Control Plane provider rules | Persist ambiguity and reconcile by stable identity before retry | Failure-injection tests around acceptance/link commit |
| CROSS-004 | P0 | Existing partner callbacks can be misclassified as product webhooks | Current specialized sender, delivery, secret, and API contracts | Preserve as separate protocol and document at-least-once replay identity | Contract docs/tests retain stable event ID and recipient dedupe requirement |
| CROSS-005 | P0 | Unsupported provider callbacks could tempt an unsigned approximation | Current capability-unavailable posture | Keep absent until verifiable provider authenticity exists | No anonymous/unsigned callback route; capability remains fail closed |
| CROSS-006 | P0 | Background authority must survive process/request boundaries | Existing persisted entities and fresh-scope workers | Persist exact owner/binding/resource authority for every new work item | Cross-owner worker and forged-payload tests |
| CROSS-007 | P0 | Recovery requires database plus protected key/session state | BFF/API protected stores and operations docs | Treat recovery as coordinated set and drill it | Isolated restore exercise with decryptability/readiness/reconciliation proof |
| CROSS-008 | P0 | Dedicated migration ordering is critical | AppHost and one-shot advisory-locked migrator | Preserve migrator; add orchestration/failure tests | API cannot become ready after failed migration; rerun is safe |
| CROSS-009 | P1 | Cross-cutting telemetry coverage may not yet prove all worker/provider outcomes | Service defaults and provider telemetry | Add only bounded missing worker/ambiguity/dead-letter metrics and traces | Metric cardinality tests and trace workflow evidence |
| CROSS-010 | P1 | Correlation across deferred work is not yet broadly evidenced | Synchronous and worker paths | Link background activities to persisted safe context | Trace test/diagnostic showing request-to-worker chain |
| CROSS-011 | P1 | Health checks must gate specific workers without over-failing unrelated API reads | Readiness and worker gates | Document/test dependency-to-worker gates and degraded behavior | Dependency outage integration tests |
| CROSS-012 | P1 | Product Svix credentials/bindings need exact ownership and one-time-secret policy | No current implementation | Use protected stores, exact external app identity, and no secret replay | Storage/log/idempotency canary tests |
| CROSS-013 | P1 | Specialized callback at-least-once semantics need explicit consumer guidance | Delivery tests and crash boundary | Document stable event dedupe requirement; never claim exactly once | Contract documentation and duplicate-delivery test |
| CROSS-014 | P1 | Current durable workflows need a common failure-injection matrix | Strong source, selected unit/integration tests | Add boundary tests per remote workflow, not a new framework | Before/during/after network and commit cases pass |
| CROSS-015 | P1 | Explicit ownership model lacks Event's automatic tenant-filter safety net | No global filters by design | Add repository/handler/worker cross-owner matrices | Foreign owner hidden/denied across all scoped features |
| CROSS-016 | P1 | Operational runbooks are documentation unless regularly exercised | Production operations docs | Automate or schedule migration, restore, drain, and reconciliation drills | Timestamped drill artifacts and pass/fail gates |
| CROSS-017 | P1 | Configuration validation must stay ahead of provider/network effects | Existing typed options and startup guards | Complete typed validators for security, stores, workers, providers, Svix if enabled | Invalid production configurations fail before network calls |
| CROSS-018 | P1 | Generated-contract determinism does not prove semantic compatibility | Double-generation script | Retain determinism and add endpoint/shape/security semantic invariants | Contract tests fail on breaking schema posture |
| CROSS-019 | P2 | Serilog versus Event OTel logging is an implementation difference, not a defect | Service-default comparison | Keep one log pipeline; ensure correlation/redaction and deploy-time sink | No duplicate logs; Loki/OTLP routing verified where deployed |
| CROSS-020 | P2 | Claim implementation may contend at future scale | Select-then-save optimistic claim | Measure before changing; optimize only with evidence | Claim latency/contention benchmark justifies any SQL specialization |
| CROSS-021 | P2 | Production hardening can drift from Docker/Compose documentation | Production Compose and Dockerfiles | Add executable manifest/container assertions | Non-root/read-only/cap-drop/management-port tests |
| CROSS-022 | P2 | Support-grant operational signals can leak cardinality or sensitive reasons | Support/audit model | Keep detailed evidence in audit, bounded outcomes in telemetry | Metrics/log tests reject target/reason as labels |
| CROSS-023 | P3 | Svix event-type catalog synchronization may be unnecessary | Event has it; private requirements unknown | Add only when managed catalog discovery is a real contract | Product requirement and integration test justify worker |
| CROSS-024 | P3 | A generalized provider plugin system is speculative | Single required provider | Do not build it | Architecture remains direct Svix implementation |

### 11.9 Exact Implementation Order

#### Phase CROSS-A: Lock the Protocol Boundaries

Before code changes, add an architecture decision or explicit section to `docs/ARCHITECTURE.md` defining:

- product/domain publication uses Svix only;
- partner onboarding callbacks remain the specialized HMAC protocol;
- provider callbacks remain unavailable without verifiable authenticity;
- Event Local/Composite/DryRun/Disabled/runtime provider machinery is prohibited;
- no generic provider plugin abstraction is planned.

Add architecture tests that reject forbidden provider type names/namespaces and ensure no private project references public runtime projects. This turns the user's constraint into executable governance.

#### Phase CROSS-B: Define the Product Event Contract

If product webhooks are required, define recipients, event names, schemas, subject identities, ownership, retention, portal/API requirements, and delivery status before installing Svix. Avoid emitting every internal state transition. External events are stable contracts, not a mirror of implementation details.

For each event specify:

- producer transition and transaction boundary;
- external consumer and owner;
- stable event name/version;
- subject ID and correlation identity;
- exact payload fields and sensitive-field exclusions;
- ordering and replay expectations;
- retention and deletion behavior;
- whether event publication failure affects the business transition;
- operator remediation and compatibility policy.

#### Phase CROSS-C: Add Svix-Only Persistence and Application Flow

Adapt Event's exact-byte/hash/frozen-plan ideas into private domain/application/persistence entities, but materialize exactly one Svix publication. Reuse current Control Plane transaction, lease, retry, worker-readiness, incident, and audit conventions. Do not introduce Event's provider resolver hierarchy.

Write RED tests first for exact canonical bytes, hash mismatch, invalid owner binding, duplicate event identity, inactive binding, immutable conflict, no network in transaction, and no dispatch before durable commit.

#### Phase CROSS-D: Implement Svix Gateway and Reconciliation

Use a fixed-authority, bounded provider client. Send stable event ID/idempotency identity and exact persisted bytes. Check synchronized links first. Implement explicit readback/reconciliation for ambiguous acceptance. Store only safe provider identity and classified error evidence.

Integration tests should use a controllable HTTP/provider double to simulate 401, 403, 404, 409, 429, 5xx, timeout before acceptance, timeout after acceptance, malformed response, response loss, and local commit failure.

#### Phase CROSS-E: Add Operator and HAL Surfaces

Only after the delivery model is correct, add operator APIs/UI for binding status, publication history, ambiguity, dead letters, retry/reconcile actions, and remediation. Every action must be server-authorized and HAL-advertised. Never show tokens, payload bodies by default, full destination/provider URLs, or raw provider responses.

Do not add Local/Composite mode selectors. The provider column may say Svix, but it is not a user-selectable mode.

#### Phase CROSS-F: Operationalize

Add bounded metrics/traces, dependency health, worker gates, alerts, dashboards, and runbooks. Exercise migration, backup/restore, provider outage, credential rotation, ambiguity reconciliation, dead-letter remediation, shutdown drain, and failover. Retain internal-only metrics and one authoritative logging pipeline.

### 11.10 Cross-Cutting Test Catalog

The minimum durable test catalog is:

| Area | Required tests |
|---|---|
| Protocol governance | Forbidden Local/Composite types absent; three protocols remain separate |
| Product event materialization | Exact bytes/hash, schema/version, owner/binding, stable ID, idempotent duplicate, immutable conflict |
| Svix gateway | Existing link short circuit, fixed authority, exact bytes, stable ID, retention, safe failure classification |
| Ambiguous acceptance | Provider accepted before response loss/commit failure; reconciliation before retry; no blind duplicate |
| Product worker | Fresh scope, readiness gate, lease ownership, heartbeat/loss, bounded retries, dead letter, shutdown drain |
| Partner callback sender | HMAC canonical input, key version, SSRF/DNS rebind, redirect/cookie/proxy disabled, bounded response |
| Partner callback delivery | at-least-once stable ID, crash recovery, expired claim, retry/dead letter, incident/audit, no secret leakage |
| Provider callback absence | No unsigned route; unsupported capability fails closed |
| Telemetry | Bounded tags, no IDs/URLs/headers/bodies/secrets; trace linkage across deferred work |
| Health/readiness | Status-only public output; worker dependency gates; internal metrics listener only |
| AppHost | Migration-before-API-before-Blazor ordering; distinct clients/stores; exact UUIDv7 partner binding |
| Migrator | Advisory lock, interrupted run, nonzero failure, safe rerun, identity mismatch, lock release |
| Containers | Non-root, read-only root, dropped capabilities, writable-volume allowlist, management-port boundary |
| Restore | Coordinated DB/key/session restore, schema readiness, decryptability, safe provider reconciliation |
| Security | Auth-scheme separation, support-grant boundaries, no secret canaries, exact owner scope |
| Persistence | Constraints, poll indexes, concurrency races, lease ownership, migration upgrade/downgrade guards |

### 11.11 Explicit Non-Recommendations

Do not:

- describe the current Control Plane as lacking Aspire, migrations, transactions, leases, outbox durability, callback delivery, or telemetry;
- replace the existing partner callback sender merely because Svix is required for product webhooks;
- call partner callback delivery exactly once;
- expose an unsigned provider webhook while waiting for provider authenticity support;
- copy Event Local, Composite, DryRun, Disabled, or runtime provider infrastructure;
- create a generic webhook provider plugin system;
- copy Event's public product event names;
- dispatch a webhook before the authoritative transition and exact payload are durable;
- retry an ambiguous provider effect blindly;
- use names, payload similarity, or URLs to adopt provider resources;
- send a network request inside a database transaction;
- trust a payload-supplied owner/tenant/customer/instance identity as authority;
- put IDs, URLs, payloads, secrets, reasons, or raw errors into metric labels;
- expose `/metrics` on the public application listener;
- run Serilog and OpenTelemetry log export in duplicate solely for parity;
- move migrations into API startup;
- bundle Keycloak, Event, telemetry, backup, or reverse-proxy infrastructure into production Compose without an explicit deployment requirement;
- restore PostgreSQL without compatible protected key/session state;
- edit applied migrations;
- replace correct optimistic claims with specialized SQL without measured contention;
- add a generic worker/outbox/transaction framework over the existing implementations; or
- make generated-client edits by hand.

### 11.12 Goalpost 5 Acceptance Criteria

The cross-cutting alignment work is complete only when:

- architecture and tests encode that product/domain publication is Svix-only;
- Event Local/Composite/DryRun/Disabled/runtime provider code is absent;
- partner onboarding callbacks remain explicitly separate or undergo a documented contract migration;
- callback documentation states at-least-once delivery and stable-event-ID deduplication;
- provider callback ingestion remains absent until authenticity can be verified;
- every product publication is durable before network dispatch;
- exact payload bytes and SHA-256 are persisted and verified;
- every publication binds an exact authorized owner and Svix application identity;
- stable event/provider idempotency identity survives every retry;
- ambiguous provider acceptance is reconciled before retry;
- retries are bounded and terminal failures create safe operator evidence;
- no payload, token, secret, signature, full URL, provider response body, or decrypted credential leaks to logs, metrics, traces, audit, status, idempotency, or browser state;
- background workers create fresh scopes, honor readiness, and enforce lease ownership;
- provider calls occur outside database transactions;
- cross-owner repository, handler, and worker tests pass;
- metrics remain low-cardinality and `/metrics` remains management-listener only;
- request-to-worker/provider traces are linkable without treating correlation as authority;
- migration remains a one-shot advisory-locked gate before API readiness;
- production images remain non-root/read-only-root compatible with restricted writable state;
- restore drills cover PostgreSQL plus API/BFF protected state;
- configuration errors fail before external side effects;
- generated contracts remain deterministic and semantically governed;
- public Event remains independent of private Control Plane; and
- no unrelated public/self-hosted infrastructure is copied for superficial parity.

## 12. Implementation Roadmap

This roadmap is dependency-ordered. It fixes present defects first, then adds executable governance, then strengthens UI contracts, browser evidence, operational proof, and maintainability. It deliberately does not schedule product-domain Svix implementation until a named consumer contract exists.

### 12.1 Phase 0: Restore Present Contract Integrity

#### 12.1.1 Make HAL mutation methods authoritative

**Reference behavior:**

- `../Event/src/Explore.API/Hateoas/HateoasLinkGenerator.cs`
- `../Event/src/Explore.API/Hateoas/RouteNames.cs`
- `../Event/src/Explore.Blazor.Client/Contracts/ControlPlane/ControlPlaneHal.cs`

**Current defect:**

- `src/Event.ControlPlane.API/Infrastructure/ControlPlaneMutationRelations.cs` hard-codes `POST`.
- `src/Event.ControlPlane.API/Customers/CustomerEndpointExtensions.cs` maps customer update as `PUT`.
- `src/Event.ControlPlane.Blazor/Services/FleetControlPlaneApiAdapter.cs` faithfully preserves the incorrect advertised method.

**Target change:**

1. Change the private mutation-link helper to accept the actual HTTP method or derive it from endpoint metadata.
2. Pass `PUT` for customer update and retain `POST` for all current `POST` mutations.
3. Keep the existing closed relation allowlist and startup mutation-registration validator.
4. Add a generated endpoint inventory assertion that every mutation relation's method equals its endpoint method.
5. Add a focused customer resource test asserting `Links["update"].Method == "PUT"`.
6. Regenerate and determinism-check the OpenAPI/client artifacts only if the generated contract changes.

**Proposed test ownership:**

- `tests/Event.ControlPlane.API.IntegrationTests/ControlPlaneEndpointContractTests.cs`
- Existing customer contract/feature tests where the resource representation is already constructed.

**Exit criteria:**

- Customer update advertises `PUT`.
- Every current mutation relation resolves to an endpoint with the same verb.
- Startup relation validation still rejects missing or unknown relations.
- Generated contracts remain deterministic.

#### 12.1.2 Resolve current production identity architecture drift

**Current evidence:**

- `Event.ControlPlane.Architecture.Tests` executed 31 tests; 16 passed and 15 failed.
- Every failure was in `ProductionIdentityConfigurationTests`.
- Failure groups cover realm defaults, AppHost/realm-fixture client and scope consistency, missing-realm provisioner guidance, and malformed/mismatched authority rejection.

**Target change:**

1. Reconcile the canonical production realm fixture, AppHost defaults, production configuration examples, and validation scripts.
2. Preserve separate human, partner-machine, registration-challenge, and Blazor OIDC clients.
3. Preserve exact audience, `azp`, scope, role, and UUIDv7 partner-binding validation.
4. Do not weaken tests or add compatibility aliases merely to make current drift pass.
5. Record the intended dedicated/shared realm mode in one authoritative production configuration source.

**Target territories:**

- `src/Event.ControlPlane.AppHost/`
- production identity configuration under the private repository
- Keycloak realm fixtures and validation scripts
- `tests/Event.ControlPlane.Architecture.Tests/ProductionIdentityConfigurationTests.cs`

**Exit criteria:**

- Architecture suite is green without suppressions.
- AppHost defaults, fixture clients, scopes, audiences, and validation guidance agree.
- Malformed and mismatched authorities still fail before network activity.

### 12.2 Phase 1: Make API Governance Executable

#### 12.2.1 Add one complete endpoint posture inventory

Create the proposed `tests/Event.ControlPlane.API.IntegrationTests/ControlPlaneEndpointContractTests.cs` and enumerate the actual `EndpointDataSource`. Correlate endpoint metadata with the generated OpenAPI document instead of maintaining a second handwritten route list.

For every API operation, assert:

- stable unique operation ID;
- route template and HTTP method;
- human bearer, partner-machine bearer, registration challenge, or documented public/platform posture;
- rate-limit policy;
- request-timeout policy;
- mutation relation for every write;
- idempotency/precondition/durable-operation posture for each mutation;
- expected RFC 7807 responses;
- generated OpenAPI presence and matching security scheme;
- sensitive response/schema treatment;
- owner/resource scope classification where applicable.

The current snapshot contains 74 generated API operations. The test must discover the current count and fail on unclassified additions; it must not hard-code 74 as a permanent product constant.

**Reference patterns:**

- `../Event/tests/Event.API.IntegrationTests/Features/ContractInvariantsTests.cs`
- `../Event/tests/Event.Architecture.Tests/EndpointClassificationArchitectureTests.cs`
- `../Event/src/Explore.API/OpenApi/OperationIdInvariantTransformer.cs`
- `../Event/src/Explore.API/OpenApi/EndpointClassificationTransformer.cs`

**Private adaptation:** keep minimal APIs and endpoint extension files. Add only the smallest metadata type needed for facts ASP.NET metadata cannot already express.

#### 12.2.2 Prove application authorization coverage

Create the proposed `tests/Event.ControlPlane.Architecture.Tests/AuthorizationCoverageArchitectureTests.cs`.

Discover every MediatR request and require exactly one of:

- implements `IAuthorizedRequest` and resolves to exactly one request authorizer;
- carries a narrowly named, documented unrestricted marker for a genuinely non-sensitive internal request; or
- belongs to the special registration-challenge flow and is covered by its dedicated contract rule.

The current inventory found 55 human-authorized request types and 18 partner-machine request types. These counts are evidence, not constants. The architecture test should discover current request types and fail when a new sensitive request accidentally bypasses `AuthorizationBehavior`.

Preserve the private behavior that rejects unauthenticated actors and missing or ambiguous authorizers. Do not copy Event's authorization attributes if the private interface/authorizer model remains clearer.

#### 12.2.3 Add the first risk-weighted HTTP-edge suites

**P0 suites:**

| Proposed test | Required evidence |
|---|---|
| `SupportGrantContractTests.cs` | Exact actor/resource/action/time tuple, cross-owner denial, revoke, expiry, bounded header handling, and audit evidence. |
| `SupportGrantFeatureTests.cs` | Grant creation/revocation rules, no privilege widening, transactional audit, and exact managed-instance/operation scope. |
| `ManagedInstanceRegistrationContractTests.cs` | Route/body ID equality, challenge header and OpenAPI scheme, rate/auth posture, same-receipt replay, and no duplicate credential persistence. |
| `EvidenceExportContractTests.cs` | Cross-owner denial, bounded NDJSON, cancellation, deterministic ordering, secret redaction, safe errors, and download headers. |
| Callback HTTP contract coverage | One-time secret in the first successful create/rotate response and omission on idempotent replay. |

Support-grant concepts already appear in application tests. These proposed suites add dedicated exhaustive feature and HTTP-boundary proof; they do not duplicate every existing assertion.

**P1 suites:**

- customer lifecycle and provisioning-profile preconditions;
- deployment preview/approval/provision/cancel and ambiguous provider effects;
- Coolify connection create/validate/rotate/disable/revoke and credential redaction;
- managed-instance adopt/bind/restart/redeploy/reconcile/registration-challenge lifecycle;
- cross-owner and wrong-resource denials for human, partner, and support-grant actors.

#### 12.2.4 Make workload policies identity-aware and explicit

Retain the current private policy set only where it reflects real workloads, then evolve toward small named categories:

- `HumanRead`
- `HumanWrite`
- `PartnerRead`
- `PartnerWrite`
- `RegistrationChallenge`
- `EvidenceExport`
- `ProviderControl`

Authenticate before applying policies that require actor identity. Use IP partitioning only for anonymous or pre-authentication surfaces. Keep RFC 7807 `429` responses and bounded `Retry-After` behavior.

Introduce timeout categories only from measured/provider constraints:

- lookup/read;
- mutation;
- provider operation;
- evidence export.

Do not import Event's entire public policy catalog.

#### 12.2.5 Complete strict JSON and problem-contract enforcement

Inventory every request DTO. Either apply global unknown-member rejection or enforce `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]` on every external input model, with documented exceptions only for real extension protocols.

Add representative real-endpoint tests for:

- unknown top-level and nested members;
- invalid enums and integer enum values;
- malformed JSON;
- validation grouping;
- authentication and authorization failures;
- concurrency conflict;
- timeout;
- provider transport failure;
- safe generic `500` without internal details.

### 12.3 Phase 2: Enforce HAL and UI Action Contracts

#### 12.3.1 Harden HAL link validation without creating client authorization

Adapt the behavioral intent of Event's `HasLinkForResource` into the private helper. The private UI should validate:

- relation exists;
- href is nonblank and parseable as a relative/private API target;
- advertised method matches the expected operation;
- required resource UUID appears as a complete route segment;
- nested operations identify the correct parent and child resources where both matter.

This remains defensive representation validation. The server remains the authorization authority, and missing/invalid links remove the action.

**Target files:**

- `src/Event.ControlPlane.Client/Contracts/ControlPlaneHal.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlaneLinkRelations.cs`
- action-rendering and dispatch methods in all six routed pages
- adapter link mapping tests

#### 12.3.2 Build a complete relation-to-page lifecycle ledger

For each relation, record producer endpoint, resource type, route, verb, UI page, render condition, dispatch-time recheck, confirmation, stale-result defense, authoritative reload, focus/announcement, and positive/negative tests.

Minimum page coverage:

- Overview: restart, redeploy, refresh status, issue registration challenge.
- Fleet: bootstrap and capacity policy.
- Customers: collection create.
- Customer detail: update, archive, restore.
- Connections: create, validate, rotate credential, disable, revoke, and discovery navigation.
- Deployments: create preview, repreview, latest revision, approve, provision, cancel.

Also inventory API relations not yet represented in UI, including managed-instance adoption/binding/registration completion/reconciliation, provisioning profiles, onboarding lifecycle, callback subscriptions, support grants, and operation cancellation. Classify each as intentionally API-only, missing operator workflow, or future scope. Do not create pages merely for parity.

#### 12.3.3 Standardize high-impact command completion

Use this flow where stale or destructive operations justify it:

1. Capture current route/resource identity and load generation.
2. Cancel superseded work where possible.
3. Reject stale results after every awaited boundary.
4. Recheck current HAL relation, verb, and resource target immediately before dispatch.
5. Treat typed confirmation as user intent only, never authorization.
6. Call the narrow feature service, not the generated client directly.
7. Map only safe bounded errors.
8. Reload the authoritative resource after mutation.
9. Move focus to the result and announce success politely or failure assertively.

Do not add generation counters to trivial pages that cannot race; preserve the smallest correct pattern per page.

#### 12.3.4 Add page action-dispatch tests

Create `ControlPlanePageActionDispatchTests.cs` in a durable UI test project. Assert that each rendered action invokes the correct service method with the current resource, revision/hash, and idempotency input. Include wrong-resource, stale-link, authority-removed-after-confirmation, and duplicate-click cases for high-impact commands.

Before retiring `Event.ControlPlane.Migration.CharacterizationTests`, move enduring route/page/HAL characterization tests to a durable Blazor client/component test owner.

### 12.4 Phase 3: Add Authenticated Browser Evidence

Create the proposed `tests/Event.ControlPlane.Blazor.E2ETests` project using Playwright and axe over the existing AppHost, PostgreSQL, Keycloak, API, and Blazor topology.

Keep the harness minimal:

- one operator-login helper;
- deterministic seeded operator/fleet data;
- screenshot and trace capture on failure;
- console error and failed-network capture;
- no product-code test hooks that bypass authentication or authorization.

#### 12.4.1 Shared-shell gates

- skip link receives focus and moves to `main#main-content`;
- semantic header/nav/main/aside structure;
- one visible H1 per route;
- visible keyboard focus and no keyboard trap outside active dialogs;
- signout remains POST + antiforgery;
- reconnect modal preserves the no-automatic-replay warning and behavior;
- no access token, refresh token, callback secret, credential, full provider URL, or raw provider body appears in DOM, storage, logs, screenshots, or traces.

#### 12.4.2 Route gates

Run all six canonical routes at 375, 768, and 1280 pixels:

| Route | Required runtime evidence |
|---|---|
| `/admin/instance` | Keyboard order, operation focus, selector/action collapse, long endpoint text, stale selection behavior. |
| `/admin/instance/fleet` | Bootstrap confirmation focus restore, form stack, metric/result focus, busy-state stability. |
| `/admin/instance/customers` | Create and pagination order, success/failure focus, mixed-direction names, empty/loading/error states. |
| `/admin/instance/customers/{id}` | Edit/archive/restore dialog trap and restore, wrapping, relation removal, no secret exposure. |
| `/admin/instance/connections` | Nested fieldset/action order, credential rotation focus, long host/team values, secret absence, narrow collapse. |
| `/admin/instance/deployments` | Keyboard table actions, modal restore, narrow overflow behavior, provider failure state, clean console/network. |

Execute axe checks and explicit scenarios for reduced motion, forced colors, mixed direction, high zoom/long text, unavailable API, and reconnect after a submitted mutation.

### 12.5 Phase 4: Convert Operational Guarantees into Drills

#### 12.5.1 Concurrent migration lock

Run two migration-service instances against the same disposable PostgreSQL database. Hold the first inside the advisory lock and assert the second blocks, does not apply concurrently, then proceeds or exits safely after release.

#### 12.5.2 Migration failure and readiness

Start the migrator against an unreachable or deliberately incompatible database. Assert:

- migration service exits nonzero;
- migration health records failure;
- API does not become ready or start serving protected routes;
- no partial bootstrap partner reconciliation is accepted.

#### 12.5.3 Generic lease reclaim

Use two claimers and a controllable clock, or kill/restart a worker after claim. Assert only one active owner, no early steal, reclaim after expiry, owner-protected heartbeat/release, and no split terminal state.

#### 12.5.4 Management listener isolation

In a real hosted process, assert `/metrics` returns `404` on the public application listener and `200` only on management port `9090`. Keep health responses status-only.

#### 12.5.5 End-to-end correlation

Inject `X-Correlation-ID`, trigger a durable operation, and assert the normalized value is linked through:

- response header;
- request log scope;
- persisted operation/outbox/audit evidence where correlation is stored;
- background-worker log scope;
- provider span and parent/link relationship.

Correlation is observability context, never authorization or idempotency authority.

#### 12.5.6 Coordinated restore

Automate a disposable-stack drill that backs up, wipes, and restores:

- PostgreSQL;
- API Data Protection keys and protected credential state;
- Blazor Data Protection keys and protected session-ticket state.

After restore, verify login/session behavior, callback replay/deduplication, credential access/revocation, worker recovery, audit continuity, and checksum/permission requirements. Also prove a partial restore fails closed rather than silently orphaning protected state.

### 12.6 Phase 5: Consolidate Maintainability and Design Governance

#### 12.6.1 Unify MudTheme and CSS token authority

Keep `DESIGN.md` values unchanged. Extract the inline `MudTheme` palette/typography/radius values from `ControlPlaneLayout.razor` into one small private theme source such as `Theming/ControlPlaneTheme.cs`. Add a test that the C# theme and canonical CSS/design values do not drift.

Do not import Event's palette, public typography hierarchy, marketing surfaces, or consumer navigation.

#### 12.6.2 Keep the current CSS architecture until evidence requires more

The current one-file shell token system plus isolated component CSS is coherent for the current surface. Do not introduce Event's full six-layer CSS architecture solely for parity. Adopt layers only if measurable override collisions or global growth justify migration.

Move project-owned child styling out of the Connections page's parent `::deep` rules and into the owning row component or explicit child classes. Retain scoped `::deep` only for direct third-party internals.

#### 12.6.3 Split large files only along existing product boundaries

If `FleetControlPlaneApiAdapter.cs`, endpoint extension files, or the consolidated repository file obstruct review/testing, split them by already-existing feature service boundaries. Do not introduce generic repository, transport, factory, or provider abstractions merely to reduce line count.

#### 12.6.4 Preserve intentional private architecture

Retain:

- Interactive Server hosting;
- protected persistent opaque tickets;
- refresh lease and compare-and-swap rotation;
- server-only bearer forwarding;
- antiforgery-protected signout and browser mutations;
- no automatic mutation replay after reconnect;
- dedicated migration service;
- explicit owner-scoped repositories/authorizers instead of Event tenant ambient state;
- specialized partner callback protocol;
- internal-only metrics;
- private fleet-console visual identity.

### 12.7 Deferred Decision Gate: Product-Domain Svix Publication

Do not create Svix packages, schemas, aggregates, workers, credentials, portal endpoints, or operator pages until an approved contract names:

- recipient/security context;
- event catalog and semantic versions;
- exact payload schemas and compatibility policy;
- owner and Svix application identity;
- retention and deletion policy;
- delivery SLO and retry/dead-letter policy;
- recipient deduplication contract;
- portal/event-type requirements;
- operator support and evidence requirements.

If that gate opens, implement one Svix-only path adapted from Event's exact-byte/hash/frozen-plan/provider-link patterns. Persist durable authority and evidence before network dispatch. Use stable Svix idempotency within its documented window, preserve recipient deduplication through stable webhook IDs, and design explicit reconciliation for ambiguous acceptance using only supported APIs. Never infer exactly-once delivery or indefinite provider readback.

The future implementation must not include Local, Composite, DryRun, Disabled, runtime provider selection, a generic provider plugin interface, or compatibility shims for those modes.

### 12.8 Dependency Summary

| Phase | Depends on | Unlocks |
|---|---|---|
| Phase 0 | Current source | Trustworthy HAL contract and green production identity governance. |
| Phase 1 | Phase 0 contract truth | Complete endpoint/authority/workload governance and risk-weighted HTTP evidence. |
| Phase 2 | Phase 0 HAL fix and Phase 1 inventory | Correct UI action authority, lifecycle matrices, and dispatch proof. |
| Phase 3 | Stable host/routes and Phase 2 action semantics | Real-browser accessibility, responsiveness, reconnect, and secret-absence proof. |
| Phase 4 | Stable runtime and focused fixtures | Executable operational confidence and retained drill artifacts. |
| Phase 5 | Earlier behavior locked by tests | Safe cleanup without architectural regression. |
| Svix gate | Approved external contract | A single provider-specific publication capability, if product-required. |

## 13. Verification Plan

Verification is divided into report integrity, current repository health, and future phase exit evidence. A green build alone is insufficient, and existing concurrent failures must not be attributed to report-only changes.

### 13.1 Report Integrity Gates

- Every existing source path must resolve in Event or Control Plane.
- Every not-yet-existing target must be explicitly labeled proposed.
- Every mandatory finding must cite direct source, test, executed verification, or primary external documentation.
- Every copied/adapted public source must preserve AGPL provenance and obey the private/public boundary.
- Generated `.g.cs` files and checked-in schemas must never be edited manually.
- No recommendation may introduce Local, Composite, DryRun, Disabled, runtime provider selection, or generic webhook-provider machinery.
- No UI action may use local roles/claims as authority; HAL relation presence and valid server representation remain authoritative.
- No recommendation may make public Event depend on private Control Plane.
- Markdown links, headings, anchors, repository-relative references, and ABOUTME headers must pass repository documentation checks.
- The report must distinguish present defect, missing proof, optional optimization, deferred product decision, and intentional exception.

### 13.2 Current Verification Snapshot

The convergence preflight executed both a repository build and the focused architecture suite.

The Release build succeeded:

```bash
dotnet build --configuration Release --verbosity quiet
```

Result: zero warnings and zero errors in the observed Control Plane working tree. This proves compile health only; it does not override the architecture-test failures below.

Five focused test suites also passed in the same snapshot:

| Suite | Result |
|---|---|
| `Event.ControlPlane.API.IntegrationTests` | 19/19 passed |
| `Event.ControlPlane.Application.UnitTests` | 69/69 passed |
| `Event.ControlPlane.Blazor.IntegrationTests` | 41/41 passed |
| `Event.ControlPlane.Infrastructure.IntegrationTests` | 37/37 passed |
| `Event.ControlPlane.Migration.CharacterizationTests` | 23/23 passed |

These 189 passing tests corroborate existing application behavior, API contracts, private-host security, client transport, infrastructure/callback behavior, and migration characterization. They do not substitute for the all-endpoint inventory, complete HAL lifecycle matrix, authenticated browser evidence, or product-domain Svix tests if the deferred product-event decision gate opens.

The focused architecture command was:

```bash
dotnet test tests/Event.ControlPlane.Architecture.Tests/Event.ControlPlane.Architecture.Tests.csproj --configuration Release --verbosity quiet
```

At the 2026-07-14 working-tree snapshot, 16 of 31 tests passed and 15 failed. The failures are concentrated in `ProductionIdentityConfigurationTests` and report production realm, client-ID, provisioner-guidance, and malformed-authority validation drift. The report-only changes do not modify those implementation, configuration, or test files. The final verification rerun matched the preflight exactly: 16 passed and the same 15 production-identity tests failed. This result is not a report-induced regression and must not be treated as green.

The generated-contract checker was intentionally not executed during final verification. `scripts/check-generated-contracts.sh` regenerates files in place, and all three artifacts it owns were untracked concurrent-worktree files at verification time:

- `src/Event.ControlPlane.API/schemas/openapi.json`
- `src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs`
- `src/Event.ControlPlane.Infrastructure/Coolify/Generated/CoolifyApiClient.g.cs`

Running the checker could have overwritten another agent's work. Run it after those artifacts are owned or committed by the active implementation workstream.

### 13.3 Final Report Verification Commands

Run from `/home/amir/ISLAMU/Github/Event-Control-Plane`:

```bash
dotnet build --configuration Release --verbosity quiet
dotnet test tests/Event.ControlPlane.API.IntegrationTests/Event.ControlPlane.API.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test tests/Event.ControlPlane.Application.UnitTests/Event.ControlPlane.Application.UnitTests.csproj --configuration Release --verbosity quiet
dotnet test tests/Event.ControlPlane.Blazor.IntegrationTests/Event.ControlPlane.Blazor.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test tests/Event.ControlPlane.Infrastructure.IntegrationTests/Event.ControlPlane.Infrastructure.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test tests/Event.ControlPlane.Migration.CharacterizationTests/Event.ControlPlane.Migration.CharacterizationTests.csproj --configuration Release --verbosity quiet
dotnet test tests/Event.ControlPlane.Architecture.Tests/Event.ControlPlane.Architecture.Tests.csproj --configuration Release --verbosity quiet
```

Run repository-provided contract/document checks where they do not modify unrelated concurrent work:

```bash
./scripts/check-generated-contracts.sh
```

Use the repository's canonical documentation/architecture check command if available. Do not use solution-level `dotnet test`; run each project explicitly.

### 13.4 Future Phase Exit Evidence

| Phase | Required evidence |
|---|---|
| 0 | HAL method inventory green; customer update advertises PUT; architecture suite green without weakened identity tests. |
| 1 | Complete endpoint posture and authorization inventory; P0 HTTP suites green; cross-owner matrices green; generated contracts deterministic and semantically valid. |
| 2 | Every rendered relation has positive/negative, method/target, stale, confirmation, dispatch, reload, focus, and safe-error evidence appropriate to its risk. |
| 3 | Authenticated Playwright/axe matrix green on six routes at 375/768/1280, with reduced-motion, forced-colors, mixed-direction, reconnect, visual artifacts, and no secret leakage. |
| 4 | Retained migration contention/failure, lease reclaim, dual-port metrics, correlation, and coordinated-restore drill artifacts. |
| 5 | Durable test ownership, theme/token parity, CSS-boundary cleanup, and feature-boundary splits without behavior regressions. |
| Svix gate | Approved consumer contract plus exact-byte/hash/idempotency/reconciliation/retention/recipient-dedupe tests; no prohibited provider machinery. |

### 13.5 Residual Risk Reporting

If any final command fails, report:

- exact command;
- total/passed/failed/skipped counts;
- failing test class or build target;
- whether the changed report/journal files could affect it;
- whether the failure pre-existed in the earlier snapshot;
- whether concurrent work changed the result.

Never collapse compile health, architecture-contract health, runtime-drill evidence, and browser evidence into one “green” claim.

## 14. Evidence and Expansion Log

Detailed observation IDs, claim IDs, contradictions, proof decisions, and wave digests are maintained under:

`/.omo/ulw-research/20260714-000533/`

### 14.1 Research Coverage

- Three research waves completed: one broad source wave and two mandatory expansion waves.
- Wave 1 mapped Event API, private API, Event Blazor, private Blazor, security, persistence, operations, tests, and webhook boundaries.
- Wave 2 exhaustively inventoried endpoint authority, HAL relations, product-event demand/history, runtime evidence, and official Svix guarantees.
- Wave 3 closed mutation-route integrity, registration authority, operational drills, authenticated browser evidence, and risk-weighted HTTP test priorities.
- Worker results that confused repositories, relied on stale documentation, or failed without evidence were excluded or superseded by direct source/test inspection.
- Wave 3 produced no unchecked research lead. Remaining items are implementation, tests, browser execution, or operational drills.

### 14.2 Evidence Ledger

The journal contains:

- `intent-diff.md`: five expected-truth rows and closure status.
- `claim-graph.md`: supported/refuted/deferred claims and report locations.
- `observation-manifest.md`: 39 observations with source, time, independence, and contamination notes.
- `verification-economics.md`: proof cost, error cost, outcome, and residual risk.
- `cause-disappearance.md`: stale hypotheses replaced by narrower root causes.
- `expansion-log.md`: all waves, leads, deduplication, exclusions, and convergence.
- direct Wave 1 digests;
- five Wave 2 digests;
- four Wave 3 digests;
- `verify-control-plane-architecture.md`: build/test snapshot and architecture failure record.

### 14.3 Major Contradictions Resolved

| Initial or intermediate claim | Resolution |
|---|---|
| Control Plane barely uses Event API conventions. | Refuted as a wholesale claim. Architecture and many controls exist; enforcement breadth is the real gap. |
| Private Blazor should be replaced by Event UI. | Refuted. Preserve private host/session/design; adapt Event HAL/state/accessibility/test patterns. |
| Partner callbacks should become Svix. | Refuted absent an explicit migration decision. They are a specialized, tested at-least-once protocol. |
| Missing Svix code is a current product defect. | Refuted for the current evidence snapshot because no product-event consumer contract exists. |
| Every mutation may advertise the wrong verb. | Narrowed to the single customer-update PUT mismatch. |
| Registration completion is unauthenticated. | Refuted. One-time registration challenge is the authentication method; missing evidence is at the HTTP contract layer. |
| Runbook/source mechanisms prove operations end to end. | Refuted. Six specific executable drills remain. |
| Existing UI tests prove browser behavior. | Refuted. A real authenticated browser layer remains absent. |

### 14.4 Residual Evidence Gaps

The report does not claim current proof for:

- green production identity architecture tests;
- all-route endpoint posture and ownership behavior;
- complete HAL method/href/resource lifecycle behavior;
- authenticated browser accessibility and visual behavior;
- concurrent migration/failure behavior;
- coordinated restore;
- generic lease reclaim;
- management-port runtime isolation;
- end-to-end request-to-worker/provider tracing;
- product-domain Svix behavior, because the feature and consumer contract do not exist.

These are roadmap items with explicit evidence gates, not unresolved research questions.

## 15. Resolved Decisions

### 15.1 API architecture

Keep the private minimal-API endpoint-extension architecture. Do not rewrite to MVC. Align behavior through endpoint metadata, stable operation IDs, RFC 7807, request-authorizer inventory, owner matrices, method-correct HAL, workload policies, generated-contract semantics, and executable tests.

### 15.2 Application and persistence

Keep private entity repositories, unit of work, operation leases, application-managed idempotency, outbox/callback durability, and explicit ownership. Do not import Event tenant ambient state or generic repository infrastructure. Add complete ownership and failure evidence around the existing model.

### 15.3 Blazor host and transport

Keep Interactive Server, protected persisted opaque tickets, refresh lease/CAS rotation, server-only bearer forwarding, antiforgery, and no-replay reconnect. Do not import Event YARP, InteractiveAuto, WASM, or public-site BFF composition without a measured need.

### 15.4 MudBlazor and visual design

Substantially adapt Event's wrapper anatomy, HAL action semantics, stale-state handling, focus/announcement behavior, responsive component patterns, and test strategy. Preserve the private mineral/neutral/green fleet-console identity, geometry, typography, and restrained surfaces from `DESIGN.md`. Do not clone Event's public visual language.

### 15.5 HAL authority

HAL relations remain the sole UI action authority. Local roles or claims may not gate mutation affordances. The client should defensively validate relation, href, method, and intended resource before dispatch, then recheck after confirmation and reload authoritative state after mutation.

### 15.6 Partner callbacks

Keep the current specialized partner onboarding callback protocol. Its HMAC signing, exact owner binding, one-time protected secrets, SSRF/DNS-rebinding defenses, durable lease/outbox/retry/dead-letter/incident/audit flow, and stable event ID are valid. Document at-least-once behavior and recipient deduplication honestly.

### 15.7 Provider callbacks

Keep authenticated provider callback ingestion unavailable until the provider exposes a verifiable authenticity contract. Do not create an unsigned or best-effort endpoint.

### 15.8 Product-domain webhooks

Do not implement product-domain publication now. No named consumer contract exists. If one is approved, Svix is the sole provider; persist exact bytes/hash and durable authority before dispatch, use documented idempotency narrowly, require recipient deduplication, reconcile ambiguity before retry, and prohibit all Local/Composite/generic provider machinery.

### 15.9 Observability and operations

Keep low-cardinality metrics/traces, Serilog as the log pipeline, management-only Prometheus, status-only health, dedicated advisory-locked migration service, non-root/read-only production hardening, and coordinated protected-state recovery model. Add executable drills instead of replacing the architecture.

### 15.10 Testing strategy

Use generated inventories for broad posture and deep risk-weighted tests for authority, ownership, secrets, irreversibility, and provider effects. Add a separate authenticated browser layer and operational drills. Do not produce shallow handwritten duplicates for every route.

### 15.11 Provenance and repository boundary

Private Control Plane may adapt approved public Event code with preserved AGPL provenance. Public Event must never reference private Control Plane. Generated contracts remain generated and checked for staleness/determinism.

### 15.12 Final answer to the opening concern

Control Plane does not need a wholesale Event API or Blazor transplant. It needs the mature enforcement layers Event demonstrates: exhaustive endpoint posture, method-correct and resource-correct HAL, risk-complete ownership tests, lifecycle/action matrices, browser accessibility evidence, and operational drills. The private repository's BFF, identity separation, persistence, worker durability, callback security, deployment topology, and fleet-console design should be retained and hardened rather than replaced.

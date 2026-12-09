<!-- ABOUTME: Describes the private Control Plane architecture boundary before source import. -->
<!-- ABOUTME: Keeps public Event self-hostability separate from private operator tooling. -->

# Architecture

Last Updated: 2026-07-20 Europe/Brussels

## Boundary

ISLAMU Control Plane is private operator tooling for the ISLAMU self-hosted software family. ISLAMU Event is the first supported product module; ISLAMU Asset and future approved products follow as bounded product modules. Each public product repository remains independently self-hostable and must not depend on private Control Plane code.

## Source ownership

The approved technical move imported these former public projects into this repository:

- `/home/amir/ISLAMU/Github/Event/Event.ControlPlane.Blazor`
- `/home/amir/ISLAMU/Github/Event/Event.ControlPlane.Client`

The public source directories have been removed after hash/provenance verification. The public repository retains `Event.Web.BffHosting` as a reusable core BFF library, but this repository has no project or package dependency on it.

## Imported project shape

`Event.ControlPlane.Blazor` is the sole private Blazor web host. It references the private client Razor class library and private service defaults; public Event implementation projects are outside its build graph.

`Event.ControlPlane.Client` remains a host-neutral Razor class library for shared components and contracts.

## Private BFF and fleet shell

The Blazor host is Interactive Server only. Its confidential OIDC access, refresh, and identity tokens remain inside Data Protection encrypted authentication tickets on the shared BFF session volume; the browser receives only the protected opaque session key cookie. Direct typed API clients obtain a server-held bearer token through `UserAccessTokenHandler`; there is no browser token projection, generic YARP route, or cookie forwarding to the API.

Refresh starts two minutes before access-token expiry. One exclusive-create lease file per opaque session serializes refresh across replicas on the shared session volume. The lease carries only a UUIDv7 owner and bounded expiry, stale leases are recovered, and a protected ticket-version compare-and-swap rejects late refresh results. Successful rotation atomically replaces tokens and token expiry. Invalid grants and malformed or incomplete successful token responses delete the session; transient provider failure forwards no bearer token. Logout captures the server ticket, attempts bounded metadata-driven refresh-token revocation and Keycloak end-session, then removes the local ticket and lease regardless of provider availability.

Cookie administrator authority is revalidated against the private API at a fixed five-minute bound, not on every render or remote request. A due validation refreshes the server-held access token through the same session service, re-reads the latest ticket under its lease, removes every existing administrator claim before lookup, and compare-and-swap persists the verified replacement. API or identity outage persists no administrator authority, and a stale concurrent ticket cannot restore an older privilege set. Blazor liveness remains process-only; readiness independently requires OIDC discovery, the downstream API, Data Protection key storage, a protected ticket write/read/delete round trip, and a host that has not begun stopping.

The fleet shell has one main landmark, a skip link, route-heading focus, bounded live result regions, exact-phrase confirmations for high-impact HAL-advertised commands, and a root correlation-only error boundary that recovers on navigation. Circuit reconnection never replays a mutation. It explicitly warns that an in-flight result may be unknown and requires a manual reload followed by resource refresh before retry.

The one active `PartnerAccount` owns finite operational capacity and a monotonic revision. Customer lifecycle, onboarding, profile creation, managed-instance adoption, and operation scheduling serialize count-and-write decisions with one partner-scoped PostgreSQL advisory transaction lock. Dedicated onboarding reserves instance capacity through its durable active root operation and order link before an instance exists; worker materialization swaps that reservation for the pending managed instance atomically under the same lock. Active-operation ceilings count logical root workflows, excluding a deployment child only through its exact order/active-parent linkage, so a dedicated coordinator and its internal provider operation consume one slot. Capacity is private hosting safety policy; it does not reuse or reinterpret Event tenant plan quotas. Archived customers remain attributable and readable but fail closed for new work.

Audit evidence carries required partner attribution plus exact customer/deployment attribution when applicable. Commercial attribution carries the same required partner boundary and a unique append-only `(partner, fact_key)` identity; the older deployment/type/reference/time index is lookup-only. Deployment remains optional only for a legitimately deploymentless adopted instance. Dedicated completion, adoption, and tenant-binding completion produce idempotent facts without monetary calculations. The migration derives historical ownership only from one provable partner and typed local resource relationships, aborting on ambiguity or inconsistent ownership. Fleet and customer summary reads join only bounded local hosting evidence; they do not read Event users, events, content, or tenant business payloads.

## Generated source

`Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs` remains a generated migration artifact until the private OpenAPI client replacement is complete. Review it as generated source, never as hand-authored application code.

## Keycloak ownership

The AppHost realm import is an isolated development fixture named `ISLAMU-Control-Plane-Admin-realm.json`, matching Keycloak's required `<realm>-realm.json` import convention. It contains only the three private clients, one test user, localhost callbacks, and development-only credentials. Production deployments must not import it.

For a managed Event deployment that already owns an `ISLAMU-Control-Plane-Admin` realm, `docker/keycloak/provision-control-plane-client.sh` applies a private additive extension after the core realm exists. The three client IDs are protocol constants, not deployment inputs: bearer-only API audience `event-control-plane-api`, confidential Authorization Code plus S256 PKCE BFF `islamu-event-control-plane`, and confidential service-account partner client `event-control-plane-partner-automation`. Human direct grants are disabled. Reconciliation removes inherited scopes before attaching exactly `openid`, `profile`, `email`, `control-plane.roles`, and `control-plane.operator` to the BFF, exactly the four private onboarding/customer scopes to the partner client, and an explicit `oidc-sub-mapper` to the BFF so Keycloak 26 access tokens retain the same stable subject as the identity token. Each partner client carries a provisioned UUIDv7 `partner_account_id` claim and cannot use human, Event-directional, or Coolify credentials. The extension never creates a realm, deletes resources, or assigns the operator role to users.

Managed and external Keycloak topologies use the same product contract. The deployment owner may operate Keycloak beside a managed Event installation or as separately managed infrastructure, but the dedicated realm name, three fixed clients, exact scopes/mappers, stable subject, redirect origins, MFA responsibility, and additive provisioning behavior do not change. Topology changes network ownership and recovery procedures, not Control Plane authentication or private operator authority.

The initialization deployment secret enters the API as `ControlPlaneInitialization:DeploymentSecret`, is encrypted on first use with the API Data Protection key ring into the protected credential volume, and is never stored in PostgreSQL. Runtime rotation atomically replaces that fixed ciphertext while initialization is open. The protected value survives process restarts and is not reset from the original deployment input.

`Event.ControlPlane.PlatformDependencies.IntegrationTests` starts the AppHost in `PlatformDependenciesOnly` mode, which constructs isolated Keycloak, PostgreSQL, and digest-pinned Cerbos validation/PDP resources but no migration, API, or Blazor resource. The test drives a real confidential Authorization Code plus S256 PKCE login through the production Blazor OIDC handler, validates real signed tokens through the production API JWT handlers, exercises private operator/bootstrap transactions against PostgreSQL, and evaluates the production authorization client against the approved policy bundle. This test topology adds no authentication or decision substitute and no supported runtime mode.

The same project also starts the normal AppHost graph serially. A scoped Npgsql migration SQL generator repairs only the historical `client_onboarding_dedicated_previews` create-table operation whose named check referenced the omitted `deployment_revision` column; the applied migration source remains unchanged. The normal graph proves migrations complete before API, Keycloak/Cerbos/Svix endpoint addresses come from Aspire endpoint references rather than fixed host ports, API and Blazor liveness become discoverable, and readiness verifies the exact Cerbos bundle. With no external Coolify connector configured, readiness is intentionally `Degraded` rather than falsely healthy. Stopping Svix keeps liveness and aggregate readiness at `200 Degraded`, closes the webhook worker's claim gate, and leaves canonical publications queued; restarting Svix resumes claims in the same process. AppHost never provisions or fakes Coolify; an opt-in Infrastructure test probes a deployment-owned external endpoint through the production encrypted connector credential path.

## Authorization catalog

`ControlPlaneAuthorizationCatalog` is the closed provider-neutral inventory for fine-grained authorization. Every protected MediatR request and the registration-challenge command appears exactly once with a stable resource kind, action, authority classification, and bounded principal/resource attribute requirements. Direct initialization operations are explicit bootstrap entries, and the empty unrestricted-request set is explicit rather than inferred. Mutation entries also carry their HAL relation, so startup rejects drift between the Application catalog and the API mutation registry before serving requests. The catalog contains no Cerbos SDK or transport type.

`AuthorizationBehavior` is the sole request-decision path. It requires exact catalog classification, maps the enriched actor and owner-scoped resource facts, and invokes `ICerbosDecisionClient` once. Deny and unavailable remain distinct, missing/wrong-owner facts remain not-found before policy, and no local or Keycloak-role fallback exists. The previous per-request registrations, generic authorizer/decision contracts, human and partner decision classes, and scope-based onboarding affordance helper were deleted after real-provider parity.

`ICerbosDecisionClient` is the only provider-named Application port. Its private principal, resource, action, attribute, single-check, and correlated batch-check records distinguish allow, deny, and unavailable outcomes without exposing an SDK or transport type. Infrastructure supplies exactly one runtime implementation through the official Cerbos SDK with bounded timeout/cancellation and no allow cache. There is no provider selector, factory, local/null implementation, or fallback.

`CerbosAuthorizationContextMapper` maps only the attribute flags declared by the catalog. Enriched human or machine actor facts become a stable subject principal with bounded, trimmed, deduplicated, ordinally sorted roles and scopes plus normalized operator status, support-grant, and partner identifiers. Fixed private operator assignments remain the human policy roles; enrollment, partner-machine, registration-challenge, and bootstrap classifications each map to one stable non-operator policy role. One open-generic provider-neutral contributor delegates to a typed resolver whose exact request coverage is validated against the catalog at startup. The resolver uses existing owner-scoped repositories to load real resource, partner, customer, and lifecycle facts; it does not use reflection, invent workspace membership, or call Cerbos. Missing and wrong-owner resources remain not-found before policy.

HAL mutation affordances use the same catalog entries and actions as request enforcement. API resource builders attach non-serialized candidates to mutation links, and one route-group endpoint filter traverses each bounded response graph, deduplicates equivalent checks, invokes correlated `CheckResources` batches of at most 100 items, and materializes only allowed mutations. Self and read links remain visible. Invalid or incomplete resource facts, incomplete provider results, or provider unavailability remove all mutation links and return stable HTTP 503; the UI remains link-only authority. The real provider suite derives its matrix from every current mutation catalog entry and proves both allow and deny outcomes rather than freezing a second count.

Authorization failures preserve protocol meaning at the API boundary: missing or wrong-owner facts are 404, policy denial of an existing resource is 403, and provider inability is 503 `authorization_service_unavailable`. Cerbos readiness submits one fixed non-sensitive expected-allow decision against the configured bundle version. Allow proves that exact version is loaded; deny, unavailable, or unexpected failure is unhealthy. Readiness exposes only expected/verified-loaded release identifiers and coarse status, never endpoint, request, policy body, exception, local decision, or Keycloak-role fallback.

The private policy source is one immutable repository under `policies/cerbos/`: resource policies cover the exact closed catalog, and one derived-role definition centralizes authenticated Active operator prerequisites. Owner-only operator administration, bounded Administrator and OperationsEngineer authority, read-only Auditor access, active projected support grants, partner scope and owner matching, registration challenges, and open-only bootstrap mutations are explicit. Owner-scoped queries and Domain lifecycle invariants still execute before policy evaluation; policies do not fabricate facts they do not receive. `BUNDLE_VERSION` and every resource policy currently identify release `20260715_1`; the client selects that version on every request. `CerbosPolicyTests` pins Cerbos by digest and runs compile plus the positive/negative policy decisions before activation. AppHost and Compose run the same digest, configuration, and read-only policy directory behind a one-shot validation gate, with disk watching and the Admin API disabled. Managed or external Cerbos must deploy those identical release artifacts; topology changes ownership/networking, not policy source. There is no runtime editor or alternate policy source.

The real Cerbos parity path covers every fixed application role, every current mutation catalog entry with allow and deny decisions, lifecycle and support-grant boundaries, registration/bootstrap machine classifications, and a real cross-owner repository lookup that returns not-found before policy. It stops the live PDP after a successful decision to prove the same client returns unavailable without a cached allow, then restarts the PDP and proves recovery without restarting the process. The SDK adapter assigns a unique wire resource ID per resource kind and merges compatible fact subsets for multiple actions on one resource, preventing cross-kind response collisions or first-action attribute loss; private resource identity remains available in bounded attributes.

## Outbound webhook contract

`ControlPlaneWebhookEventCatalog` freezes exactly ten external onboarding events from durable `ClientOnboardingOrderEvent` triggers; `Created` remains internal, and backup, upgrade, and health events remain excluded. Each entry declares the business owner, partner-automation recipient, schema version, additive-only compatibility policy, and executable payload example. The strongly typed envelope contains stable event/type/version/time, partner/customer scope, bounded correlation, and minimal typed `data`; it has no extension dictionary or transport/provider field. Business IDs and relative status URLs live only in `data`, while secrets, tokens, provider responses, contact data, external references, request bodies, and transport delivery identity are prohibited. Detailed state remains behind authenticated owner-scoped API reads. [`WEBHOOK_EVENTS.md`](WEBHOOK_EVENTS.md) is the reviewable schema companion.

The durable Domain event remains the authority for publication identity and occurrence. `OutboundWebhookPublication` uses that UUIDv7 event ID as its publication identity and stores only partner/customer and business-owner scope, deterministic idempotency key, event type/schema, exact payload SHA-256/length, claim/attempt timing, bounded failure evidence, and opaque provider application/message references. Its explicit `Pending`, `Claimed`, `RetryScheduled`, `Ambiguous`, `Published`, and `DeadLettered` states recover expired leases, preserve the same identity through ambiguous acceptance, and make published or dead-letter evidence idempotent and immutable. Its public Domain surface exposes no payload bytes, endpoint URL, signing secret, API credential, or provider response body.

Persistence stores the exact canonical UTF-8 bytes in a private shadow `bytea` column beside the aggregate. PostgreSQL checks the stored byte length and built-in SHA-256 against the immutable fingerprint, while `xmin`, owner/idempotency uniqueness, and due/claim/reconcile indexes protect concurrent workers. `PartnerWebhookApplication` maps one partner to one unique opaque provider application reference and owns no endpoint or signing secret. Migration `20260715015238_PersistOutboundWebhookPublications` adds only these two tables and leaves every applied migration untouched.

Webhook endpoint and endpoint-secret ownership has moved completely to Svix. The partner-machine API exposes only `POST /api/webhooks/portal-access`, which creates or reuses the authenticated partner's opaque application mapping and returns a 15-minute HTTPS App Portal URL with explicit view/endpoint/endpoint-secret capabilities. The response is `no-store`; neither the Svix API token nor endpoint signing secrets enter generated contracts, persistence, logs, or browser storage. The previous custom subscription create/list/get/rotate/revoke routes, delivery-read routes, and HAL relations were removed without a compatibility path.

D.1-D.4 change no runtime delivery behavior: the custom direct callback engine remains temporary until the later atomic cutover, and it must never run concurrently with the Svix publisher. `ControlPlaneWebhookCanonicalPayload` serializes the approved typed envelope to one deterministic UTF-8 sequence, derives SHA-256 from those exact bytes, and uses the durable order-event UUID verbatim as publication ID and idempotency key. `ControlPlaneWebhookPublicationEnqueuer` verifies every duplicate against the persisted immutable metadata and exact bytes before returning the existing identity; conflicting evidence fails closed. It is registered but deliberately not called by runtime onboarding flows before the atomic cutover. When invoked inside the existing scoped `IUnitOfWork`, the business mutation and publication are committed or rolled back together; tracked publications are resolved before database lookup so duplicate observation within one transaction remains idempotent. The enqueuer has no legacy-sender or Svix dependency.

`ISvixMessagePublisher` is the sole provider-named Application port. Its Infrastructure implementation sends Svix's raw-payload message shape so the canonical UTF-8 bytes are not deserialized or normalized, and carries the stable event UUID/type, identical `Idempotency-Key`, bounded retention, and opaque application/message references. The same boundary creates stable partner applications and short-lived App Portal access. The provider auth token is initialized once into purpose-isolated Data Protection ciphertext and is exposed only while constructing a request. The named client rejects redirects, cookies, and proxies; bounds connection, request, response-header, and response-body work; and logs only low-cardinality exception types. Explicit HTTP outcomes map to created, already-created, unavailable, or permanent failure, while a lost/timeout response is ambiguous. Reconciliation performs the safe application/event-ID lookup and returns found, absent, unavailable, or permanent failure. Exactly one runtime publisher is registered; no local, null, disabled, dry-run, composite, SDK-leaking, or alternate implementation exists. E.1 owns deployment inputs, and runtime onboarding remains on the single legacy delivery engine until the D.10 atomic cutover.

Ambiguous acceptance follows the source-backed workflow in [`SVIX_RECONCILIATION.md`](SVIX_RECONCILIATION.md). The worker looks up the same application and event UUID first. A found message completes the publication; an absent result before the immutable 12-hour deadline permits only the identical publish request and `Idempotency-Key`; provider unavailability retries lookup rather than publishing. Permanent failure or unresolved absence/unavailability at the deadline dead-letters for operator action. This local bound sits inside Svix's documented one-day `eventId` uniqueness window and does not claim that provider lookup is permanent.

`OutboundWebhookPublicationProcessor` claims with a one-minute lease, commits attempt evidence in a short transaction, calls Svix with no database transaction open, and commits only the resulting published, retry, ambiguous, or dead-letter evidence plus a bounded audit entry. Publish crashes intentionally leave the claim for expiry recovery; transient outages schedule capped exponential retry without touching the already-committed business transaction. The API hosted service resolves a fresh scope for every bounded batch and reports worker state without storing endpoint, secret, provider response, or local delivery-attempt data. Runtime onboarding still creates no publications before the D.10 atomic cutover, so this staged worker cannot form a second delivery engine.

The provider-only AppHost test topology also starts `svix/svix-server` 1.96.1 by immutable digest with a dedicated PostgreSQL 18 database and memory queue/cache. The real integration suite exercises the production protected token store and publisher against that server: stable application mapping, explicit 15-minute portal capabilities, exact raw bytes, identical event/idempotency identity, reconciliation by event ID, and whole-day payload retention. It then stops Svix after a successful publication, proves the same adapter reports ambiguous acceptance without a cached success, restarts Svix, and reconciles with the same client and process. Token ciphertext and test artifacts are scanned for the credential and event identity, and the isolated provider graph is torn down after the run.

## Dedicated onboarding execution

Dedicated onboarding is a coordinator operation over an already-approved `EventDeploymentRevision`; it does not duplicate provider logic. The partner preview persists an immutable `ClientOnboardingDedicatedPreview` receipt that binds partner, customer, approved profile, canonical request, deployment revision, specification/preview hashes, connection capability evidence, and target server. The order copies those exact hashes and rejects `MultiTenant` or changed evidence before scheduling.

The coordinator checkpoints a pending `ManagedEventInstance` and registration challenge identity, atomically creates or reuses the encrypted bootstrap token, then schedules one internal `ProvisioningOperation` using the existing typed Coolify project/environment/service/configure/start/readback steps. Polling the child operation, Event registration, health, and postflight uses lease deferral without consuming mutation attempts. Completion creates explicit provider bindings with ownership/provenance, stores the health snapshot, completes the onboarding order and callback in one transaction, and exposes the managed instance and public administration entry through HAL.

The migration introducing this model refuses to infer missing hashes for legacy dedicated orders or operation bindings. It also refuses a downgrade while any dedicated receipt or execution evidence exists; operators must reconcile or export that evidence instead of accepting a lossy schema transition.

## Delegated lifecycle and observability

Managed-instance restart and redeploy remain at-most-once Coolify mutations. A successful provider dispatch advances the durable operation to `state.reconcile`; it does not mark the operation healthy or complete. The reconciliation step performs only authenticated Event reads and requires an observation newer than the provider dispatch, no more than two minutes old, and matching the registered Event identity, deployment mode, version, management API, registration state, and `Healthy` state. Only that Event-owned evidence completes the operation as `InSync`. Missing or stale observations retry the read step without repeating Coolify; exhausted, incompatible, or unhealthy results finish as `Drifted` with bounded attempts, snapshots, audit, and incidents.

Operational incidents use `(partner, managed instance, code)` as their non-null unresolved identity. Deployment scope is optional so adopted instances remain first-class. Repeated evidence is idempotent, transitions are audited, and fresh reconciliation resolves the corresponding incident instead of an operator manually asserting recovery. The instance detail read merges only typed persisted operation, Event snapshot, backup snapshot, provider-binding, and incident evidence into a bounded timeline.

The current verified Coolify contract does not provide a stable bound database backup identity, a managed-service log identity, or an authenticated deployment/backup/server webhook contract. Backup trigger/read integration, generic logs, and webhook ingestion therefore remain unavailable and expose no mutation HAL. Upgrade execution is also not implemented; Event remains the owner of application preflight/postflight, and the Control Plane exposes only current compatibility evidence and the public Event administration deep link.

## Production deployment boundary

`compose.production.yaml` first runs a networkless production-input validator, then deploys PostgreSQL, an additive private Keycloak provisioner job, a one-shot migration service, the API with its durable workers, and the Interactive Server Blazor BFF. The migrator applies schema and partner bootstrap under the database gate, then uses the sole protected Svix adapter outside the migration lock to converge the stable partner application and persist only its opaque reference. A mismatch or unavailable provider fails the one-shot job without exposing the token or mutating an existing mapping. Keycloak, Cerbos validation, migration, and Svix application convergence must complete successfully before API starts; workers start with API but claim work only after their dependency gate passes, and Blazor waits for API readiness. API metrics listen on internal management port `9090` and return `404` on public port `8080`. Coolify remains responsible for proxy/TLS/container execution, and the existing Keycloak deployment remains responsible for the core realm.

`deploy/coolify/control-plane-topologies.json` is the versioned production ownership blueprint. Its managed and external definitions both reference runtime contract `mandatory-v1`: API and Blazor receive the same PostgreSQL connection, fixed Keycloak realm/client contract, exact Cerbos bundle, Svix endpoint/token, migration ordering, and operation-runner behavior regardless of who operates each provider. The blueprint changes deployment ownership only; it is not a runtime provider mode, selector, substitute, or fallback. Coolify always remains external connectivity, never a provisioned Control Plane resource.

`deploy/versions/mandatory-dependencies.json` owns the exact .NET/Aspire, PostgreSQL/EF/Npgsql, Keycloak, Cerbos server/SDK/bundle, Svix, and OpenAPI/NSwag compatibility pins. `VersionCompatibilityTests` rejects cross-file drift and mutable mandatory-provider tags; the full `dotnet test` gate in [`TESTING.md`](TESTING.md) also runs pinned policy compilation, registry digest resolution, deterministic contracts, and serialized real-provider checks. Upgrades move one component at a time; provider/database rollback is bounded by the validated recovery set rather than an assumed reversible schema. [`VERSION_COMPATIBILITY.md`](VERSION_COMPATIBILITY.md) is the ownership and rollout contract.

`deploy/operations/mandatory-failure-matrix.json` closes the runtime failure contract for PostgreSQL, Keycloak, Cerbos, Svix, Coolify, and protected credentials. Its executable gate composes API semantics, Infrastructure transport/credential tests, and serialized real-provider graphs. Identity and policy outages fail closed; stale policy versions deny; Svix outage preserves queued publications and identical event identity; Coolify ambiguity requires typed reconciliation before redispatch; corrupted protected state is refused without replacement. Recovery uses the same process/client where the provider protocol permits it and never activates a local implementation, cached allow, or secret-bearing log path.

Only API `8080` and Blazor `8080` are public proxy upstreams. PostgreSQL `5432`, Keycloak `8080`, Cerbos `3592/3593`, Svix `8071`, and API management `9090` remain private. Managed provider containers and Control Plane workloads preserve non-root execution where supported, read-only roots, dropped capabilities, and `no-new-privileges`; external providers must enforce equivalent controls in their own deployment boundary. Both topologies use the repository-pinned Keycloak, Cerbos, Svix, PostgreSQL, and policy-bundle artifacts rather than translating the product contract into provider-specific runtime choices.

The API and Blazor images run non-root with read-only-compatible root filesystems. Writable state is explicit: PostgreSQL, API Data Protection keys, protected connector/machine/callback/registration credentials, BFF Data Protection keys, and opaque BFF sessions. OTLP/Prometheus route telemetry to operator-owned systems; no telemetry database, Event stack, Docker engine, backup engine, or reverse proxy is bundled into the Control Plane application.

The coordinated recovery contract is versioned in `deploy/backup/control-plane-recovery-set.json`. PostgreSQL, API Data Protection keys and protected credentials, BFF keys and sessions, the exact Cerbos policy archive/version, topology contract, image/migration inventory, and secret-free provider recovery evidence are one integrity-checked set. `validate-control-plane-recovery-set.sh` refuses a missing, altered, symlinked, or release-incompatible set before any live mutation. Externally owned provider databases, delivery logs, and plaintext credentials are not claimed as local backup data. The disposable `run-control-plane-recovery-drill.sh` gate reuses the serialized real-provider/full-graph tests to prove Keycloak login/bootstrap, exact Cerbos decisions, durable Svix identity/reconciliation, migrations, health, and provider recovery before the restored release is accepted.

## Managed Event retained-erasure authority

The managed Event deployment specification has exactly two modes: `ApplicationDatabase` (the default) and explicit `RetainedAuthority`. There is no `Disabled` mode, secret-driven activation, runtime fallback, or hot switch. Default erasure remains transactional in the Event application database, but that restore domain cannot prevent physical-location PII from reappearing when an operator restores an application backup taken before the erasure.

`RetainedAuthority` materializes a separate `location-privacy-authority-postgres` service with its own `location-privacy-authority-postgres-data` named volume. `LocationPrivacy__ErasureDurability__Mode` is emitted only to the Event migration service and API. `ConnectionStrings__LocationPrivacyAuthority` is emitted to those same two processes only in retained mode; the Event UI receives neither value. The Control Plane retains only the opaque secret reference and resolves the connection material transiently while constructing the deployment environment.

Restore-replay protection is truthful only when the authority database is independently retained and restored, separate from the application database, and its pre-traffic replay succeeds. A managed Event authority database is not a component of the Control Plane recovery set and must remain absent from `deploy/backup/control-plane-recovery-set.json`, `deploy/coolify/control-plane-topologies.json`, and `deploy/versions/mandatory-dependencies.json`; it belongs to the managed Event deployment and its independently operated backup set.

## Dependency direction

Until a later plan changes it explicitly:

1. Public Event remains buildable and self-hostable without this repository.
2. Private Control Plane may consume public Event APIs/contracts through explicit references.
3. Public Event must not reference private Control Plane projects, packages, or paths.

## Multi-instance fleet topology & operating profiles

The Control Plane manages a distributed fleet of ISLAMU Event instances rather than a single deployment. The fleet topology spans four distinct operating profiles:

1. **Main Production (Islamic Events):** Dedicated single-tenant instance on dedicated servers, multi-terabyte storage allocation, and retained erasure authority.
2. **Non-Profit Community Fleet:** High-density multi-tenant instance hosting verified mosques, charities, and Islamic centers with individual storage quotas (5GB to 50GB) and subsidized tenancy.
3. **Demo Sandboxes:** Ephemeral instances with 500MB caps, nightly resets, and disabled backups for risk-free evaluation.
4. **BYOC (Bring Your Own Cloud) Nodes:** Customer-operated servers in external clouds (Hetzner, AWS, GCP, on-premise) connected to the Control Plane for managed updates, security patching, and observability.

See [`docs/FLEET_MANAGEMENT.md`](FLEET_MANAGEMENT.md) and [`docs/PRODUCT_VISION.md`](PRODUCT_VISION.md) for detailed fleet lifecycle and operational models.

## Provider abstraction architecture

Infrastructure orchestration is decoupled from Coolify through the `IInfrastructureProvider` Application port. The Control Plane acts as the policy, governance, and decision engine ("the brain"), while infrastructure providers (Coolify, Dokploy, Kamal, or bare Docker engines) act as execution drivers ("the hands"):

- Every infrastructure operation (deploy, restart, stop, observe, backup) is dispatched through provider-neutral abstractions.
- Provider state changes are claimed via distributed leases and executed at-most-once.
- Health completion requires subsequent authenticated readback from the target instance's Event Management API; provider container status alone never asserts application health.

## Fleet plan, quota & non-profit governance

While public Event owns tenant settings within an instance, the Control Plane owns fleet-wide resource governance:

- **Service Plans:** Defines storage caps (5GB vs 500GB vs 5TB), monthly event velocity limits, tenant density ceilings, and allowed feature modules.
- **Quota Enforcement:** Monitors usage via periodic management reads, supporting advisory (80%), soft grace-period (100-110%), and hard write-lock (>110%) enforcement.
- **Non-Profit Tenancy Program:** Provides verified Islamic charities and community organizations with 100% subsidized tenancy on the multi-tenant fleet, backed by annual cryptographic re-verification.

See [`docs/PLANS_AND_QUOTAS.md`](PLANS_AND_QUOTAS.md) for the complete plan catalog and governance lifecycle.

## Consolidated fleet analytics

The Control Plane provides fleet-wide observability without invasive attendee tracking or database access:

- Metric reads query authenticated instance `/api/management/telemetry/summary` endpoints for coarse integer counters (events, attendees, tenants, storage bytes).
- Zero direct database access, zero IP scraping, and zero attendee PII ingestion.
- Delivers an executive fleet dashboard, storage capacity forecasting, version matrix vulnerability tracking, and a fleet backup freshness matrix.

See [`docs/FLEET_ANALYTICS.md`](FLEET_ANALYTICS.md) for telemetry schemas and capacity projection models.

## Bring Your Own Cloud (BYOC) & community safety

The platform supports sovereign community deployments and fleet-wide content safety:

- **BYOC Architecture:** Allows external organizations to retain complete data sovereignty on their own cloud infrastructure while delegating lifecycle management, automated updates, and backup monitoring to ECP. See [`docs/BYOC_ARCHITECTURE.md`](BYOC_ARCHITECTURE.md).
- **Cross-Instance Moderation:** Provides a centralized queue for abuse reports flagged across instances, enabling human operators to dispatch signed moderation actions (quarantine, suspension, blocklists) while upholding Islamic procedural due process (**Adl**). See [`docs/CROSS_INSTANCE_MODERATION.md`](CROSS_INSTANCE_MODERATION.md).


## Product modules and PaaS boundary

ISLAMU Control Plane is a product-independent operations platform. Event is the first product module; Asset and future products are added as bounded modules. Infrastructure operations are translated through PaaS adapters; the planned PaaSKit .NET library will provide reusable adapter implementations, but is not yet available. See [`docs/CONTROL_PLANE_SCOPE.md`](CONTROL_PLANE_SCOPE.md) and [`docs/PAASKIT.md`](PAASKIT.md).

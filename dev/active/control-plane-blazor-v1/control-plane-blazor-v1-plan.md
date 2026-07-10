<!-- ABOUTME: Decision-complete implementation plan for the private ISLAMU Event Control Plane full-stack product. -->
<!-- ABOUTME: Grounds its independent API, persistence, Keycloak BFF, Interactive Server UI, observability, and Coolify orchestration in verified ISLAMU Event patterns. -->

# ISLAMU Event Control Plane Full-Stack Implementation Plan

**Last Updated:** 2026-07-10 Europe/Brussels
**Status:** Approved target architecture; existing public-repository implementation must be migrated before new feature work
**Private implementation repository:** `/home/amir/ISLAMU/Github/Event-Control-Plane`
**Public evidence and integration repository:** `/home/amir/ISLAMU/Github/Event`
**Active workstream:** `dev/active/control-plane-blazor-v1/` in the private repository
**Target SDK:** .NET SDK `10.0.300`
**Target solution:** `Event.ControlPlane.slnx`
**Initial infrastructure provider:** Coolify
**Initial deployment boundary:** one partner/operator installation managing many customers and ISLAMU Event instances

---

## 1. Executive Decision

Continue the already-started ISLAMU Event Control Plane as a complete, independent, private .NET product. The migration starts from the existing `$EVENT_REPO/Event.ControlPlane.Blazor` host and `$EVENT_REPO/Event.ControlPlane.Client` Razor class library; it does not discard them and does not create replacement UI projects from scratch.

The two projects move into `$CONTROL_PLANE_REPO/src/` and join `Event.ControlPlane.slnx` before fleet feature development. The first implementation sequence is: preserve the source, capture characterization tests, replace public-repository project dependencies with private equivalents, relocate instance/tenant administration features to the main Event UI, and then evolve the retained Control Plane shell toward fleet orchestration.

The resulting product is not a second Event administration interface. It is an optional commercial orchestration and operations product for ISLAMU and approved Event hosting partners.

The Control Plane will have its own:

- Clean Architecture solution and dependency rules;
- Domain and Application model;
- CQRS/MediatR request pipeline;
- ASP.NET Core API;
- EF Core persistence layer and PostgreSQL database;
- infrastructure adapters for Coolify and the Event management API;
- Keycloak-protected human and machine authentication flows;
- checked-in OpenAPI contract and generated API client;
- migrated Blazor Web App plus Razor class library using MudBlazor and Interactive Server render mode only;
- confidential OIDC BFF/session implementation;
- Serilog structured logging;
- OpenTelemetry traces, metrics, and logs;
- migration service, local Aspire orchestration, container assets, CI, tests, and operations documentation.

The mature ISLAMU Event implementation is both the architectural evidence source and the current source location of the two started Control Plane UI projects. Those two projects are imported deliberately after provenance review; all other Event code remains evidence rather than a package dependency. The private repository must replace `Event.Web.BffHosting`, `Explore.Secrets`, `Explore.ServiceDefaults`, and the direct Event API client with private Control Plane implementations/contracts. Runtime interaction with Event occurs only through documented HTTP contracts and deployment artifacts.

### 1.1 Product boundary

The Control Plane manages the lifecycle of ISLAMU Event deployments:

- partner and customer attribution;
- infrastructure connections;
- deterministic deployment preview;
- provisioning and reconciliation;
- registration and machine trust;
- health, version, backup, incident, and operation snapshots;
- controlled restart, redeploy, upgrade preflight, and maintenance actions;
- time-limited support access coordination;
- immutable operational and commercial attribution evidence.

It does not manage Event business data. Event seekers, organizers, tenant admins, and instance admins continue to use the public Event product and its `Explore.Blazor` UI.

### 1.2 Explicit non-goals

The implementation must not become:

- a product catalog or marketplace;
- a plugin framework for other ISLAMU products;
- an Identity, Education, ERP, or arbitrary-product control plane;
- a generic PaaS or Coolify clone;
- an arbitrary app, image, container, database, shell, or terminal manager;
- a duplicate tenant or instance administration UI;
- a direct reader or writer of an Event instance database;
- a required dependency for independent Event self-hosting;
- a billing, invoicing, payment, tax, or revenue-share calculation engine;
- a shared source/package layer imported by the public Event repository;
- a WebAssembly or InteractiveAuto Blazor application; `Event.ControlPlane.Client` remains a Razor class library rendered only through the Interactive Server host;
- a cross-partner multi-tenant SaaS in the initial release.

---

## 2. Sources, Evidence, and Confidence

This plan separates verified current facts from target decisions. Paths prefixed with `$EVENT_REPO` refer to `/home/amir/ISLAMU/Github/Event`. Paths prefixed with `$CONTROL_PLANE_REPO` refer to `/home/amir/ISLAMU/Github/Event-Control-Plane`.

### 2.1 Verified repository facts

| Fact | Evidence | Planning consequence |
|---|---|---|
| The private repository currently has no product code or agent contract. | `$CONTROL_PLANE_REPO/README.md`, `.gitignore`, repository inventory | Phase 0 must establish governance/build policy, then import the two existing Control Plane projects as the implementation baseline. |
| The active SDK is .NET `10.0.300`. | `$EVENT_REPO/global.json`; local `dotnet --version` | Pin the private repository to the same SDK unless an explicit upgrade decision is made. |
| `.slnx` creation is supported and is the required format. | Local `dotnet new sln --help` | Create with `dotnet new sln --name Event.ControlPlane --format slnx`. |
| Event uses Clean Architecture and CQRS/MediatR. | `$EVENT_REPO/docs/ARCHITECTURE.md`, `CODEBASE_STRUCTURE.md`, `Explore.Application`, architecture tests | Reproduce dependency direction and request flow, not Event business features. |
| Event persistence uses EF Core and PostgreSQL with repository/UoW conventions. | `Explore.Persistence`, migration service, persistence integration tests | Build an independent Npgsql persistence layer with migration ownership and Testcontainers. |
| Event API has a mature middleware, auth, OpenAPI, HAL, health, and observability shell. | `$EVENT_REPO/Explore.API/Program.cs`, `docs/API.md`, `docs/SECURITY-MODEL.md` | Adapt the platform shell while excluding Event tenant/business middleware. |
| Event browser applications use confidential OIDC BFF semantics. | `$EVENT_REPO/docs/BLAZOR.md`, `docs/SECURITY-MODEL.md`, `Explore.Blazor` | Keep access and refresh tokens server-side and expose only an HttpOnly session cookie. |
| Existing Event Control Plane projects contain substantial started work and are architecturally coupled to Event. | `$EVENT_REPO/Event.ControlPlane.Blazor/`, `$EVENT_REPO/Event.ControlPlane.Client/` | Move both projects source-first, characterize them, then remove `Event.Web.BffHosting`/`Explore.*` references and split misplaced instance-admin features. Do not replace the UI greenfield. |
| Existing Control Plane UI is already Interactive Server. | `$EVENT_REPO/Event.ControlPlane.Blazor/Program.cs`, `Components/App.razor`, `Event.ControlPlane.Client/ControlPlaneClientAssembly.cs` | Preserve the host + RCL composition and server interactivity. The Client project remains an RCL and never becomes a WASM host. |
| Coolify exposes team-scoped Bearer API tokens and typed resource APIs. | Official Coolify authorization and API reference | Store a least-privilege server-side connector credential and expose only Event-specific operations. |

### 2.2 Existing Control Plane migration inventory

The following source is already implemented and must be imported before replacement work:

| Existing source | Initial migration action | Long-term disposition |
|---|---|---|
| `$EVENT_REPO/Event.ControlPlane.Blazor/Program.cs`, `Program.Partial.cs`, root components, layout, auth redirect, Dockerfile, configuration and static assets | Move intact into `$CONTROL_PLANE_REPO/src/Event.ControlPlane.Blazor/` in a provenance-reviewed import commit | Keep and adapt as the private Interactive Server composition root |
| `$EVENT_REPO/Event.ControlPlane.Client/` | Move intact into `$CONTROL_PLANE_REPO/src/Event.ControlPlane.Client/` | Keep as a Razor class library rendered by the server host; remove obsolete host-neutral/embedded wording |
| `Event.ControlPlane.Blazor.csproj` | Import before changing references so the original dependency boundary is auditable | Retarget project references to private ServiceDefaults/platform code and the migrated Client RCL |
| `Event.ControlPlane.Client.csproj` | Import intact | Keep Razor SDK/MudBlazor; remove only obsolete browser/host assumptions proven unnecessary for server rendering |
| `Clients/EventApiClient.g.cs` + `nswag.json` | Preserve as generated-code evidence; do not hand-edit the 5+ MB client | Replace generation input with the private Control Plane OpenAPI schema and rename generated ownership/contracts |
| `Services/ControlPlaneApiAdapter.cs` | Add characterization tests before splitting its six interfaces and error/HAL mapping | Retain reusable result/HAL/error mapping; redirect fleet operations to Control Plane API; move tenant/instance behavior to main Event UI |
| `ControlPlaneBffCookieSessionHandler.cs` and current BFF wiring | Characterize auth/session behavior before removing shared Event dependencies | Reimplement inside the private host with its own Keycloak clients, server token store, Data Protection and diagnostics |
| Client `Components/Common/`, HAL contracts, result/severity models, routing infrastructure | Import intact and test | Retain/adapt where product-neutral; rename routes and labels from instance/tenant console to fleet operations |
| `Pages/Overview` and reusable portions of `Pages/Operations` | Import and characterize | Adapt to partner/customer/deployment/managed-instance fleet views |
| `Pages/Plans`, `Pages/TenantConfiguration`, `Pages/Tenants`, `Pages/Domains`, tenant navigation and related contracts/services | Import temporarily so no behavior is lost | Relocate to `Explore.Blazor`/`Explore.Blazor.Client`, verify parity, then remove from the private product |

No dedicated Control Plane tests currently exist. The first private test slice therefore protects the imported behavior before any adapter, route, auth, or page split.

### 2.3 Canonical Event evidence to consult during implementation

Implementation agents must inspect the current versions of these files before reproducing a pattern:

- `$EVENT_REPO/AGENTS.md`
- `$EVENT_REPO/docs/QUICK_REFERENCE.md`
- `$EVENT_REPO/docs/ARCHITECTURE.md`
- `$EVENT_REPO/docs/CODEBASE_STRUCTURE.md`
- `$EVENT_REPO/docs/API.md`
- `$EVENT_REPO/docs/AUTHORIZATION.md`
- `$EVENT_REPO/docs/BLAZOR.md`
- `$EVENT_REPO/docs/SECURITY-MODEL.md`
- `$EVENT_REPO/docs/CONFIGURATION.md`
- `$EVENT_REPO/docs/OPERATIONS.md`
- `$EVENT_REPO/Explore.API/Program.cs`
- `$EVENT_REPO/Explore.Application/ApplicationServicesRegistration.cs`
- `$EVENT_REPO/Explore.Persistence/PersistenceServicesRegistration.cs`
- `$EVENT_REPO/Explore.Infrastructure/InfrastructureServicesRegistration.cs`
- `$EVENT_REPO/Explore.ServiceDefaults/Extensions.cs`
- `$EVENT_REPO/Explore.AppHost/AppHost.cs`
- `$EVENT_REPO/Event.Architecture.Tests/`
- `$EVENT_REPO/Event.Persistence.IntegrationTests/`
- `$EVENT_REPO/Event.API.IntegrationTests/`
- `$EVENT_REPO/Explore.Blazor.IntegrationTests/`

These are evidence, not copy instructions. Before copying any source from the AGPL Event repository into the private commercial repository, complete and record a provenance/licensing decision. Prefer clean implementation from architectural behavior and public HTTP contracts.

### 2.4 External authoritative evidence

- Coolify API authorization: <https://coolify.io/docs/api-reference/authorization>
- Coolify environments: <https://coolify.io/docs/api-reference/api/operations/get-environments>
- Coolify services: <https://coolify.io/docs/api-reference/api/operations/list-services>
- Coolify backups: <https://coolify.io/docs/databases/backups>
- Coolify monitoring: <https://coolify.io/docs/knowledge-base/monitoring>

Package APIs and .NET behavior must be verified against current official documentation when implementation begins. Do not rely on remembered package defaults.

---

## 3. Repository and Governance Bootstrap

### 3.1 Required root files

Create these files before product implementation:

```text
Event-Control-Plane/
├── AGENTS.md
├── README.md
├── LICENSE-or-commercial-notice.md
├── global.json
├── Directory.Build.props
├── Directory.Packages.props
├── Directory.Build.targets                 # only if a proven shared target is required
├── Event.ControlPlane.slnx
├── NuGet.Config                            # only if private feeds are used
├── .editorconfig
├── .dockerignore
├── .github/workflows/
│   ├── build-test.yml
│   ├── container-build.yml
│   └── dependency-audit.yml
├── docs/
│   ├── ARCHITECTURE.md
│   ├── API.md
│   ├── AUTHENTICATION.md
│   ├── CONFIGURATION.md
│   ├── OPERATIONS.md
│   ├── SELF_HOSTING.md
│   ├── SECURITY.md
│   └── THREAT_MODEL.md
├── dev/active/control-plane-blazor-v1/
└── src/ and tests/
```

### 3.2 Governance decisions

- The private repository owns its own `AGENTS.md`; it must not blindly copy Event-specific tenant rules.
- Every source file begins with two `ABOUTME:` comments, matching the engineering discipline used in Event.
- Central package management is mandatory through `Directory.Packages.props`.
- Restore uses a committed lock file and `dotnet restore --locked-mode` in CI.
- Nullable reference types, implicit usings, analyzers, deterministic builds, and warnings policy are defined centrally.
- Package versions are selected for .NET 10 compatibility at bootstrap and pinned; this plan does not invent versions.
- Exact per-project tests are used. Do not run a solution-level `dotnet test` as the canonical verification path.
- The repository must document which Event patterns were reimplemented, which were deliberately omitted, and the provenance decision for any copied code.

---

## 4. Target Solution and Dependency Graph

### 4.1 Production projects

```text
src/
├── Event.ControlPlane.Domain/
├── Event.ControlPlane.Application/
├── Event.ControlPlane.Persistence/
├── Event.ControlPlane.Infrastructure/
├── Event.ControlPlane.ServiceDefaults/
├── Event.ControlPlane.API/
├── Event.ControlPlane.Blazor/
├── Event.ControlPlane.Client/              # migrated Razor class library; server-rendered only
├── Event.ControlPlane.MigrationService/
└── Event.ControlPlane.AppHost/
```

### 4.2 Test projects

```text
tests/
├── Event.ControlPlane.Architecture.Tests/
├── Event.ControlPlane.Migration.CharacterizationTests/
├── Event.ControlPlane.Domain.UnitTests/
├── Event.ControlPlane.Application.UnitTests/
├── Event.ControlPlane.Persistence.IntegrationTests/
├── Event.ControlPlane.Infrastructure.IntegrationTests/
├── Event.ControlPlane.API.IntegrationTests/
├── Event.ControlPlane.Blazor.ComponentTests/
└── Event.ControlPlane.Blazor.IntegrationTests/
```

Add an end-to-end browser project only after the first complete login → Coolify connection → preview vertical slice exists. Do not scaffold empty test projects that have no production slice to protect.

### 4.3 Project references

| Project | Allowed project references | Forbidden references |
|---|---|---|
| Domain | none | Application, EF Core, ASP.NET Core, MediatR, Event projects |
| Application | Domain | Persistence, Infrastructure, API, Blazor, DbContext, Event projects |
| Persistence | Application, Domain | API, Blazor, Event projects |
| Infrastructure | Application, Domain | API, Blazor, Event projects |
| ServiceDefaults | host-agnostic Microsoft.Extensions/OpenTelemetry packages | Domain business logic, Persistence, API, Blazor, Event ServiceDefaults |
| API | Application, Persistence, Infrastructure, ServiceDefaults | Blazor, Event projects/packages |
| Blazor | Client RCL, generated API client and local BFF/platform code; ServiceDefaults if host-safe | Persistence DbContext, Event projects, `Event.Web.BffHosting` |
| Client RCL | MudBlazor/ASP.NET Core component packages and transport-neutral contracts only | WASM host packages, Persistence, Infrastructure, API implementation, Event projects |
| MigrationService | Persistence, ServiceDefaults | API controllers, Blazor, Event projects |
| AppHost | service projects and Aspire hosting integrations | domain behavior or shared runtime business code |

Architecture tests must enforce this matrix and explicitly reject namespaces/assemblies beginning with `Explore.` or public Event project references after the decoupling phase. A temporary characterization baseline may document those references during the import commit, but the phase cannot complete while they remain.

### 4.4 Core package families

Pin current compatible versions centrally during Phase 0. Expected package families include:

- MediatR and pipeline support;
- FluentValidation, used through manually constructed validators rather than DI-injected validators;
- EF Core, EF design tooling, and `Npgsql.EntityFrameworkCore.PostgreSQL`;
- ASP.NET Core OpenAPI and Swashbuckle/Swagger UI during contract-parity transition;
- NSwag MSBuild or equivalent deterministic client generation;
- ASP.NET Core JwtBearer, OpenIdConnect, Cookie authentication, and Data Protection;
- MudBlazor v9;
- Serilog.AspNetCore and compact/JSON formatting;
- OpenTelemetry hosting, ASP.NET Core, HttpClient, Npgsql, runtime/process, OTLP, and Prometheus exporters;
- Aspire hosting and service discovery packages for local development only;
- Testcontainers PostgreSQL and Keycloak, plus the selected test framework, assertion library, and bUnit.

Do not add AutoMapper, a general provider plugin framework, a workflow engine, a message broker, or a distributed cache until a measured requirement justifies it.

---

## 5. Runtime Architecture

### 5.1 Human operator request path

```text
Browser
  -> Event.ControlPlane.Blazor (Secure HttpOnly session cookie)
  -> circuit-scoped feature service
  -> generated Control Plane API client
  -> UserAccessTokenHandler adds server-held bearer token
  -> Event.ControlPlane.API
  -> authentication + authorization
  -> thin controller
  -> MediatR request pipeline
  -> handler
  -> repository/UoW or infrastructure port
  -> PostgreSQL / Coolify / Event management API
  -> HAL response
  -> feature service
  -> MudBlazor component gates actions by HAL links
```

The browser never receives an access token, refresh token, Coolify token, registration challenge, machine credential, or Data Protection key.

### 5.2 Provisioning operation path

```text
Authorized operator command with Idempotency-Key
  -> validate typed Event deployment request
  -> calculate deterministic preview and request hash
  -> create ProvisioningOperation + audit record in one transaction
  -> commit
  -> API-hosted operation runner leases the operation
  -> ICoolifyClient performs the next typed step
  -> persist step result, external reference, attempt, and next action
  -> retry with bounded backoff or mark terminal failure
  -> reconcile observed Coolify state with desired deployment state
  -> publish HAL actions for allowed recovery/continuation
```

The operation runner must be restart-safe. Process memory is never the source of truth for operation progress.

### 5.3 Automatic Event registration path

```text
Control Plane creates deployment-bound RegistrationChallenge
  -> stores only challenge hash, expiry, attempt limit, and deployment binding
  -> injects CONTROL_PLANE_URL, CONTROL_PLANE_INSTANCE_ID,
     CONTROL_PLANE_REGISTRATION_TOKEN, CONTROL_PLANE_MANAGED_MODE=true
     as server-side deployment environment variables
  -> Event starts and posts identity/version/proof to registration endpoint
  -> API validates deployment binding, expiry, attempt count, and constant-time hash
  -> transaction atomically consumes the challenge
  -> Control Plane establishes separate directional credential metadata
  -> plaintext credentials are returned exactly once over TLS
  -> Event stores its outbound credential securely
  -> Control Plane stores its Event-management credential encrypted/referenced
  -> registration replay fails without leaking which check failed
  -> reconciliation begins
```

There is no permanent shared bidirectional secret. Credential rotation and revocation are independent in each direction.

### 5.4 Deployment and recovery path

The Control Plane API, Blazor host, PostgreSQL database, Keycloak configuration, persisted Data Protection keys, and telemetry exporters are independently deployable and recoverable. A separate Blazor host is not a rescue plane by itself. Recovery requires:

- database backups and tested restore;
- persisted Data Protection keys;
- migration runbooks;
- operator access to Coolify outside Control Plane;
- connector credential rotation procedures;
- API and operation-runner health visibility;
- documented manual continuation/rollback for partially completed provisioning.

---

## 6. Domain Model

### 6.1 Identity conventions

- Use UUIDv7 `Guid` values for aggregates and externally referenced resources.
- Use `long` only for ordered cursors/sequence positions where required.
- Use `int` for stable lookup tables only.
- Persist UTC timestamps and inject an Application-owned clock abstraction.
- Keep aggregate constructors/mutators responsible for invariants; do not use EF/DataAnnotations as the domain validation layer.
- Use optimistic concurrency tokens on mutable operational aggregates.

### 6.2 Initial aggregates and entities

| Aggregate/entity | Responsibility | Important invariants |
|---|---|---|
| `PartnerAccount` | Identifies the official hosting partner/operator installation. | Initial deployment has one active partner boundary; no implicit cross-partner access. |
| `CustomerAccount` | Attributes deployments and operations to a partner customer. | Belongs to the local partner; contains minimal commercial metadata, not Event users. |
| `InfrastructureConnection` | Represents a configured Coolify endpoint/team and encrypted credential reference. | No plaintext token; explicit enabled/disabled state; last validation metadata; capability snapshot. |
| `EventDeployment` | Desired typed deployment definition for an Event stack. | Event-only schema; versioned specification; deployment mode and customer required; no arbitrary resource types. |
| `ManagedEventInstance` | Registered operational identity of one Event instance. | Stable Control Plane instance ID; unique deployment binding; trust state; management compatibility state. |
| `ProvisioningOperation` | Durable state machine for provider and lifecycle operations. | One current lease; explicit desired/observed state; terminal states immutable except audited recovery. |
| `OperationAttempt` | Records one leased execution attempt/step. | Ordered, bounded payload, redacted errors, external request correlation. |
| `RegistrationChallenge` | One-time Event bootstrap trust challenge. | Hash-only, short-lived, attempt-limited, deployment-bound, single-use, atomic consume. |
| `MachineCredentialMetadata` | Tracks direction, scope, version, expiry, rotation, and revocation. | Never stores recoverable plaintext unless encrypted behind the credential store; directions remain separate. |
| `InstanceSnapshot` | Bounded health/version/compatibility observation. | Time-stamped, freshness-aware, no Event business payloads. |
| `BackupSnapshot` | Bounded provider/Event backup observation. | Metadata/status only; no backup contents. |
| `Incident` | Operational incident affecting a managed deployment/instance. | Explicit severity/state/timeline; no silent mutation; customer/instance scope. |
| `SupportGrant` | Time/scoped support authority. | Real actor, ticket/reference, start/expiry, read/write scope, revocation, audit; no impersonation. |
| `AuditEntry` | Append-only security and operation evidence. | Actor/action/resource/outcome/correlation/time; bounded/redacted metadata. |
| `CommercialAttributionEntry` | Immutable customer/deployment/usage attribution evidence. | Evidence only; no pricing, invoice, tax, payment, or revenue formula. |
| `OutboxMessage` | Committed external notification/event pending dispatch. | Created in the same transaction as source state; at-least-once delivery semantics. |
| `IdempotencyRecord` | Replays or rejects duplicate write requests. | Route + actor + key + request hash uniqueness; result/status/expiry persisted. |

### 6.3 Aggregate boundaries to avoid

- Do not create Event `Tenant`, `Organization`, `Group`, `Event`, `Attendee`, `User`, moderation case, or report aggregates.
- Do not model Coolify's full resource graph. Store only references and snapshots needed for typed Event lifecycle decisions.
- Do not add a generic `Product`, `Plugin`, `Template`, or `ProviderDefinition` aggregate.
- Do not add soft delete universally. Use retention/archival semantics only where a concrete audit or recovery requirement exists.

---

## 7. Application Layer and CQRS

### 7.1 Folder convention

```text
src/Event.ControlPlane.Application/
├── Abstractions/
│   ├── Authentication/
│   ├── Authorization/
│   ├── Persistence/
│   ├── Providers/
│   ├── Secrets/
│   ├── Time/
│   └── Operations/
├── Behaviors/
├── Common/
│   ├── Dtos/
│   ├── Errors/
│   ├── Pagination/
│   └── Specifications/
├── Features/
│   ├── Partners/
│   ├── Customers/
│   ├── InfrastructureConnections/
│   ├── Deployments/
│   ├── ManagedInstances/
│   ├── Operations/
│   ├── Registration/
│   ├── HealthSnapshots/
│   ├── Backups/
│   ├── Incidents/
│   ├── SupportGrants/
│   ├── Audit/
│   └── CommercialAttribution/
└── ApplicationServicesRegistration.cs
```

Each feature groups `Requests/Commands`, `Requests/Queries`, `Handlers/Commands`, `Handlers/Queries`, validators, DTOs, and specifications as justified. Avoid one-file-per-trivial-type fragmentation when co-location is clearer.

### 7.2 Request and handler rules

- Commands mutate one explicit business capability and return a typed command response or operation DTO.
- Queries return DTOs or `PaginatedResult<TDto>`, never entities or `IQueryable`.
- Handlers manually instantiate request validators.
- Handlers pass `CancellationToken` through every async dependency.
- Repositories return entities; handlers map to DTOs.
- Multi-aggregate writes use `IUnitOfWork` and one transaction.
- External provider calls do not occur inside a database transaction.
- Commands that schedule external work persist desired state/operation first, commit, then let the runner execute.
- Query specifications live in Application and are immutable/composable.
- Caching is added only to measured stable read paths and must have explicit invalidation.

### 7.3 Pipeline behaviors

Implement only behaviors with clear cross-cutting value:

1. request logging with redacted request metadata;
2. authorization/resource-scope enforcement;
3. performance timing with warning/error thresholds;
4. optional transaction behavior only for commands that declare transaction ownership;
5. audit behavior for classified high-risk commands, or explicit audit calls where richer context is required.

Do not hide validation, retries, provider calls, or exception swallowing in opaque behaviors.

### 7.4 Required Application ports

```text
IUnitOfWork
IPartnerAccountRepository
ICustomerAccountRepository
IInfrastructureConnectionRepository
IEventDeploymentRepository
IManagedEventInstanceRepository
IProvisioningOperationRepository
IRegistrationChallengeRepository
ISupportGrantRepository
IAuditEntryRepository
ICommercialAttributionRepository
IIdempotencyRepository
IOutboxRepository
ICoolifyClient
IEventManagementClient
IConnectorCredentialStore
IMachineCredentialStore
ICurrentActor
IClock
IUuidGenerator
IOperationLeaseManager
IOutboxDispatcher
```

Use capability-specific interfaces rather than a generic provider plugin contract. `ICoolifyClient` is an explicit MVP port. Introduce a second-provider abstraction only when a second provider is approved.

### 7.5 Authorization model

Define independent policy/resource concepts for:

- human partner operator administration;
- customer/deployment read and mutation;
- infrastructure connection validation and rotation;
- high-risk provisioning/lifecycle operations;
- Event registration bootstrap;
- Event-to-Control-Plane status reporting;
- Control-Plane-to-Event management calls;
- support grant creation/use/revocation;
- audit and commercial evidence read access.

The initial single-partner boundary is explicit in actor/request context. Do not build global EF query filters or cross-partner tenancy machinery before cross-partner SaaS is approved.

---

## 8. Persistence and PostgreSQL

### 8.1 DbContext and registration

Create:

```text
src/Event.ControlPlane.Persistence/
├── ControlPlaneDbContext.cs
├── ControlPlaneDbContextFactory.cs
├── PersistenceServicesRegistration.cs
├── Configurations/
├── Repositories/
├── Specifications/
├── Interceptors/                         # only proven interceptors
├── Migrations/
├── Seeding/
└── Operations/
```

Register a pooled `DbContextFactory`/DbContext using Npgsql with:

- snake_case naming convention;
- bounded command timeout;
- transient retry settings appropriate to PostgreSQL;
- sensitive-data logging disabled outside safe local development;
- detailed errors restricted to local development;
- explicit split queries only on known large relationship graphs;
- OpenTelemetry Npgsql instrumentation;
- health check registration.

Do not copy Event tenant context injection, tenant filters, RLS prototypes, or bypass reason infrastructure.

### 8.2 Entity configurations and migrations

- Use one `IEntityTypeConfiguration<T>` per meaningful entity.
- Define table names, key types, maximum lengths, enum conversion, unique indexes, foreign keys, delete behavior, concurrency, and owned/value-object mapping explicitly.
- Apply only small, focused migrations; never edit an applied migration.
- Add database constraints for invariants that must survive application bugs, including challenge uniqueness/consumption and operation lease ownership.
- Seed only stable lookup values idempotently. Do not seed operators, partner contracts, credentials, or environment-specific resources.

### 8.3 Migration ownership

`Event.ControlPlane.MigrationService` owns schema application. It must:

- wait for PostgreSQL readiness;
- acquire a migration lock or otherwise guarantee one migrator;
- apply pending migrations;
- run bounded idempotent lookup seeding;
- emit telemetry and fail clearly;
- complete before API readiness is admitted.

The API must not automatically race migrations on every replica. Local AppHost and Coolify deployment dependencies must order migration before API traffic.

### 8.4 Durable provisioning operations

The operation tables must support:

- operation type and schema version;
- desired deployment revision and deterministic input hash;
- current state and current step;
- lease owner, lease expiry, and heartbeat;
- attempt number and next-attempt time;
- external provider references and idempotency correlation;
- sanitized failure code/detail;
- cancellation request and cancellation outcome;
- terminal completion/failure timestamps;
- reconciliation status and observed-state hash.

Claim operations atomically using PostgreSQL concurrency primitives. A crashed runner must release work through lease expiry without executing completed steps twice.

### 8.5 Idempotency and outbox

- Require `Idempotency-Key` on externally visible high-risk writes.
- Persist route, actor/machine subject, key, request hash, response/status, and expiry.
- Replay an identical request deterministically; reject key reuse with a different request hash.
- Use outbox messages only for events/notifications emitted after committed state.
- The outbox does not replace the provisioning operation state machine.

### 8.6 Secret storage

`IConnectorCredentialStore` and `IMachineCredentialStore` are the only paths for recoverable credentials.

Initial implementation may encrypt credentials using ASP.NET Core Data Protection only if keys are persisted outside the database/container filesystem and a dedicated application name/purpose chain is used. An external secret provider may replace this without changing Application contracts. Persist:

- ciphertext or external secret reference;
- credential type and version;
- scope metadata;
- created/rotated/expires/revoked timestamps;
- last successful use/validation metadata.

Never persist plaintext, return secrets from ordinary reads, place them in OpenAPI examples, or include them in logs, traces, metrics, health payloads, support artifacts, or browser state.

### 8.7 Persistence tests

Use real PostgreSQL Testcontainers to prove:

- migrations from empty database;
- model/configuration validity;
- repository entity-first behavior;
- `AsNoTracking` read paths where intended;
- UoW commit and rollback;
- optimistic concurrency conflict;
- unique constraints;
- registration challenge atomic consumption/replay rejection;
- idempotency replay/hash conflict;
- operation claim/lease expiry/reclaim;
- outbox atomic creation and dispatch marking;
- secret ciphertext/reference persistence without plaintext leakage.

---

## 9. Infrastructure Adapters

### 9.1 Coolify adapter

Create an explicit `Coolify` area in Infrastructure:

```text
src/Event.ControlPlane.Infrastructure/Coolify/
├── CoolifyOptions.cs
├── CoolifyOptionsValidator.cs
├── CoolifyClient.cs
├── CoolifyAuthenticationHandler.cs
├── CoolifyRateLimitHandler.cs
├── CoolifyDtoMapper.cs
├── Contracts/
└── Health/CoolifyConnectionHealthCheck.cs
```

The adapter must:

- use a typed `HttpClient` with bounded timeout and resilience settings;
- retrieve the Bearer token from the credential store per operation, never configuration exposed to UI;
- send only the permissions needed for the requested capability;
- honor Coolify rate limits and `Retry-After` without unbounded retries;
- translate provider DTOs/errors into stable Application results/error codes;
- attach correlation and operation IDs;
- redact request/response bodies where secrets or env values may appear;
- expose only project/environment/service/database/deployment/server capabilities required for Event;
- be contract-tested against recorded sanitized fixtures or a controlled Coolify test instance.

Initial recommended token posture:

- team-scoped;
- `read` for discovery/monitoring;
- `deploy`/`write` only where lifecycle operations need them;
- avoid `read:sensitive` and `root` unless a proven endpoint requires them;
- IP allowlist where supported;
- explicit expiry, validation, rotation, and revocation runbook.

### 9.2 Event management adapter

`IEventManagementClient` uses the narrow public Event management contract. It supports only:

- registration and credential rotation;
- instance identity, version, compatibility, and aggregate health;
- upgrade preflight/postflight;
- limited maintenance and backup coordination;
- support grant validation/status;
- deep-link metadata into Event admin.

It must never query an Event database or expose tenant/business administration through Control Plane.

### 9.3 Time, IDs, actor, and cryptography

Infrastructure supplies:

- `TimeProvider`-backed clock;
- UUIDv7 generator;
- current actor projection from authenticated claims;
- constant-time token verification;
- cryptographically secure random registration and machine credentials;
- credential protection backed by persisted Data Protection keys or an external secret system.

### 9.4 Adapter tests

Infrastructure integration tests cover:

- Coolify auth header generation without token logging;
- timeout/rate-limit/retry translation;
- capability discovery mapping;
- malformed/error payload handling;
- Event management compatibility/error translation;
- credential encrypt/decrypt/rotate/revoke;
- log and telemetry redaction.

---

## 10. API Runtime

### 10.1 API composition

Keep `Event.ControlPlane.API/Program.cs` readable by delegating setup to explicit extension classes:

```text
src/Event.ControlPlane.API/
├── Program.cs
├── Extensions/
│   ├── AuthenticationExtensions.cs
│   ├── AuthorizationExtensions.cs
│   ├── OpenApiExtensions.cs
│   ├── ProblemDetailsExtensions.cs
│   ├── RateLimitingExtensions.cs
│   ├── HealthCheckExtensions.cs
│   ├── OutputCachingExtensions.cs
│   └── MiddlewareExtensions.cs
├── Middleware/
│   ├── CorrelationIdMiddleware.cs
│   ├── RequestLoggingMiddleware.cs
│   └── SecurityHeadersMiddleware.cs
├── ExceptionHandling/
├── Controllers/
├── Hateoas/
├── OpenApi/
├── Authentication/
├── Authorization/
├── Health/
├── schemas/openapi.json
└── appsettings*.json
```

### 10.2 Middleware order

Implement and architecture-test this order:

1. exception handler/ProblemDetails;
2. forwarded headers from explicitly trusted proxies;
3. security headers;
4. correlation ID normalization/generation;
5. Serilog structured request logging;
6. response compression where safe;
7. HTTPS redirection and HSTS outside local development;
8. routing;
9. request timeouts;
10. authentication;
11. idempotency for classified writes;
12. rate limiting;
13. authorization;
14. output caching/ETag only for explicitly safe reads;
15. controller endpoint execution.

Do not copy Event tenant pre/post-auth middleware, MCP exposure, localization pipeline, or Event business-provider gates.

### 10.3 Controllers and endpoint conventions

- Controllers are thin and dispatch MediatR requests.
- Use stable named routes and stable OpenAPI operation IDs.
- Use non-URL version negotiation through media type, query, or header only if versioning is needed.
- Human write endpoints require authenticated operator policies and `Idempotency-Key` where high-risk.
- Machine and registration endpoints use dedicated authentication schemes/policies and cannot be called with a human browser session by accident.
- Return DTOs and HAL envelopes, not entities.
- Declare response types, ProblemDetails outcomes, authorization metadata, timeouts, and rate policies.
- Operational endpoints `/alive`, `/health`, and `/metrics` remain outside the product controller contract.

Initial controller groups:

```text
PartnerController
CustomersController
InfrastructureConnectionsController
DeploymentsController
ManagedInstancesController
OperationsController
RegistrationController
InstanceStatusController
BackupsController
IncidentsController
SupportGrantsController
AuditController
CommercialAttributionController
```

Only add a controller when its Application feature slice exists.

### 10.4 RFC 7807 errors

Use chained `IExceptionHandler` implementations and a shared ProblemDetails writer:

- validation → 400;
- missing/invalid authentication → 401;
- authorization denial → 403;
- missing resource → 404;
- concurrency/idempotency/state conflict → 409;
- invalid dependency response → 502;
- dependency unavailable → 503;
- dependency timeout → 504;
- rate limit rejection → 429 with `Retry-After` and bounded rate headers;
- unexpected production error → sanitized 500.

Every problem contains `traceId`, ISO-8601 `timestamp`, and `correlationId` when present. Production responses never contain stack traces, provider bodies, token details, connection secrets, or internal database identifiers not part of the public contract.

Make the .NET 10 handled-exception telemetry suppression behavior an explicit tested decision so handled exceptions still produce the intended logs/metrics without duplicate noise.

### 10.5 Health endpoints

- `/alive`: process liveness only; no external calls.
- `/health`: readiness with bounded per-check status and no secrets.
- `/metrics`: Prometheus scrape endpoint, protected/network-scoped by deployment policy.

Readiness checks:

- PostgreSQL connectivity;
- migration state;
- persisted Data Protection key store;
- Keycloak OIDC discovery/JWKS warmup;
- connector credential store;
- operation runner lease/backlog freshness;
- Coolify connection only when an enabled connection is configured;
- Event management connectivity per managed-instance health semantics, not as a global API-start blocker.

Healthy/Degraded may return 200 when the API can safely serve; Unhealthy returns 503. Document which degraded dependencies disable which HAL actions.

### 10.6 Rate limiting and timeouts

Define separate policies for:

- auth/BFF support endpoints;
- one-time registration attempts;
- machine status reporting;
- ordinary reads;
- human writes;
- provider lifecycle actions;
- audit export.

Provider actions use operation scheduling rather than holding long HTTP requests. HTTP timeout, operation timeout, and provider step timeout are distinct options.

---

## 11. Keycloak Authentication and Authorization

### 11.1 Keycloak clients

Create separate clients/audiences for:

- `event-control-plane-api`: API resource/audience;
- `event-control-plane-blazor`: confidential browser BFF client using Authorization Code + PKCE;
- machine credentials only when the chosen machine-auth mode requires Keycloak client credentials in a later phase.

Registration bootstrap tokens are not Keycloak human credentials and cannot open browser sessions.

### 11.2 API JWT validation

Validate:

- HTTPS authority/issuer;
- signature and JWKS rotation;
- lifetime with five-minute clock skew unless threat review chooses stricter;
- required API audience;
- authorized party (`azp`) allowlist;
- required subject/client identity;
- scheme-specific claims and scopes.

Warm OIDC discovery/JWKS with bounded retry during startup/readiness. Diagnostics expose only normalized error codes and correlation IDs.

### 11.3 Human authorization

- API endpoint policies perform coarse authentication and role/scope checks.
- Application authorization behavior/handlers perform resource ownership and partner/customer/deployment scope checks.
- HAL policies materialize only authorized action links.
- Blazor gates every mutation affordance by `_links` presence, never by local roles/claims.
- High-risk actions require explicit typed confirmation and append audit evidence.

### 11.4 Machine and registration authorization

Keep separate schemes/policies for:

- anonymous-but-challenge-protected one-time registration;
- Event-to-Control-Plane machine status;
- Control-Plane-to-Event management credentials;
- future mTLS/OIDC machine identity.

Credentials are scoped to one instance/direction/capability set and are independently rotatable/revocable. Human cookies cannot substitute for machine credentials and vice versa.

### 11.5 Support authority

Support access is not impersonation. A `SupportGrant` must include:

- real actor identity;
- partner/customer/instance scope;
- ticket/reference and reason;
- read or explicit write mode;
- start and expiry;
- revocation/kill switch;
- every use audited;
- no business-data access unless separately contracted and explicitly granted by Event-side policy.

---

## 12. OpenAPI, Swagger, HAL, and Generated Client

### 12.1 Contract workflow

Use this deterministic flow:

```text
API endpoint metadata + XML docs + DTO schemas
  -> native ASP.NET Core OpenAPI document
  -> OpenAPI transformers normalize enums/security/HAL/examples
  -> Swashbuckle Swagger UI exposes an operator/developer explorer in allowed environments
  -> CI generates schemas/openapi.json from the API assembly
  -> diff fails if checked-in schema is stale
  -> NSwag generates the server-side Blazor client
  -> compile verifies generated client and wrapper services
```

Swagger UI/Scalar are development/operator documentation surfaces, not authorization controls. Production exposure is configurable and defaults to restricted/off unless explicitly needed.

### 12.2 Schema rules

- Stable operation IDs and tags.
- String enums.
- Required/nullable semantics match runtime JSON behavior.
- All authenticated endpoints declare the correct Bearer/OAuth2 scheme.
- Machine and registration endpoints document their distinct schemes without exposing sample secrets.
- HAL `_links` has a stable normalized schema and allowlisted relation names.
- ProblemDetails responses are declared consistently.
- No connection token, registration token, machine secret, provider env value, or internal credential reference appears in examples.

### 12.3 HAL policy

HAL is the single source of mutation affordances for the Blazor UI. Candidate action links are authorized in batches and fail closed. Initial relation examples:

- `edit`, `disable`, `validate`, `rotate-credential` for infrastructure connections;
- `preview`, `provision`, `cancel`, `retry`, `reconcile` for deployments/operations;
- `restart`, `redeploy`, `upgrade-preflight`, `rotate-machine-credential` for managed instances;
- `grant-support`, `revoke-support` for support grants.

The API remains the hard authorization boundary even if a caller fabricates a request without a HAL link.

### 12.4 Generated client ownership

Generate the API client into `Event.ControlPlane.Blazor/ApiClient/Generated/`. Components never use it directly. Feature services wrap it and convert transport exceptions into UI-safe result models. Generated files are reproducible and must not be hand-edited.

---

## 13. Blazor Interactive Server Product

### 13.1 Render-mode decision

The Control Plane preserves both existing UI projects:

- `Event.ControlPlane.Blazor`: the executable confidential OIDC BFF and Interactive Server host;
- `Event.ControlPlane.Client`: the migrated Razor class library containing routable components, contracts, route catalog and UI service abstractions.

Despite the historical `.Client` suffix, the RCL is not a WebAssembly host. Every component executes through the Blazor host's Interactive Server render mode:

```csharp
builder.Services
    .AddRazorComponents()
    .AddInteractiveServerComponents();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(ControlPlaneClientAssembly.Value);
```

Root routes and head content continue to use `InteractiveServer`. Do not add WebAssembly boot resources, configure InteractiveAuto, serialize auth state to the browser, or design for offline execution. The Client RCL remains because it is existing, useful work explicitly selected for migration, not because the product needs multiple UI hosts.

### 13.2 Source-preserving import and classification

The migration must not refactor while copying. Use an auditable sequence:

1. copy both public-repository project trees into private `src/` with generated/build artifacts excluded;
2. record source commit, file manifest and provenance decision;
3. add both projects to `Event.ControlPlane.slnx` without renaming files or namespaces;
4. add characterization tests for route registration, Interactive Server render-mode wiring, HAL action gating, adapter result/error mapping and current auth boundary;
5. replace public project references with private platform equivalents until the imported baseline builds;
6. redirect generated-client ownership from Event API schema to Control Plane API schema;
7. split `ControlPlaneApiAdapter` by fleet feature after tests lock reusable behavior;
8. relocate tenant/instance administration pages and services to the main Event app before removing them from the private RCL;
9. rename routes, navigation, text and contracts from “instance/tenant console” to partner/customer/deployment/managed-instance operations.

Migration classification:

- **move as-is first:** project files, root host/RCL structure, common components, CSS, generated-client config, route infrastructure, HAL/result contracts, auth/session classes;
- **adapt in private repo:** `Program.cs`, Docker/configuration, BFF/auth, service defaults, API client generation, overview/operations shell, route catalog and layout;
- **relocate to public Event UI:** tenant plan studio, tenant configuration, tenant lifecycle, domains, deployment-mode business administration and tenant navigation;
- **retire only after parity:** unconfigured service placeholders, obsolete embedded/dedicated-host wording, direct `Explore.API` generated client and generic YARP proxy not required by server-side UI calls.

### 13.3 Blazor project structure

```text
src/Event.ControlPlane.Blazor/
├── Program.cs
├── Components/
│   ├── App.razor
│   ├── Routes.razor
│   ├── Layout/
│   ├── Common/
│   ├── Connections/
│   ├── Customers/
│   ├── Deployments/
│   ├── Instances/
│   ├── Operations/
│   ├── Support/
│   └── Audit/
├── Pages/
├── Services/
│   ├── Authentication/
│   ├── Api/
│   ├── ConnectionsService.cs
│   ├── DeploymentsService.cs
│   ├── InstancesService.cs
│   └── OperationsService.cs
├── ApiClient/Generated/
├── Authentication/
├── Authorization/
├── ErrorHandling/
├── Theme/
├── wwwroot/
└── appsettings*.json

src/Event.ControlPlane.Client/
├── Components/Common/
├── Contracts/
├── Pages/
│   ├── Connections/
│   ├── Customers/
│   ├── Deployments/
│   ├── Instances/
│   ├── Operations/
│   ├── Support/
│   └── Audit/
├── Routing/
├── Services/
├── ControlPlaneClientAssembly.cs
└── Extensions/ServiceCollectionExtensions.cs
```

The target folders above evolve from the imported files; agents must not generate empty replacements and then delete the existing source.

### 13.4 Confidential OIDC BFF/session design

- Authorization Code + PKCE with confidential Keycloak client.
- Secure, HttpOnly, appropriately SameSite cookie contains only an opaque session key and minimal cookie ticket state.
- Access and refresh tokens are stored server-side in a session/token store.
- Token refresh is serialized per session to avoid refresh races.
- Logout revokes/cleans server token state and clears cookie.
- Data Protection keys are persisted outside ephemeral container storage with a dedicated application name.
- `UseCookies=false` on pooled outbound API handlers.
- `UserAccessTokenHandler` retrieves the server-side token and attaches Bearer authorization.
- Components never read `HttpContext`; auth state comes from Blazor authentication state/circuit services.
- Unsafe browser HTTP endpoints, if later required for upload/download, use antiforgery and strip browser-controlled privileged headers. Do not add generic YARP for ordinary server-rendered API calls.

### 13.5 MudBlazor and design system

- Use MudBlazor v9 APIs.
- Register Mud services and render `MudThemeProvider`, `MudPopoverProvider`, `MudDialogProvider`, and `MudSnackbarProvider`.
- Define three-tier design tokens, one product theme, and a small set of wrappers (`AppButton`, status badge, confirmation dialog, page header, empty/error/loading panel) only when reused.
- Use CSS isolation and BEM-style classes for component-specific styles.
- Keep ordinary cards at low elevation and avoid ad hoc colors/shadows.
- Use typed confirmation for destructive/high-risk provider operations.

### 13.6 Page/service behavior

- Pages are thin and delegate transport/state behavior to feature services.
- Service wrappers preserve HAL links and expose typed loading/success/error state.
- Mutating controls render only when the resource contains the relevant HAL link.
- Every list/detail page has loading, empty, stale, degraded, unauthorized, and safe error states.
- Long-running operations show persisted server state and can survive navigation/reconnect.
- Do not treat SignalR circuit state as operation truth.

### 13.7 Accessibility and resilience

- Skip link, semantic landmarks, one `h1`, keyboard-visible focus, logical tab order, labelled controls, live regions for operation changes.
- Dialog focus trap/return and keyboard cancellation where safe.
- Color is never the only status signal.
- Error boundaries log correlation information and show safe recovery UI.
- Circuit disconnect/reconnect does not repeat writes; idempotency keys are stable per user action.

### 13.8 Blazor tests

- Characterization tests first for imported route catalogs, current pages, HAL visibility, adapter failures, generated DTO mappings and existing Interactive Server composition.
- bUnit component tests for HAL-gated actions, loading/empty/error states, confirmations, accessibility landmarks, and operation status rendering.
- Host integration tests for login challenge/callback/logout, Secure/HttpOnly cookie settings, server-held tokens, API bearer forwarding, Data Protection persistence, antiforgery for any unsafe browser endpoint, and InteractiveServer-only render mode.
- Playwright smoke later for real Keycloak login, connection setup, preview, operation monitoring, keyboard navigation, and browser console errors.

---

## 14. Serilog and OpenTelemetry

### 14.1 Logging

Serilog is the application logging provider for API, Blazor, migration service, and operation runner. Configure:

- structured JSON/compact console output;
- message templates rather than interpolated log strings;
- correlation ID, trace ID, span ID, request path, actor type/subject, operation ID, deployment ID, and provider action where appropriate;
- environment/service/version resource fields;
- redaction/destructuring policies for HTTP/provider DTOs;
- OTLP or collector route capable of feeding Loki without a duplicate logging pipeline.

Never log raw JWTs, refresh tokens, Coolify tokens, registration challenges, machine credentials, environment variable values, Event business payloads, or unnecessary PII.

### 14.2 Tracing

Configure OpenTelemetry traces for:

- ASP.NET Core inbound requests;
- outbound `HttpClient` calls;
- Npgsql/EF Core;
- custom `ActivitySource` named `Event.ControlPlane`;
- MediatR handler spans;
- provisioning operation/step spans;
- Coolify and Event management dependency spans;
- migration execution.

Expected trace chain:

```text
HTTP request -> authorization -> MediatR handler -> EF transaction
             -> operation enqueue
operation lease -> provider step -> Coolify HTTP -> persistence -> reconciliation
```

Use stable low-cardinality activity names and tags. Provider response bodies and credentials are never recorded.

### 14.3 Metrics

Expose Prometheus-compatible metrics and OTLP export for:

- HTTP request count/duration/errors;
- active requests and Blazor circuits;
- MediatR handler duration;
- EF/Npgsql duration/errors;
- provider request duration/errors/rate-limit responses;
- operations started/completed/failed/cancelled;
- operation lease backlog/age;
- registration accepted/rejected/replayed;
- reconciliation drift count/age;
- health snapshot freshness;
- credential rotation/revocation outcomes;
- support grants active/expired/revoked.

IDs, customer names, URLs, and exception text do not belong in metric labels. Use logs/traces for high-cardinality correlation.

### 14.4 Telemetry verification

Integration tests or a local smoke harness must prove:

- correlation propagates HTTP → MediatR → provider call;
- trace and log IDs align;
- expected metrics increment;
- error ProblemDetails trace ID maps to logs;
- redaction blocks canary secrets from logs/traces/metrics;
- handled exception diagnostics behavior is intentional on .NET 10;
- duplicate log export is not occurring.

---

## 15. Configuration, Secrets, and Validation

### 15.1 Configuration ownership

Separate:

- deployment-managed bootstrap configuration: URLs, ports, connection strings, Keycloak authority/client IDs, proxy trust, telemetry exporter, Data Protection store;
- secret values: DB password, OIDC client secret, encryption/key-store credentials;
- application-managed data: partner/customer/deployment/provider metadata and encrypted connector references;
- one-time deployment values: registration challenge injected into Event and invalid after use.

### 15.2 Options groups

Expected validated options:

```text
DatabaseOptions
KeycloakApiOptions
BlazorOidcOptions
DataProtectionOptions
ForwardedHeadersOptions
CorsOptions                    # only if cross-origin consumers exist
RateLimitOptions
RequestTimeoutOptions
OpenTelemetryOptions
SerilogOptions
CoolifyClientOptions
OperationRunnerOptions
RegistrationOptions
CredentialProtectionOptions
HealthOptions
```

Use `ValidateOnStart` for required deployment settings. Error messages name the missing setting but never print its value.

### 15.3 Browser/API configuration DTOs

The UI may receive only safe metadata such as:

- configured/not configured;
- enabled/disabled;
- last validated timestamp;
- token expiry timestamp;
- discovered team/server identifiers safe for operators;
- capability flags;
- normalized health/error code.

It never receives raw secrets or encrypted blobs.

---

## 16. Local Development, Aspire, and Deployment

### 16.1 AppHost

Use `Event.ControlPlane.AppHost` for local orchestration because the full stack benefits from repeatable PostgreSQL, Keycloak, migration, API, Blazor, and telemetry dependencies. It is a development tool, not a production dependency.

Local resources:

- PostgreSQL for Control Plane;
- Keycloak with a development realm/import;
- migration service;
- API;
- Blazor;
- optional OpenTelemetry Collector, Prometheus, Loki, and Grafana profile;
- optional mock Coolify/Event management services for deterministic development.

Do not depend on Event's AppHost or `Explore.ServiceDefaults`.

### 16.2 ServiceDefaults

The private `Event.ControlPlane.ServiceDefaults` provides only host-agnostic defaults:

- service identity/resource attributes;
- OpenTelemetry registration;
- standard health endpoints/HTTP resilience/service discovery helpers;
- safe default activity/metric conventions.

It must not contain product domain behavior, persistence, authentication policy, or Event-specific code.

### 16.3 Container images

Produce separate images for:

- API;
- Blazor;
- migration service.

Use non-root runtime users, health checks, minimal runtime layers, deterministic builds, SBOM/vulnerability scanning, and no build secrets in layers. AppHost is not a production image.

### 16.4 Coolify bootstrap

Initial deployment remains manual:

1. provision Control Plane PostgreSQL and persistent volumes/secrets;
2. configure Keycloak realm/clients;
3. deploy migration service and wait for success;
4. deploy API with readiness;
5. deploy Blazor with persisted Data Protection keys;
6. configure trusted reverse proxy/HTTPS and API/Blazor URLs;
7. validate login, health, telemetry, and database backup;
8. sign in and create the first Coolify connection using a scoped token;
9. validate discovery before allowing provisioning.

The Control Plane does not provision itself in MVP.

---

## 17. Event Deployment Specification

### 17.1 One built-in typed specification

Define one versioned `EventDeploymentSpecification` in Application/Domain contracts. It is not a catalog or template language. It contains only supported Event deployment decisions, for example:

- deployment mode: shared multi-tenant, dedicated customer/VPS, or isolated project on shared server;
- Event version/image references from approved channels;
- public hostnames;
- database/resource sizing profiles;
- Keycloak mode/endpoint references;
- storage/email/optional infrastructure choices supported by Event;
- managed-mode registration settings;
- backup/retention policy references;
- explicitly allowed feature flags/configuration.

Unknown fields and arbitrary containers/env variables are rejected. Secret values are selected by references, not embedded in the specification.

### 17.2 Preview and reconcile

Before provisioning, calculate a deterministic preview:

- desired resources/actions;
- creates/updates/no-ops/destructive changes;
- secret references affected without secret values;
- compatibility and precondition warnings;
- operation risk classification;
- deterministic specification/revision hash.

Provisioning consumes exactly the approved revision/hash. If desired state changes after preview, a new preview/approval is required.

---

## 18. Cross-Repository Event Integration

Cross-repository work has two distinct responsibilities.

**Implementation migration:**

- import `$EVENT_REPO/Event.ControlPlane.Blazor` and `$EVENT_REPO/Event.ControlPlane.Client` into the private solution before new Control Plane UI work;
- preserve an import manifest and provenance decision;
- leave the public copies in place until the private baseline builds and the misplaced tenant/instance UI has a verified destination;
- port tenant plan, tenant configuration, tenant lifecycle, domains and deployment-mode administration into `Explore.Blazor`/`Explore.Blazor.Client` with characterization/parity tests;
- remove the public Control Plane projects from `Explore.sln`, AppHost profiles, CI/container configuration and public docs only after both private migration and main-UI relocation pass;
- use no compatibility package or shared-source shim between repositories.

**Managed-instance protocol:** the public Event repository requires a separate implementation slice. It must retain full independent administration and add only optional managed-mode capabilities:

- managed mode disabled by default;
- narrow management API;
- registration client and secure credential storage;
- aggregate health/version/compatibility reporting;
- upgrade preflight/postflight;
- limited maintenance/backup coordination;
- support grant validation;
- deep links into Event admin;
- no private Control Plane project/package references.

Cross-repository contracts must be documented and compatibility-tested. Control Plane should reject incompatible Event management API versions before destructive operations. The private plan may name public Event changes, but implementation and verification occur as an explicit public-repository workstream.

---

## 19. Implementation Phases

Each phase is a reviewable vertical slice. Exact checkbox-level work appears in `control-plane-blazor-v1-tasks.md`.

### Phase 0: Private repository contract and provenance

**Goal:** establish a legally and technically safe repository foundation.

**Primary files:** root governance/build files and `docs/` listed in Section 3.

**Acceptance:**

- private licensing/commercial notice and provenance decision are recorded, including the exact treatment of both existing Control Plane projects;
- `AGENTS.md` defines private-repo rules without copying Event tenant assumptions;
- SDK/build/package policy is pinned;
- `Event.ControlPlane.slnx` exists;
- a source commit/file manifest and move strategy are approved before import.

**Validation:** `dotnet --version`, solution parse, locked restore once projects exist, documentation link check.

**Rollback:** delete bootstrap-only generated files; no data/schema exists.

### Phase 1: Source-preserving Control Plane import and private solution baseline

**Goal:** move the existing `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client` source into the private repository, add both to the new solution, characterize current behavior, replace public project dependencies, and establish the compiling private baseline. This phase precedes fleet-specific feature work.

**Primary files:** imported project trees under `src/`, `Event.ControlPlane.slnx`, migration manifest, characterization tests, private ServiceDefaults/auth/secrets replacements, workflows.

**Acceptance:**

- a dedicated import commit records both source trees before semantic refactoring;
- both projects appear in `Event.ControlPlane.slnx` and preserve Interactive Server + RCL composition;
- characterization tests lock route registration, representative page rendering, HAL gating, adapter mapping and auth/session behavior;
- `Event.Web.BffHosting`, `Explore.Secrets`, `Explore.ServiceDefaults` and public Event project references are replaced by private equivalents;
- generated client build configuration no longer reads `$EVENT_REPO/schemas/openapi.json` after the private API contract is available;
- imported projects build in the private solution; architecture tests reject reintroduction of public project references;
- CI restores/builds/runs exact current-slice tests.

**Validation:** source manifest/hash check, locked restore, Release build, migration characterization tests, architecture tests, Interactive Server host smoke.

**Rollback:** restore the import commit and migration manifest; public source remains untouched until the final removal phase.

### Phase 2: UI scope split and independent platform skeleton

**Goal:** classify imported UI feature-by-feature, port misplaced instance/tenant administration to the main Event UI, retain/adapt the fleet shell, and create the remaining private Domain/Application/Persistence/Infrastructure/API/ServiceDefaults/MigrationService/AppHost project skeleton.

**Acceptance:** no tenant-admin route remains privately owned without an explicit temporary migration marker; ported public UI has parity tests; private fleet routes are named; project dependency tests pass; no existing Control Plane source is silently discarded.

**Rollback:** keep imported pages behind disabled navigation until public parity is proven; do not delete source during an incomplete port.

### Phase 2B: Domain and Application kernel

**Goal:** implement core aggregates, ports, CQRS conventions, pipeline behaviors, DTOs, and authorization abstractions after the migrated UI boundary is explicit.

**Acceptance:** domain is framework-free; Application has no Persistence/Infrastructure references; unit tests prove invariants and request behavior.

**Rollback:** additive code removal before schema/API contracts are published.

### Phase 3: PostgreSQL persistence and migration ownership

**Goal:** implement DbContext, mappings, repositories, UoW, migrations, operation queue, idempotency, outbox, secret metadata, and migration service.

**Acceptance:** clean-database migration and Testcontainers suites pass; operation lease/replay/concurrency semantics are proven.

**Rollback:** reverse only unapplied local migrations; applied environments receive corrective migrations.

### Phase 4: API platform, ProblemDetails, health, and observability

**Goal:** stand up an unauthenticated internal API shell with production middleware, Serilog, OTel, health, and rate/time limits before product endpoints.

**Acceptance:** middleware order is tested; health/metrics/log/trace behavior is secret-safe; dependency failures map to RFC7807.

**Rollback:** disable optional exporters/features; preserve API core and schema.

### Phase 5: Keycloak authentication and authorization

**Goal:** protect human and machine surfaces with independent schemes/policies and resource authorization.

**Acceptance:** real Keycloak integration tests prove issuer/aud/azp/lifetime, policy denial, safe diagnostics, and scheme separation.

**Rollback:** no endpoint may be exposed by rollback; revert entire protected feature slice or keep deny-all.

### Phase 6: OpenAPI, Swagger, HAL, and generated client

**Goal:** publish a stable checked-in API contract and generated server-side Blazor client.

**Acceptance:** schema generation is deterministic; stale schema fails CI; auth/ProblemDetails/HAL schemas are correct; generated client compiles.

**Rollback:** revert endpoint/schema/client atomically.

### Phase 7: Interactive Server Blazor BFF and MudBlazor shell

**Goal:** evolve the migrated host/RCL into secure private login/logout, fleet layout/theme/navigation, Control Plane API transport, wrappers, error handling and accessibility foundation without replacing started work.

**Acceptance:** no browser token; Client remains an RCL and contains no WASM host; InteractiveServer only; cookie/session/Data Protection behavior tested; imported and new HAL-gated actions work; tenant/instance admin routes have moved to the public main UI.

**Rollback:** Blazor deployment can be withdrawn without affecting API/persistence.

### Phase 8: Secure Coolify connection and discovery

**Goal:** configure, validate, rotate, disable, and inspect a scoped Coolify connection.

**Acceptance:** token never reaches browser/storage/logs in plaintext; discovery is typed; disabled/degraded states remove HAL lifecycle actions; adapter tests cover rate/error behavior.

**Rollback:** disable/revoke connector token; no Event resource mutation is in scope yet.

### Phase 9: Typed Event deployment specification and preview

**Goal:** create customer/deployment flows and deterministic Event-only previews without applying changes.

**Acceptance:** same inputs produce same preview/hash; arbitrary resources/env are rejected; preview contains risk and no secret values.

**Rollback:** remove draft specifications/previews; provider remains read-only.

### Phase 10: Public Event managed-mode prerequisites

**Goal:** add the narrow management API, registration client, optional managed mode, compatibility reporting, and independent Event-admin completion in the public repository.

**Acceptance:** Event still deploys/administers with Control Plane absent; managed mode is opt-in; cross-repo compatibility contract passes.

**Rollback:** disable managed mode and registration; standalone Event behavior remains unchanged.

### Phase 11: Durable provisioning, registration, and reconciliation

**Goal:** apply approved preview through durable Coolify operations, deploy Event, exchange the one-time registration challenge, and reconcile state.

**Acceptance:** restart/retry does not duplicate resources; replay fails; partial failure is recoverable; observed/desired drift is visible and audited.

**Rollback:** typed compensating actions or operator-guided cleanup; never delete unknown/pre-existing provider resources.

### Phase 12: One-instance operations

**Goal:** health/version snapshots, restart/redeploy, backup status, upgrade preflight/postflight, credential rotation, incidents, and deep links.

**Acceptance:** operations are asynchronous/idempotent/audited/HAL-gated; failure preserves recovery evidence; business-data access remains absent.

**Rollback:** disable individual lifecycle capabilities without unregistering the instance.

### Phase 13: Partner multi-customer and multi-instance operations

**Goal:** customer/deployment grouping, fleet views, quota ceilings, support grants, audit, and commercial attribution evidence for one partner.

**Acceptance:** every record/operation is partner/customer/deployment attributable; no billing engine; no cross-partner scope; support grants expire/revoke and are audited.

**Rollback:** disable fleet aggregate views/exports; instance operations remain intact.

### Phase 14: Production hardening and legacy removal

**Goal:** CI/container hardening, Coolify bootstrap, backup/restore, upgrade drill, telemetry dashboards/runbooks, and removal of obsolete public-repo Control Plane projects after feature parity.

**Acceptance:** private stack independently deploys/restores/upgrades; public Event build has no private references; standalone Event and managed Event smoke tests pass.

**Rollback:** keep legacy public projects until private replacement and main Event admin migration are verified; removal is a separate clean pre-v1 change with no compatibility shim.

### Phase 15: Explicitly deferred evolution

Only after measured demand:

- outbound Event agent/controller for restricted inbound environments;
- mTLS or Keycloak client credentials for machine trust;
- BYOC-specific orchestration;
- second infrastructure provider and then a minimal provider abstraction;
- standalone operation worker when API-hosted runner limits are measured;
- cross-partner tenancy;
- contracted full-case moderation transfer.

---

## 20. Testing Strategy

### 20.1 Test ownership matrix

| Project | Required coverage |
|---|---|
| Architecture.Tests | dependency direction, project naming, namespace conventions, CQRS placement, forbidden Event references, API/Blazor composition boundaries, Client-as-RCL boundary, InteractiveServer-only prohibition of WASM/InteractiveAuto |
| Migration.CharacterizationTests | imported route catalog, representative existing pages, common wrappers, adapter HAL/error mappings, generated-client assumptions, auth/session composition before decoupling |
| Domain.UnitTests | aggregate invariants, state transitions, registration/operation rules, value objects, concurrency-independent behavior |
| Application.UnitTests | handlers, manual validation, authorization, DTO mapping, specifications, pipeline behaviors, preview determinism, error mapping |
| Persistence.IntegrationTests | PostgreSQL mappings/migrations/repos/UoW/concurrency/idempotency/outbox/leases/challenge replay/secrets metadata |
| Infrastructure.IntegrationTests | Coolify/Event clients, resilience, rate limits, credential protection, redaction, dependency errors |
| API.IntegrationTests | middleware, ProblemDetails, Keycloak JWT/policies, HAL, OpenAPI, rate limits, health, registration, idempotency |
| Blazor.ComponentTests | MudBlazor pages/components, HAL affordances, confirmation, accessibility, loading/error states |
| Blazor.IntegrationTests | OIDC/cookies/server token store/API forwarding/Data Protection/InteractiveServer/antiforgery where applicable |
| End-to-end browser tests | real login, connection setup, preview, provision/registration status, operation recovery, accessibility/console smoke |

### 20.2 Canonical future commands

```bash
dotnet restore --locked-mode
dotnet build --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Architecture.Tests/Event.ControlPlane.Architecture.Tests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Migration.CharacterizationTests/Event.ControlPlane.Migration.CharacterizationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Domain.UnitTests/Event.ControlPlane.Domain.UnitTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Application.UnitTests/Event.ControlPlane.Application.UnitTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Persistence.IntegrationTests/Event.ControlPlane.Persistence.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Infrastructure.IntegrationTests/Event.ControlPlane.Infrastructure.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.API.IntegrationTests/Event.ControlPlane.API.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Blazor.ComponentTests/Event.ControlPlane.Blazor.ComponentTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Blazor.IntegrationTests/Event.ControlPlane.Blazor.IntegrationTests.csproj --configuration Release --verbosity quiet
```

Only run commands for test projects that exist in the current slice. Update this list if project names change.

### 20.3 Manual QA gates

Before calling a vertical slice complete, exercise its real surface:

- API: run process, call happy and denied/failure paths, inspect ProblemDetails and telemetry;
- Blazor: real browser login/navigation/action, keyboard path, browser console, reconnect behavior;
- persistence: migrate a fresh PostgreSQL and restore a backup fixture;
- Coolify: controlled test connection and preview before mutation; then one disposable Event stack for provisioning;
- registration: success, expiry, replay, wrong deployment, attempt exhaustion, rotation/revocation;
- operations: crash/restart runner mid-step and prove safe resume/reconciliation.

---

## 21. Security and Privacy Acceptance

The product may not ship until these conditions are proven:

- browser storage/network never contains access/refresh/provider/machine secrets;
- Coolify token is least-privilege, encrypted/referenced, rotatable, revocable, and redacted;
- registration challenge is hash-only, short-lived, deployment-bound, attempt-limited, and atomically single-use;
- API validates Keycloak issuer/aud/azp/lifetime and fails closed;
- resource authorization occurs in API/Application and HAL actions fail closed;
- unsafe cookie-auth browser endpoints enforce antiforgery;
- forwarded headers trust only configured proxies;
- health/OpenAPI/logs/traces/metrics contain no secrets or Event business payloads;
- support and break-glass authority are separate, time/scoped, real-actor, and audited;
- direct Event database access is absent by architecture test and deployment configuration review;
- fleet database contains only operational/commercial attribution metadata by default;
- backup/restore includes encrypted credentials and persisted Data Protection keys without exposing them.

---

## 22. Risks and Detection

| Risk | Detection | Mitigation/owner |
|---|---|---|
| Existing Control Plane source is copied into the private repository without a reviewed basis. | provenance review, import manifest, git history/source comparison | Product owner/legal + technical lead before Phase 1 import |
| Greenfield replacement discards substantial started work. | import manifest compared with private source; review of deleted routes/contracts/pages | Phase 1 requires source-first import and characterization before refactoring |
| Misplaced tenant/instance UI is either lost or remains in the private fleet product. | route/service ownership matrix and public UI parity tests | port to main Event UI before deleting private copies |
| Control Plane becomes a generic PaaS. | endpoint/domain/UI review finds arbitrary resources/env/shells | reject scope; typed Event specification only |
| Browser or telemetry leaks secrets. | canary secret tests across HTML/network/log/trace/metric/health | security owner; central redaction and server-only stores |
| Operation retries duplicate provider resources. | crash/retry integration and disposable Coolify tests | persisted steps, idempotency, reconciliation, external references |
| API replicas race migrations. | multi-replica startup test | dedicated migration service and readiness ordering |
| API-hosted runner cannot meet load/reliability needs. | lease backlog age, provider latency, restart frequency | extract worker only after threshold is measured |
| Keycloak outage locks operators out. | OIDC readiness/degraded state and runbook drill | documented provider-console recovery; no secret bypass login |
| Data Protection key loss invalidates sessions/secrets. | restart/restore test with persisted keys | durable key store, backup, dedicated application name |
| Event and Control Plane contracts drift. | compatibility/OpenAPI tests across supported versions | explicit management API version/compatibility matrix |
| Fleet DB accumulates Event business data. | schema/DTO/audit review and data inventory | bounded snapshots and deny-by-default ingestion |
| Commercial attribution is mistaken for billing truth. | product/docs/API review | label as evidence; legal/finance systems own settlement |
| Cross-partner data leakage after future SaaS expansion. | deferred architecture review | do not enable cross-partner tenancy in initial model |
| UI circuit state is treated as operation truth. | reconnect/crash QA | persisted operation state and server query refresh |
| Coolify API changes break provisioning. | adapter contract tests and compatibility probe | normalized adapter errors, capability snapshot, version support matrix |

---

## 23. Definition of Done

The workstream is complete only when:

1. Both existing Control Plane projects have been imported into `Event.ControlPlane.slnx`, their useful work is preserved by characterization tests, and the private repository builds independently with no public Event project/package references.
2. Clean Architecture and CQRS boundaries are enforced by architecture tests.
3. PostgreSQL migrations, migration service, repositories, UoW, idempotency, outbox, durable operation leases, and registration replay defenses are integration-tested.
4. The API provides Keycloak JWT authentication, resource authorization, HAL, deterministic OpenAPI/schema generation, Swagger documentation, RFC7807 errors, health, rate limiting, Serilog, and OpenTelemetry.
5. Blazor preserves the migrated host plus Client RCL, renders exclusively through InteractiveServer, uses confidential OIDC BFF/session handling, and exposes no browser tokens.
6. A scoped Coolify connection can be created, validated, rotated, disabled, and used through typed Event-only APIs.
7. An approved deterministic Event deployment preview can be provisioned through restart-safe operations.
8. A disposable Event instance automatically registers using a single-use challenge and receives separate directional credentials.
9. Health/version/restart/redeploy/backup/upgrade-preflight operations are asynchronous, idempotent, audited, and HAL-gated.
10. Partner/customer/deployment/instance attribution exists without implementing billing or arbitrary business data collection.
11. Standalone Event remains fully deployable and administrable without Control Plane.
12. Manual Coolify bootstrap, backup/restore, credential rotation, failed operation recovery, and upgrade runbooks have been exercised.
13. Public-repository Control Plane projects are removed only after private source migration, instance-admin UI relocation, and behavior parity are proven.
14. Canonical architecture, API, security, configuration, operations, and self-hosting docs match shipped behavior.

---

## 24. Workstream Maintenance Contract

Every implementation agent must update all three files after a meaningful slice:

- **plan:** only when architecture, scope, phases, risks, commands, or definition of done changes;
- **context:** current progress first, verified facts, decisions, validation baseline, blockers, and dated handoff;
- **tasks:** check completed atomic work immediately, add discovered tasks under the correct phase, and preserve exact verification evidence.

Rules:

1. Never mark a target file or behavior as implemented without verifying it in the private repository.
2. Preserve the distinction between public Event evidence and private Control Plane implementation.
3. Record exact command results, not “tests passed” without project/count.
4. Do not silently expand into catalogs, generic infrastructure management, cross-partner tenancy, or Event business administration.
5. If a dependency or API decision changes, update plan, context, tasks, and relevant canonical docs in the same slice.
6. Any source copied from Event requires a recorded provenance/licensing decision.
7. Keep the simplest architecture that meets current requirements: retain the existing Client RCL, but add no WASM host, second UI host, worker, plugin framework, broker, or distributed cache without measured need.

---

## 25. Progress Reporting Contract

Implementation progress reports must state:

- phase and completed vertical behavior;
- architecture/data/control flow introduced;
- exact files/projects changed;
- security/privacy implications;
- migrations/configuration/operations impact;
- automated verification with counts;
- manual QA performed through the real surface;
- blockers, pre-existing failures, and deferred scope.

The implementation starts at Phase 0 and then moves both existing Control Plane projects as the first code-bearing phase. It must not start by scaffolding replacement UI or deleting imported instance/tenant features. Preserve, characterize, decouple, relocate misplaced ownership, then evolve the fleet API and UI.

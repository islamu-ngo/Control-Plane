<!-- ABOUTME: Current implementation context and handoff for the private ISLAMU Event Control Plane. -->
<!-- ABOUTME: Distinguishes verified public-repository source from the planned private migration and fleet architecture. -->

# ISLAMU Event Control Plane Context

**Last Updated:** 2026-07-10 Europe/Brussels
**Workstream:** `dev/active/control-plane-blazor-v1/`
**Private implementation repository:** `/home/amir/ISLAMU/Github/Event-Control-Plane`
**Public source and integration repository:** `/home/amir/ISLAMU/Github/Event`
**Current phase:** Planning complete; Phase 0 implementation has not started
**Implementation status:** No Control Plane product code has been imported into the private repository and no private build has run

---

## 1. Current Progress

The architecture and migration plan has been rewritten as a full-stack implementation blueprint after an extensive audit of the public ISLAMU Event API, persistence, authentication, OpenAPI, observability, and Blazor implementation.

The most important correction is now authoritative: the private product does **not** start with replacement UI scaffolding. The existing public-repository projects are substantial started work and are the first code-bearing migration assets:

- `$EVENT_REPO/Event.ControlPlane.Blazor`
- `$EVENT_REPO/Event.ControlPlane.Client`

Implementation begins by recording provenance, importing both project trees intact into the private repository, preserving the original import in a dedicated commit, and adding characterization tests before semantic refactoring. The imported host remains fully Interactive Server. The imported Client remains a Razor class library loaded by the host through `AddAdditionalAssemblies`; it does not become a WebAssembly application.

No implementation migration has occurred in this planning session. The private repository currently contains only repository metadata, its minimal README, and this active workstream.

### Completed planning work

- [x] Established the private commercial product boundary and public Event independence.
- [x] Verified the private repository is the implementation destination.
- [x] Audited the mature Event Clean Architecture, CQRS, EF Core/PostgreSQL, API, Keycloak, OpenAPI, HAL, Blazor BFF, Serilog, OpenTelemetry, health, test, and operations patterns.
- [x] Audited the existing `Event.ControlPlane.Blazor` host and `Event.ControlPlane.Client` RCL.
- [x] Classified existing Control Plane source as move, adapt, relocate, or retire-after-parity.
- [x] Expanded the implementation plan into project, runtime, security, persistence, API, UI, observability, testing, operations, and phased-delivery decisions.
- [x] Kept Coolify as the first and only MVP infrastructure provider.
- [x] Preserved Event-only scope and rejected catalogs, product plugins, arbitrary PaaS features, and direct Event database access.

### Not started

- [ ] Private repository governance and licensing/provenance decision.
- [ ] `Event.ControlPlane.slnx` and build/package baseline.
- [ ] Source import of the two existing Control Plane projects.
- [ ] Characterization tests.
- [ ] Replacement of public Event project dependencies.
- [ ] Relocation of tenant/instance administration UI into the main Event product.
- [ ] Private Domain/Application/Persistence/Infrastructure/API projects.
- [ ] PostgreSQL schema or migration service.
- [ ] Keycloak clients, API auth, BFF session implementation, or machine trust.
- [ ] Coolify adapter, provisioning, registration, reconciliation, or fleet operations.

---

## 2. Quick Resume

The next implementation agent should:

1. Read `control-plane-blazor-v1-plan.md`, this context, and `control-plane-blazor-v1-tasks.md` completely.
2. Start at Phase 0. Create the private repository contract, commercial/licensing notice, provenance decision, SDK/build/package baseline, and `Event.ControlPlane.slnx`.
3. Produce a source manifest for both public Control Plane projects, including commit SHA, file list, hashes, generated-file classification, and licensing treatment.
4. Import both projects intact into `src/Event.ControlPlane.Blazor/` and `src/Event.ControlPlane.Client/` in one dedicated import commit before semantic edits.
5. Add migration characterization tests for route registration, representative MudBlazor pages, HAL affordance gating, adapter mappings, and auth/session composition.
6. Replace `Event.Web.BffHosting`, `Explore.Secrets`, `Explore.ServiceDefaults`, and direct public Event API generation with private equivalents only after characterization evidence exists.
7. Port tenant plans, tenant configuration, tenant lifecycle, domains, and instance deployment-mode administration into the public main Event Blazor product before deleting those private copies.
8. Continue the phased private API/database/auth/OpenAPI/Blazor/Coolify implementation only after the imported baseline builds independently.

Do not scaffold an empty replacement Blazor app, delete the imported Client RCL, hand-edit the generated 5+ MB API client, or remove public source before private import and public UI parity are proven.

---

## 3. Repository Variables

Use these names consistently in commands and documentation:

```text
$CONTROL_PLANE_REPO = /home/amir/ISLAMU/Github/Event-Control-Plane
$EVENT_REPO         = /home/amir/ISLAMU/Github/Event
```

The private repository is authoritative for Control Plane implementation after migration. The public repository remains authoritative for the Event product, its management API, independent self-hosting, and all tenant/instance business administration.

---

## 4. Verified Existing Control Plane Source

### 4.1 `Event.ControlPlane.Blazor`

Verified source in `$EVENT_REPO/Event.ControlPlane.Blazor/`:

- `Event.ControlPlane.Blazor.csproj` targets .NET 10, owns MudBlazor/Serilog packages and custom NSwag generation, and references the Client RCL plus public Event helper projects.
- `Program.cs` already configures Serilog, MudBlazor, cascading authentication, server-side HTTP clients with `SocketsHttpHandler.UseCookies=false`, the generated API client, adapter registrations, antiforgery, auth/security/proxy middleware, and Interactive Server components.
- `Components/App.razor` renders `HeadOutlet` and `Routes` with `InteractiveServer`.
- `MapRazorComponents<App>().AddInteractiveServerRenderMode().AddAdditionalAssemblies(ControlPlaneClientAssembly.Value)` proves the intended server host plus RCL composition already works conceptually.
- `Clients/EventApiClient.g.cs` is a generated client of more than 5 MB and must remain generated, never manually maintained.
- `Services/ControlPlaneApiAdapter.cs` is roughly 950 lines and implements six service interfaces across overview, tenant, domain, operations, plans, and tenant configuration behavior.
- `Services/ControlPlaneBffCookieSessionHandler.cs` and the current host wiring provide started BFF/session behavior that requires characterization before decoupling.
- The host currently depends on `Event.Web.BffHosting`, `Explore.Secrets`, `Explore.ServiceDefaults`, and the public Event API schema. Those are temporary migration facts, not target dependencies.

### 4.2 `Event.ControlPlane.Client`

Verified source in `$EVENT_REPO/Event.ControlPlane.Client/`:

- It is a .NET 10 Razor class library with MudBlazor and ASP.NET Core Components packages.
- `ControlPlaneClientAssembly.cs` exposes the RCL assembly for route/component discovery.
- `Components/Common/` contains reusable MudBlazor presentation wrappers.
- `Contracts/` contains HAL, result, severity, overview, operations, tenant, plan, domain, and tenant-configuration models.
- `Routing/` contains the route catalog, descriptors, keys, and route constants.
- `Services/` contains six feature interfaces and unconfigured default implementations.
- `Pages/Overview` and parts of `Pages/Operations` contain reusable operational shell/presentation behavior.
- `Pages/Plans`, `Pages/TenantConfiguration`, `Pages/Tenants`, `Pages/Domains`, related navigation, and related contracts/services implement Event tenant/instance administration that belongs in the main Event product.
- Existing layout/navigation language still says “Instance console,” “Tenant console,” and “Instance administration.” That ownership is obsolete and must not survive as private product scope.

### 4.3 Existing tests

No dedicated Control Plane test projects were found in the public repository. This makes characterization tests a migration prerequisite rather than optional cleanup.

---

## 5. Source Disposition Matrix

| Source area | Import action | Final ownership |
|---|---|---|
| Blazor `Program.cs`, root components, layout shell, auth redirect, Dockerfile, static assets | Move intact, then characterize | Private Control Plane host, adapted and decoupled |
| Client RCL project and assembly discovery | Move intact | Private server-rendered RCL |
| Common components, HAL/result/error models, route infrastructure | Move intact and test | Retain/adapt privately when product-neutral |
| Overview and reusable operations presentation | Move and characterize | Adapt to partner/customer/deployment/managed-instance fleet views |
| `ControlPlaneApiAdapter` generic HAL/error/result mapping | Characterize before extraction | Retain in smaller private feature adapters |
| Generated Event API client and NSwag configuration | Preserve as generated-source evidence | Replace generation input with private Control Plane OpenAPI contract |
| BFF/session wiring | Characterize | Replace public helper dependencies with private Keycloak/cookie/token/Data Protection implementation |
| Plans, tenant configuration, tenant lifecycle, domains, deployment-mode business administration | Import temporarily so nothing is lost | Port to public `Explore.Blazor`/`Explore.Blazor.Client`, verify parity, then remove privately |
| Embedded/shared-host assumptions and obsolete console labels | Preserve in import commit | Retire after tests and route ownership migration |

There is no shared-source or compatibility-shim end state. Public copies remain only until the private import and public UI relocation are verified, then the obsolete public Control Plane projects are removed in a dedicated pre-v1 change.

---

## 6. Authoritative Decisions

### 6.1 Product and commercial boundary

- Control Plane is optional private commercial software for ISLAMU and approved Event hosting partners.
- It manages ISLAMU Event deployments only.
- Public Event remains independently deployable and fully administrable without Control Plane.
- Tenant admins never use Control Plane. Instance admins do not need it.
- The initial installation has one partner/operator boundary and may manage many customers and Event instances.
- Commercial attribution is immutable evidence only. Billing, invoicing, payments, tax, pricing, and revenue-share formulas stay outside the product.

### 6.2 Repository and dependency boundary

- Private target solution: `$CONTROL_PLANE_REPO/Event.ControlPlane.slnx`.
- Target SDK: .NET SDK `10.0.300` unless changed by an explicit decision.
- Both existing UI projects move first and retain their names.
- Private production projects must not reference public Event projects/packages after the decoupling phase.
- Event architecture/code is evidence. Copying source beyond the approved project import requires a recorded provenance/licensing decision.
- Cross-repository runtime integration uses HTTP contracts and deployment artifacts only.

### 6.3 Architecture boundary

- Domain is framework-free.
- Application references Domain and owns CQRS requests, handlers, DTOs, ports, specifications, and resource authorization.
- Persistence implements EF Core/Npgsql repositories, UoW, migrations, idempotency, outbox, and durable operation storage.
- Infrastructure implements Coolify, Event management, secrets, credentials, clock, ID, and external adapters.
- API and Blazor are independent composition roots.
- Client remains a Razor class library used by the Interactive Server host.
- A dedicated migration service applies PostgreSQL migrations before API readiness.
- The API initially hosts the persisted operation runner; a standalone worker is deferred until measured load requires it.

### 6.4 Blazor boundary

- Render mode is Interactive Server only.
- There is no WASM host and no InteractiveAuto mode.
- Browser tokens are forbidden.
- The confidential OIDC BFF stores tokens server-side and gives the browser only a Secure HttpOnly session cookie.
- MudBlazor v9 remains the UI foundation.
- UI feature wrappers call a generated private Control Plane API client.
- HAL `_links` are the only client-side mutation affordance authority.

### 6.5 Data boundary

Fleet PostgreSQL stores only operational metadata required for partner/customer/deployment/managed-instance lifecycle, provisioning, registration, credentials, health/version/backup snapshots, incidents, support, audit, and commercial attribution.

It does not store Event users, attendees, event content, tenant settings, organizations, groups, reports, moderation evidence, or other Event business aggregates by default. Control Plane never reads an Event instance database.

### 6.6 Provider boundary

- Coolify is the only MVP infrastructure provider.
- The product exposes typed Event lifecycle operations, not arbitrary Coolify resources.
- There is one built-in versioned Event deployment specification, not a catalog or plugin system.
- Provider credentials are server-side, least-privilege, encrypted or externally referenced, expiring/rotatable/revocable, and absent from browser/log/trace/metric/health output.

### 6.7 Registration and machine trust

- Registration challenges are random, short-lived, deployment-bound, hash-only, attempt-limited, single-use, and atomically consumed.
- Event-to-Control-Plane and Control-Plane-to-Event credentials are separate directional credentials with independent scopes, rotation, and revocation.
- Human OIDC sessions, registration challenges, provider tokens, and machine credentials are distinct authentication classes.
- No permanent bidirectional shared secret is permitted.

---

## 7. Target Solution at a Glance

```text
Event.ControlPlane.slnx
├── src/Event.ControlPlane.Domain
├── src/Event.ControlPlane.Application
├── src/Event.ControlPlane.Persistence
├── src/Event.ControlPlane.Infrastructure
├── src/Event.ControlPlane.ServiceDefaults
├── src/Event.ControlPlane.API
├── src/Event.ControlPlane.Blazor               # migrated Interactive Server host
├── src/Event.ControlPlane.Client               # migrated server-rendered RCL
├── src/Event.ControlPlane.MigrationService
└── src/Event.ControlPlane.AppHost

tests/
├── Event.ControlPlane.Architecture.Tests
├── Event.ControlPlane.Migration.CharacterizationTests
├── Event.ControlPlane.Domain.UnitTests
├── Event.ControlPlane.Application.UnitTests
├── Event.ControlPlane.Persistence.IntegrationTests
├── Event.ControlPlane.Infrastructure.IntegrationTests
├── Event.ControlPlane.API.IntegrationTests
├── Event.ControlPlane.Blazor.ComponentTests
└── Event.ControlPlane.Blazor.IntegrationTests
```

Test projects are created only when the corresponding production slice exists, except architecture and migration characterization tests, which protect the initial import.

---

## 8. Runtime Flows to Preserve

### Human operator

```text
Browser -> Interactive Server Blazor -> circuit feature service
        -> generated private API client -> server-held bearer token
        -> Control Plane API -> MediatR -> persistence/provider port
        -> HAL response -> MudBlazor UI gates actions by links
```

### Provisioning

```text
Authorized idempotent command -> deterministic preview/hash
-> persisted ProvisioningOperation + audit -> commit
-> API-hosted runner leases operation -> typed Coolify step
-> persist attempt/result -> retry/reconcile/terminal outcome
```

### Registration

```text
Deployment-bound challenge -> server-side Event environment injection
-> Event registration request -> atomic challenge consume
-> separate directional credentials -> health/version reconciliation
```

Process memory, a Blazor circuit, Coolify UI state, and browser state are never operation truth. PostgreSQL is the durable operation source of truth.

---

## 9. Verification Baseline

### Verified in this planning session

- The public Event architecture and existing Control Plane projects were inspected directly.
- The private plan parses as Markdown and records the migration-first architecture.
- The target private repository currently has no buildable product solution.
- The existing public host is already configured for Interactive Server rendering.
- No dedicated existing Control Plane tests were found.

### Not yet verifiable

- Private `dotnet restore`, build, architecture tests, characterization tests, or runtime smoke: no private solution/product projects exist yet.
- Source hash/import parity: source manifest is a Phase 0 task.
- Private Keycloak, PostgreSQL, OpenAPI, MudBlazor, Serilog, OpenTelemetry, Coolify, registration, or recovery behavior: target only.

Implementation agents must record exact command output and test counts here after each completed slice. Do not convert target expectations into current-state claims.

---

## 10. Risks and Blockers

| Risk | Current state | Required response |
|---|---|---|
| Private import violates AGPL/commercial provenance expectations | Open owner/legal decision | Resolve and record before Phase 1 import |
| Greenfield scaffolding discards substantial started work | Prevented by current plan, not yet enforced in code | Source manifest, dedicated import commit, characterization tests |
| Existing private UI keeps duplicated tenant/instance admin | Known in current source | Port publicly, prove parity, then remove privately |
| Public helper dependencies remain after move | Known in current project references | Replace with private implementations before Phase 1 completion |
| Generated client is manually edited or tied to Event schema | Known migration hazard | Preserve generated evidence; regenerate from private schema |
| Client RCL is mistaken for WASM app | Known terminology risk | Architecture test InteractiveServer-only host/RCL boundary |
| Secrets leak through browser or observability | Target security risk | Server-only credential stores and canary redaction tests |
| Provider retries duplicate resources | Target reliability risk | Durable steps, leases, idempotency, external refs, reconciliation |
| Event/Control Plane contracts drift | Cross-repo lifecycle risk | Checked-in OpenAPI and compatibility matrix/tests |
| Fleet DB accumulates Event business data | Privacy risk | Schema/DTO data inventory and deny-by-default ingestion |

The provenance/licensing decision is the only pre-import owner blocker. Technical implementation can be planned, but source must not be copied into the private repository until that decision is recorded.

---

## 11. Dated Handoff

**2026-07-10 Europe/Brussels**

Planning is complete and implementation has not started. The next agent begins at Phase 0, creates the private repository contract and provenance record, then imports the existing public `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client` projects intact as Phase 1. The agent must preserve the Interactive Server host/RCL composition, add characterization tests before refactoring, remove public Event project dependencies, and relocate duplicated Event business administration into the public main UI before evolving the retained private shell into the fleet Control Plane.

Read the full plan for project-level architecture and `control-plane-blazor-v1-tasks.md` for the atomic execution order. Do not skip directly to Coolify, PostgreSQL, or a new API shell before the source-preserving migration baseline is secured.

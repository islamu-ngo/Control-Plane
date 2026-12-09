<!-- ABOUTME: Tracks the Control Plane UI migration split between private fleet operations and public Event administration. -->
<!-- ABOUTME: Defines ownership, destinations, parity evidence, and HAL-gated deletion rules for imported Blazor UI copies. -->

# Control Plane Migration

## Phase 2.1 Ownership Inventory

This inventory covers the imported `src/Event.ControlPlane.Client` route/page/service/contract surface and the private host navigation that currently exposes it. It is a planning and parity artifact only; it does not claim that any public port or private fleet replacement is complete.

The split is:

- Private Control Plane keeps only fleet operations: partner/customer/deployment/managed-instance overview, durable operations, provider health, provisioning, registration, lifecycle, backup, incident, support, audit, and attribution surfaces.
- Public Event owns Event business administration: plans, tenant configuration, tenants, domains, tenant navigation, and deployment-mode business admin.
- UI action affordances must continue to come from server-provided HAL `_links`; Blazor must not infer Edit/Delete/Run/Create visibility from local roles, claims, or route guards.

## Imported Surface Coverage

| Imported group | Imported route/page files | Service and contract files | Phase 2 ownership | Public or private destination | Required parity and HAL evidence before deleting private copy |
|---|---|---|---|---|---|
| Overview | `src/Event.ControlPlane.Client/Pages/Overview/ControlPlaneOverviewPage.razor`; route key/path in `src/Event.ControlPlane.Client/Routing/ControlPlaneRouteKeys.cs` and `src/Event.ControlPlane.Client/Routing/ControlPlaneRoutes.cs` | `src/Event.ControlPlane.Client/Services/IControlPlaneOverviewService.cs`; `src/Event.ControlPlane.Client/Contracts/ControlPlaneOverview.cs`; mapped by `src/Event.ControlPlane.Blazor/Services/ControlPlaneApiAdapter.cs` | Private fleet candidate | Replace current instance-admin copy with private fleet overview under the future private Client RCL, still served by `src/Event.ControlPlane.Blazor/Components/Routes.razor` and `src/Event.ControlPlane.Blazor/Program.cs` Interactive Server composition. Rename away from `ISLAMU Control Plane` instance-console wording when fleet API contracts exist. | Characterization must prove the current page fails closed when the adapter is unavailable and renders warning/status cards from server data. New private tests must prove fleet overview cards are populated from private Control Plane HAL/resources, not Event tenant DTOs. No public deletion is needed for this group until legacy public Control Plane projects are retired. |
| Operations status presentation | `src/Event.ControlPlane.Client/Pages/Operations/ControlPlaneOperationsPage.razor` operations-status section | `src/Event.ControlPlane.Client/Services/IControlPlaneOperationsService.cs`; `src/Event.ControlPlane.Client/Contracts/ControlPlaneOperationsModels.cs`; `src/Event.ControlPlane.Client/Contracts/ControlPlaneSeverity.cs`; shared HAL primitives in `ControlPlaneHal*.cs` | Reusable private fleet candidate | Keep the status-list/card presentation pattern in the private RCL, but feed it from private fleet operation snapshots, provider health, operation leases, retries, incidents, and backup/version snapshots. | Characterization must cover status, warning, metric rendering, empty state, and adapter-unavailable state. Private parity must prove status rows are derived from private API HAL resources and do not expose Event tenant payloads or direct Event database state. |
| Deployment-mode business admin | Deployment-mode runbook and transition form inside `src/Event.ControlPlane.Client/Pages/Operations/ControlPlaneOperationsPage.razor` | `ControlPlaneDeploymentModeRunbook.cs`; `IControlPlaneOperationsService.TransitionDeploymentModeAsync`; `ControlPlaneLinkRelations.TransitionToMultiTenant` and `TransitionToSingleTenant`; adapter calls `TransitionControlPlaneDeploymentModeAsync` | Public Event ownership | Existing candidate: `Explore.Blazor.Client/Pages/Admin/Instance/Components/InstanceGovernanceSection.razor` and route `Explore.Blazor.Client/Pages/Admin/Instance/InstanceAdminSettings.razor`. Proposed focused destination: `Explore.Blazor.Client/Pages/Admin/Instance/Components/InstanceDeploymentModeRunbookSection.razor` if the current governance section becomes too large. | Public component/integration parity must cover runbook loading, allowed/blocked target modes, typed confirmation, operator reason, success/error reload, and absence of transition controls when the runbook lacks the transition HAL link. Public API/HAL evidence must show `_links.transition-to-multi-tenant` and `_links.transition-to-single-tenant` are emitted only by server authorization and state rules. Delete the private runbook section only after those public tests pass. |
| Plans list and detail | `src/Event.ControlPlane.Client/Pages/Plans/ControlPlanePlansPage.razor`; `src/Event.ControlPlane.Client/Pages/Plans/ControlPlanePlanDetailPage.razor`; routes `/admin/instance/plans` and `/admin/instance/plans/{Key}` | `src/Event.ControlPlane.Client/Services/IControlPlanePlanService.cs`; `src/Event.ControlPlane.Client/Contracts/ControlPlanePlanModels.cs`; HAL relations `create`, `self`, `create-version-draft`, `update-version-draft`, `publish`, `archive`, `clone`, `validate`, `preview-diff` | Public Event ownership | Proposed public destination: `Explore.Blazor.Client/Pages/Admin/Instance/Plans/InstancePlanListPage.razor` and `Explore.Blazor.Client/Pages/Admin/Instance/Plans/InstancePlanDetailPage.razor`, registered from `Explore.Blazor.Client/Routes.razor` under `/admin/instance/plans` and `/admin/instance/plans/:key`. Service adapter should live in `Explore.Blazor.Client/Services/ControlPlane/ControlPlaneApiAdapter.cs` or a new Event-owned plan admin service if that adapter is split. | Public parity must cover list empty/error states, HAL-gated create/detail affordances, detail version table, settings/quota display, draft edit, validate, publish, archive, clone, and diff preview behavior. HAL evidence must include collection/item/detail `_links` for every action; tests must assert buttons are absent when links are missing even for an admin user. After parity, remove private plan pages, plan service methods, plan models, plan relations, and adapter mappings. |
| Tenant effective configuration | `src/Event.ControlPlane.Client/Pages/TenantConfiguration/ControlPlaneTenantConfigurationPage.razor`; route `/admin/instance/tenants/{TenantId}/configuration` | `src/Event.ControlPlane.Client/Services/IControlPlaneTenantConfigurationService.cs`; `ControlPlaneTenantConfigurationModels.cs`; `IControlPlanePlanService` assignment methods; relations `override`, `lock`, `unlock`, `apply`, `rollback`, `switch-plan` | Public Event ownership | Proposed public destination: `Explore.Blazor.Client/Pages/Admin/Instance/Tenants/InstanceTenantConfigurationPage.razor`, linked from the public tenant admin/list flow. Reuse existing settings patterns from `Explore.Blazor.Client/Pages/Admin/Tenant/Components/*` where they already cover tenant settings, branding, navigation, storage, public experience, render policy, and support evidence. | Public parity must cover effective setting/quota rendering, sensitive-value masking, source/lock-source display, override edit/save/cancel, lock/unlock, plan assignment display, apply, rollback, and reload-on-success. HAL evidence must prove `_links.override`, `_links.lock`, `_links.unlock`, `_links.apply`, `_links.rollback`, and `_links.switch-plan` are server/state/authorization derived. Delete private configuration page/contracts only after all action-absence tests pass. |
| Tenants lifecycle | `src/Event.ControlPlane.Client/Pages/Tenants/ControlPlaneTenantsPage.razor`; route `/admin/instance/tenants` | `src/Event.ControlPlane.Client/Services/IControlPlaneTenantService.cs`; `ControlPlaneTenantModels.cs`; relations `create`, `provision`, `suspend`, `archive`, `purge`; adapter lifecycle calls | Public Event ownership | Existing partial destination: `Explore.Blazor.Client/Pages/Admin/Instance/Components/InstanceTenantsSection.razor` inside `Explore.Blazor.Client/Pages/Admin/Instance/InstanceAdminSettings.razor`. Proposed complete destination: `Explore.Blazor.Client/Pages/Admin/Instance/Tenants/InstanceTenantsPage.razor` if the current settings section cannot host HAL-gated lifecycle safely. | Public parity must cover list loading/empty/error, create affordance, activate/provision, suspend, archive, purge scheduling with typed slug confirmation and operator reason, command result messaging, and reload on success. HAL evidence must show collection/item links and tests must verify destructive actions disappear when `_links.purge` or related links are absent. Remove private tenant page/service/model/adapter lifecycle methods only after public parity passes. |
| Domains | `src/Event.ControlPlane.Client/Pages/Domains/ControlPlaneDomainsPage.razor`; route `/admin/instance/domains` | `src/Event.ControlPlane.Client/Services/IControlPlaneDomainService.cs`; `ControlPlaneDomainModels.cs`; relations `verify`, `test`, `retry` | Public Event ownership | Existing partial destination: `Explore.Blazor.Client/Pages/Admin/Instance/Components/InstanceDomainSection.razor`; tenant-domain related destination: `Explore.Blazor.Client/Pages/Admin/Tenant/Components/TenantDomainSection.razor`. Proposed complete destination: `Explore.Blazor.Client/Pages/Admin/Instance/Domains/InstanceDomainsPage.razor` for inventory plus verification/test/retry actions. | Public parity must cover domain inventory, purpose/status/target/guidance, empty/error states, and HAL-gated verify/test/retry controls. HAL evidence must show domain item `_links.verify`, `_links.test`, and `_links.retry`; tests must assert controls stay hidden without links. Delete private domain page/service/model only after public route parity and action-absence tests pass. |
| Tenant navigation placeholders | `src/Event.ControlPlane.Blazor/Components/Pages/TenantConsoleSectionPage.razor`; `ControlPlaneRoutes.TenantRoot`; tenant route keys and `ControlPlaneRouteCatalog.TenantNavigation`; tenant branch in `src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor` | Route-only shell; no live service contract except catalog metadata | Public Event ownership | Existing public destinations: `Explore.Blazor.Client/Pages/Admin/Tenant/TenantAdminSettings.razor`, `Explore.Blazor.Client/Pages/Admin/Tenant/Navigation.razor`, `Explore.Blazor.Client/Pages/Admin/Tenant/FooterSettings.razor`, and `Explore.Blazor.Client/Pages/Admin/Tenant/Components/*`. Public route registration already lives in `Explore.Blazor.Client/Routes.razor` for `/admin/tenant/settings`; proposed tenant-scoped route additions must live there, not in the private host. | Public parity must cover each tenant navigation target that remains product scope: settings, branding, moderation, users/members, footer/navigation, reports, events, and policies. Private deletion requires proving the public routes are reachable through public navigation and unavailable when server/HAL capability denies them. Remove `TenantConsoleSectionPage`, tenant route constants/keys, `TenantNavigation`, and tenant sidebar rendering from the private host after parity. |
| Private placeholder fleet sections | `src/Event.ControlPlane.Blazor/Components/Pages/ControlPlaneSectionPage.razor`; routes `/admin/instance/onboarding`, `/health`, `/storage`, `/jobs`, `/security`, `/policies`; navigation from `ControlPlaneRouteCatalog.Navigation` | Route-only placeholder surface | Private only if converted to fleet operations; otherwise remove | Keep only sections that map to private fleet capabilities and are exposed by private API/HAL capability: onboarding/provisioning, health, operations/jobs, security/credentials, policies/governance. Storage belongs private only for fleet backup/snapshot metadata, not Event tenant storage settings. | Before any section appears in private navigation, server capability must advertise it through a private API/HAL capability response. Tests must prove placeholders are hidden when unavailable and no local role check can reveal unfinished pages. If a placeholder has no fleet use, delete the route and nav entry instead of porting it. |
| Shared components and HAL/result primitives | `src/Event.ControlPlane.Client/Components/Common/*`; `ControlPlaneCommandResult.cs`; `ControlPlaneResult.cs`; `ControlPlaneHal.cs`; `ControlPlaneHalLink.cs`; `IControlPlaneHalResource.cs`; `ControlPlaneLinkRelations.cs` | Used by all imported pages and adapters | Split by use | Keep product-neutral presentation wrappers and HAL helpers privately if still useful. Public Event ports should move or reimplement only the minimal component/contract pieces they need inside `Explore.Blazor.Client`, avoiding a shared private dependency. | Deletion from private requires no remaining private page/service references. Public parity must retain the rule that action controls use `_links` only. Do not keep a compatibility shim just to preserve old imported namespaces. |
| Generated Event API adapter/client bridge | `src/Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs`; `src/Event.ControlPlane.Blazor/nswag.json`; `src/Event.ControlPlane.Blazor/Services/ControlPlaneApiAdapter.cs`; public analog `Explore.Blazor.Client/Services/ControlPlane/ControlPlaneApiAdapter.cs` | Maps generated Event DTOs into imported RCL contracts | Temporary bridge only | Private target is a generated private Control Plane API client after private OpenAPI exists. Public target is Event-owned generated client and Event-owned adapters in `Explore.Blazor.Client`. | Before deleting private Event DTO mappings, tests must prove public Event UI covers Event admin behavior and private fleet UI uses only private API contracts. The generated client remains generated evidence and must not be hand-edited. |

## Public Destination Notes

`Explore.Blazor.Client/Routes.razor` currently registers the imported control-plane overview, tenants, domains, and operations routes with `RequireMultiTenantAdmin()`, plus existing admin settings routes for `/admin/instance/settings` and `/admin/tenant/settings`. Future public port work should move Event business admin routes into `Explore.Blazor.Client` pages and route registrations, then remove the `Event.ControlPlane.Client` project reference from public `Explore.Blazor.Client/Explore.Blazor.Client.csproj` and `Explore.Blazor/Explore.Blazor.csproj`.

Likely public homes are:

- Instance-level Event administration: `Explore.Blazor.Client/Pages/Admin/Instance/`.
- Tenant-level Event administration: `Explore.Blazor.Client/Pages/Admin/Tenant/`.
- Existing public BFF host shell and embedded control-plane routing evidence: `Explore.Blazor/Components/ControlPlane/`, to be removed when public no longer references the imported RCL.
- Existing public adapter evidence: `Explore.Blazor.Client/Services/ControlPlane/ControlPlaneApiAdapter.cs`, to be split or retired when Event-owned services replace imported contracts.

## Private Fleet Navigation Rule

Unfinished private fleet navigation must be hidden by server capability, not local assumptions.

Target rule:

1. The private API returns a fleet navigation/capability HAL resource for the current operator and selected fleet context.
2. The private Blazor host renders a nav item only when that resource contains the matching relation or item.
3. Route guards may still protect routes, but they are not the source of truth for visible affordances.
4. A route reached directly without capability returns a server-derived forbidden/not-found state with no mutation controls.
5. Component tests must include an authorized user with missing HAL links to prove actions and nav entries remain hidden.

Until that server capability exists, the private host should keep fleet routes absent or disabled placeholders out of primary navigation. Do not expose `/admin/instance/*` placeholders just because the operator has an admin role.

## Public Repo Dirty-State Constraint

As of this inventory, `/home/amir/ISLAMU/Github/Event` is dirty and includes unrelated work across notifications, Listmonk/web-push, generated clients, docs, lock files, and deleted `dev/active/control-plane-blazor-v1/*` files. Public UI port workers must:

- run `git -C /home/amir/ISLAMU/Github/Event status --short` before editing;
- inspect any public destination file before changing it, especially `Explore.Blazor.Client/Routes.razor`, `Explore.Blazor.Client/Extensions/ServiceCollectionExtensions.cs`, `Explore.Blazor.Client/Pages/Admin/Instance/*`, `Explore.Blazor.Client/Pages/Admin/Tenant/*`, `Explore.Blazor.Client/Services/ControlPlane/ControlPlaneApiAdapter.cs`, and `Explore.Blazor/Components/ControlPlane/*`;
- preserve unrelated edits and generated output they did not create;
- avoid wholesale copies over public files;
- stage or report only their own public-port changes;
- keep public Event independently self-hostable and never add a dependency from public Event to private Control Plane code.

## Deletion Checklist

Before deleting any private copy marked public-owned:

1. Public destination page/service/contract exists in `Explore.Blazor` or `Explore.Blazor.Client`.
2. Public route is registered in `Explore.Blazor.Client/Routes.razor` or the current public router equivalent.
3. Public adapter/service calls the Event API/BFF contract, not private Control Plane contracts.
4. Public component/integration parity tests cover loading, empty, error, success, and each mutation/control path.
5. HAL contract evidence identifies the exact `_links` relations used for every visible action.
6. Tests prove controls are hidden when the `_links` relation is absent, regardless of local role/claim state.
7. Private characterization tests are updated to expect removal or absence of the old route.
8. Private route catalog, layout nav, service interface, contract model, adapter mapping, and generated-client call sites have no remaining references.

## Manual Inventory Evidence

Private imported route/page groups inspected:

- `src/Event.ControlPlane.Client/Pages/Overview/ControlPlaneOverviewPage.razor`
- `src/Event.ControlPlane.Client/Pages/Operations/ControlPlaneOperationsPage.razor`
- `src/Event.ControlPlane.Client/Pages/Plans/ControlPlanePlansPage.razor`
- `src/Event.ControlPlane.Client/Pages/Plans/ControlPlanePlanDetailPage.razor`
- `src/Event.ControlPlane.Client/Pages/TenantConfiguration/ControlPlaneTenantConfigurationPage.razor`
- `src/Event.ControlPlane.Client/Pages/Tenants/ControlPlaneTenantsPage.razor`
- `src/Event.ControlPlane.Client/Pages/Domains/ControlPlaneDomainsPage.razor`
- `src/Event.ControlPlane.Blazor/Components/Pages/TenantConsoleSectionPage.razor`
- `src/Event.ControlPlane.Blazor/Components/Pages/ControlPlaneSectionPage.razor`

Private imported services/contracts/navigation inspected:

- `src/Event.ControlPlane.Client/Services/IControlPlaneOverviewService.cs`
- `src/Event.ControlPlane.Client/Services/IControlPlaneOperationsService.cs`
- `src/Event.ControlPlane.Client/Services/IControlPlanePlanService.cs`
- `src/Event.ControlPlane.Client/Services/IControlPlaneTenantConfigurationService.cs`
- `src/Event.ControlPlane.Client/Services/IControlPlaneTenantService.cs`
- `src/Event.ControlPlane.Client/Services/IControlPlaneDomainService.cs`
- `src/Event.ControlPlane.Client/Services/UnconfiguredControlPlaneClient.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlaneOverview.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlaneOperationsModels.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlaneDeploymentModeRunbook.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlanePlanModels.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlaneTenantConfigurationModels.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlaneTenantModels.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlaneDomainModels.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlaneHal.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlaneHalLink.cs`
- `src/Event.ControlPlane.Client/Contracts/ControlPlaneLinkRelations.cs`
- `src/Event.ControlPlane.Client/Routing/ControlPlaneRoutes.cs`
- `src/Event.ControlPlane.Client/Routing/ControlPlaneRouteKeys.cs`
- `src/Event.ControlPlane.Client/Routing/ControlPlaneRouteCatalog.cs`
- `src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor`
- `src/Event.ControlPlane.Blazor/Components/Routes.razor`
- `src/Event.ControlPlane.Blazor/Program.cs`
- `src/Event.ControlPlane.Blazor/Services/ControlPlaneApiAdapter.cs`

Public read-only destination evidence inspected:

- `Explore.Blazor.Client/Routes.razor`
- `Explore.Blazor.Client/Extensions/ServiceCollectionExtensions.cs`
- `Explore.Blazor.Client/Services/ControlPlane/ControlPlaneApiAdapter.cs`
- `Explore.Blazor.Client/Pages/Admin/Instance/InstanceAdminSettings.razor`
- `Explore.Blazor.Client/Pages/Admin/Instance/Components/InstanceAdminSettingsLayout.razor`
- `Explore.Blazor.Client/Pages/Admin/Instance/Components/InstanceTenantsSection.razor`
- `Explore.Blazor.Client/Pages/Admin/Instance/Components/InstanceDomainSection.razor`
- `Explore.Blazor.Client/Pages/Admin/Instance/Components/InstanceGovernanceSection.razor`
- `Explore.Blazor.Client/Pages/Admin/Tenant/TenantAdminSettings.razor`
- `Explore.Blazor.Client/Pages/Admin/Tenant/Navigation.razor`
- `Explore.Blazor.Client/Pages/Admin/Tenant/FooterSettings.razor`
- `Explore.Blazor/Components/ControlPlane/EmbeddedControlPlaneRoutes.razor`
- `Explore.Blazor/Components/ControlPlane/EmbeddedControlPlaneLayout.razor`

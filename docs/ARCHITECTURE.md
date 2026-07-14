<!-- ABOUTME: Describes the private Control Plane architecture boundary before source import. -->
<!-- ABOUTME: Keeps public Event self-hostability separate from private operator tooling. -->

# Architecture

Last Updated: 2026-07-12 Europe/Brussels

## Boundary

Event Control Plane is private operator tooling for ISLAMU Event. The public Event repository remains the self-hostable product and must not depend on private code from this repository.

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

The fleet shell has one main landmark, a skip link, route-heading focus, bounded live result regions, exact-phrase confirmations for high-impact HAL-advertised commands, and a root correlation-only error boundary that recovers on navigation. Circuit reconnection never replays a mutation. It explicitly warns that an in-flight result may be unknown and requires a manual reload followed by resource refresh before retry.

The one active `PartnerAccount` owns finite operational capacity and a monotonic revision. Customer lifecycle, onboarding, profile creation, managed-instance adoption, and operation scheduling serialize count-and-write decisions with one partner-scoped PostgreSQL advisory transaction lock. Dedicated onboarding reserves instance capacity through its durable active root operation and order link before an instance exists; worker materialization swaps that reservation for the pending managed instance atomically under the same lock. Active-operation ceilings count logical root workflows, excluding a deployment child only through its exact order/active-parent linkage, so a dedicated coordinator and its internal provider operation consume one slot. Capacity is private hosting safety policy; it does not reuse or reinterpret Event tenant plan quotas. Archived customers remain attributable and readable but fail closed for new work.

Audit evidence carries required partner attribution plus exact customer/deployment attribution when applicable. Commercial attribution carries the same required partner boundary and a unique append-only `(partner, fact_key)` identity; the older deployment/type/reference/time index is lookup-only. Deployment remains optional only for a legitimately deploymentless adopted instance. Dedicated completion, adoption, and tenant-binding completion produce idempotent facts without monetary calculations. The migration derives historical ownership only from one provable partner and typed local resource relationships, aborting on ambiguity or inconsistent ownership. Fleet and customer summary reads join only bounded local hosting evidence; they do not read Event users, events, content, or tenant business payloads.

## Generated source

`Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs` remains a generated migration artifact until the private OpenAPI client replacement is complete. Review it as generated source, never as hand-authored application code.

## Keycloak ownership

The AppHost realm import is an isolated development fixture and includes test clients, test users, localhost callbacks, and development-only credentials. Production deployments must not import it.

For a managed Event deployment that already owns an `ISLAMU` realm, `docker/keycloak/provision-control-plane-client.sh` applies a private additive extension after the core realm exists. The extension owns the `event-control-plane-api` audience client, the human `islamu-event-control-plane` confidential BFF client, a separate confidential service-account client for partner website/ERP automation, their non-overlapping scopes, the `control-plane-operator` realm role, and their mappers. Each partner automation client carries a provisioned UUIDv7 `partner_account_id` claim and cannot use human, Event-directional, or Coolify credentials. Reconciliation strips inherited default/optional scope associations only from that machine client before attaching the exact private scope set. The extension never creates a realm, deletes resources, or assigns the operator role to users.

## Dedicated onboarding execution

Dedicated onboarding is a coordinator operation over an already-approved `EventDeploymentRevision`; it does not duplicate provider logic. The partner preview persists an immutable `ClientOnboardingDedicatedPreview` receipt that binds partner, customer, approved profile, canonical request, deployment revision, specification/preview hashes, connection capability evidence, and target server. The order copies those exact hashes and rejects `MultiTenant` or changed evidence before scheduling.

The coordinator checkpoints a pending `ManagedEventInstance` and registration challenge identity, atomically creates or reuses the encrypted bootstrap token, then schedules one internal `ProvisioningOperation` using the existing typed Coolify project/environment/service/configure/start/readback steps. Polling the child operation, Event registration, health, and postflight uses lease deferral without consuming mutation attempts. Completion creates explicit provider bindings with ownership/provenance, stores the health snapshot, completes the onboarding order and callback in one transaction, and exposes the managed instance and public administration entry through HAL.

The migration introducing this model refuses to infer missing hashes for legacy dedicated orders or operation bindings. It also refuses a downgrade while any dedicated receipt or execution evidence exists; operators must reconcile or export that evidence instead of accepting a lossy schema transition.

## Delegated lifecycle and observability

Managed-instance restart and redeploy remain at-most-once Coolify mutations. A successful provider dispatch advances the durable operation to `state.reconcile`; it does not mark the operation healthy or complete. The reconciliation step performs only authenticated Event reads and requires an observation newer than the provider dispatch, no more than two minutes old, and matching the registered Event identity, deployment mode, version, management API, registration state, and `Healthy` state. Only that Event-owned evidence completes the operation as `InSync`. Missing or stale observations retry the read step without repeating Coolify; exhausted, incompatible, or unhealthy results finish as `Drifted` with bounded attempts, snapshots, audit, and incidents.

Operational incidents use `(partner, managed instance, code)` as their non-null unresolved identity. Deployment scope is optional so adopted instances remain first-class. Repeated evidence is idempotent, transitions are audited, and fresh reconciliation resolves the corresponding incident instead of an operator manually asserting recovery. The instance detail read merges only typed persisted operation, Event snapshot, backup snapshot, provider-binding, and incident evidence into a bounded timeline.

The current verified Coolify contract does not provide a stable bound database backup identity, a managed-service log identity, or an authenticated deployment/backup/server webhook contract. Backup trigger/read integration, generic logs, and webhook ingestion therefore remain unavailable and expose no mutation HAL. Upgrade execution is also not implemented; Event remains the owner of application preflight/postflight, and the Control Plane exposes only current compatibility evidence and the public Event administration deep link.

## Production deployment boundary

`compose.production.yaml` first runs a networkless production-input validator, then deploys PostgreSQL, an additive private Keycloak provisioner job, a one-shot migration service, the API with its durable workers, and the Interactive Server Blazor BFF. The migration and provisioner jobs must complete successfully before API starts; workers start with API but claim work only after their dependency gate passes, and Blazor waits for API readiness. API metrics listen on internal management port `9090` and return `404` on public port `8080`. Coolify remains responsible for proxy/TLS/container execution, and the existing Keycloak deployment remains responsible for the core realm.

The API and Blazor images run non-root with read-only-compatible root filesystems. Writable state is explicit: PostgreSQL, API Data Protection keys, protected connector/machine/callback/registration credentials, BFF Data Protection keys, and opaque BFF sessions. OTLP/Prometheus route telemetry to operator-owned systems; no telemetry database, Event stack, Docker engine, backup engine, or reverse proxy is bundled into the Control Plane application.

## Dependency direction

Until a later plan changes it explicitly:

1. Public Event remains buildable and self-hostable without this repository.
2. Private Control Plane may consume public Event APIs/contracts through explicit references.
3. Public Event must not reference private Control Plane projects, packages, or paths.

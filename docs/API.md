<!-- ABOUTME: Defines the private Control Plane HTTP contract, authentication boundaries, and HAL discipline. -->
<!-- ABOUTME: Distinguishes inbound credentials from outbound Event and Coolify connector credentials. -->

# Control Plane API

Last Updated: 2026-07-13 Europe/Brussels

## Inbound authentication

The native OpenAPI document describes only credentials the Control Plane API actually accepts:

| Credential | Accepted surface | Required binding |
|---|---|---|
| Human bearer token | Operator and support endpoints | Exact issuer/audience, allowlisted human BFF `azp`, `control-plane.operator`, and `control-plane-operator` role |
| Partner-machine bearer token | Partner onboarding/customer automation endpoints | Exact issuer/audience, allowlisted partner client `azp`, UUIDv7 `partner_account_id`, and the endpoint's exact automation scope |
| `X-Registration-Challenge` | Dedicated Event registration completion only | Active exact challenge; the token is not accepted on any other route |

`X-Control-Plane-Key` is a Control-Plane-to-Event outbound credential. Coolify tokens are outbound connector credentials. Neither is an inbound Control Plane API authentication scheme.

## Governed support access

`X-Support-Grant-ID` augments an already authenticated human operator; it never replaces or changes the caller's identity. The header is accepted only on managed-instance detail, managed-instance status reconciliation, and provisioning-operation detail. It is not accepted on partner-machine, callback, registration, Coolify, credential, tenant, or Event business-administration routes.

A grant is bound to one partner, customer, managed instance, real operator, reason, ticket, access mode, finite action set, start, and expiry of at most eight hours. Read-only grants cannot reconcile status. Successful authorization records a same-transaction audit entry before the requested action executes. Expiry and revocation are durable; there is no impersonation or secret bypass.

## HAL and authorization

HAL is the client source of truth for mutation affordances. Every `POST`, `PUT`, `PATCH`, or `DELETE` endpoint carries a relation from the central mutation registry, and startup fails if a shipped mutation lacks registered metadata. Response links are emitted only through that allowlist and only after Application authorization/state checks. Clients must not infer actions from roles, claims, or local lifecycle rules.

## Provider reconciliation

Ordinary human operators can request read-only Coolify reconciliation with `POST /api/managed-event-instances/{id}/provider:reconcile` and read the newest bounded evidence with `GET /api/managed-event-instances/{id}/provider-reconciliations?maximumCount=20`. These routes do not accept partner-machine authority or `X-Support-Grant-ID`. The managed-instance resource and reconciliation resources advertise the `reconcile-provider` HAL relation only while the current deployment connection has the required typed read capabilities.

Reconciliation verifies the exact deployment/customer/connection scope and the stored project, environment, service, and server references, bindings, ownership, and creator operation before calling Coolify. A successful read persists only hashes, closed drift codes, ownership, and timestamps. Materially identical observations within the two-minute observation bucket reuse one immutable snapshot; changed observations create history, with at most 100 snapshots retained per instance.

The checked Coolify schema provides typed project, environment, server, service, configuration, and domain readback. Database and backup responses remain untyped placeholders, while the available logs route identifies applications rather than the managed Compose service. Those capabilities are reported unavailable with stable reason codes and are not approximated by generic repair or mutation routes.

## Fleet and customer lifecycle

Human operators read the bounded attributed operations projection through `GET /api/fleet`. Closed filters cover customer, registration, Event deployment mode, health, provider reconciliation, unresolved incidents, and evidence freshness; deterministic sort and paging are applied after local evidence enrichment. The response reports when its 500-instance candidate ceiling truncated the projection.

Customer create, update, archive, and restore require `Idempotency-Key`. Update and lifecycle transitions also require the current monotonic revision. Archived customers remain readable with their deployments, instances, operations, incidents, and support evidence at `GET /api/customers/{id}/summary`, but no new profiles, onboarding, deployment provisioning, or managed-instance operations may be scheduled for them. HAL advertises `update`, `archive`, or `restore` only for the current server state.

The active partner owns a finite capacity policy for customers, managed instances per customer, active operations, active onboarding per customer, provider profiles per customer, and operations per deployment. `POST /api/partners/capacity-policy` uses optimistic revision and refuses ceilings below current usage. Every count-and-write path runs under the partner-scoped PostgreSQL transaction advisory lock.

## Evidence export

`GET /api/evidence/export` produces deterministic `application/x-ndjson` for an inclusive time range of at most 366 days. Optional customer, deployment, resource type, and resource ID filters use persisted attribution columns. The export stops at the requested count, the hard 1,000-record ceiling, or 1 MiB, and emits only the closed metadata allowlist; it never serializes arbitrary stored metadata, Event business payloads, or provider credentials. `X-Evidence-Record-Count`, `X-Evidence-Byte-Count`, `X-Evidence-Truncated`, `X-Evidence-Max-Records`, and `X-Evidence-Max-Bytes` describe the exact streamed result.

Commercial records are append-only facts with a partner-scoped unique fact key. Dedicated-instance completion, existing-instance adoption, and tenant-binding completion emit idempotent facts after validating the exact partner/customer/instance/deployment ownership. Deployment is null only for legitimately deploymentless adopted instances; facts contain no amount, price, invoice, payment, tax, or settlement calculation.

## Errors and operational policy

Failures use RFC 7807 with stable `type`, `code`, HTTP status, request instance, trace ID, timestamp, and correlation ID when present. Transport JSON/request failures, validation, authorization, conflicts/concurrency, rate limits, and request timeouts have stable mappings; unhandled exceptions do not expose internal details.

Read, write, and registration routes use endpoint-scoped rate policies. Requests use a bounded timeout; durable provider work is scheduled through idempotent operations rather than executed inside the request timeout.

## Contract generation

Run the pinned generator after DTO or endpoint metadata changes:

```bash
bash scripts/generate-control-plane-contracts.sh
```

It regenerates the native private OpenAPI document, the Blazor Control Plane client, and the Coolify client from `src/Event.ControlPlane.Client/nswag.json`. Generated files must not be hand-edited. The release/CI stale and determinism gate is:

```bash
bash scripts/check-generated-contracts.sh
```

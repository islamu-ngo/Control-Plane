<!-- ABOUTME: Defines the private Control Plane HTTP contract, authentication boundaries, and HAL discipline. -->
<!-- ABOUTME: Distinguishes inbound credentials from outbound Event and Coolify connector credentials. -->

# Control Plane API

Last Updated: 2026-10-19 Europe/Brussels

## Inbound authentication

The native OpenAPI document describes only credentials the Control Plane API actually accepts:

| Credential | Accepted surface | Required binding |
|---|---|---|
| Human bearer token | Operator and support endpoints | Exact issuer/audience, allowlisted human BFF `azp`, `control-plane.operator`, and `control-plane-operator` role |
| Partner-machine bearer token | Partner onboarding/customer automation endpoints | Exact issuer/audience, allowlisted partner client `azp`, UUIDv7 `partner_account_id`, and the endpoint's exact automation scope |
| `X-Registration-Challenge` | Dedicated Event registration completion only | Active exact challenge; the token is not accepted on any other route |

`X-Control-Plane-Key` is a Control-Plane-to-Event outbound credential. Coolify tokens are outbound connector credentials. Neither is an inbound Control Plane API authentication scheme.

## Operator enrollment and administration

Coarse-admitted Keycloak humans are enrolled in the private database as `Pending`. `GET /api/operators/me` exposes only the caller's exact subject-bound enrollment and accepts Pending or Active profiles; every other human operator route remains Active-only. Keycloak roles do not activate an account or assign product authority.

Only an active private Owner can list or read operator accounts, activate a Pending account, enable or disable an account, or grant and revoke the fixed `Owner`, `Administrator`, `OperationsEngineer`, `SupportEngineer`, and `Auditor` roles. Each write carries the expected monotonic revision and is serialized with the locked initialization singleton; EF `xmin` remains the final persistence concurrency check. The final active Owner cannot be disabled or lose Owner. There is no runtime break-glass route.

Operator resources emit `activate`, `enable`, `disable`, `grant-role`, and `revoke-role` links only from Application-approved actions for the current caller and target state. A relation is absent when the action is unsafe or unauthorized; clients must not reconstruct role or last-Owner rules locally.

## First-owner initialization

All initialization endpoints require the bootstrap human policy: a real Keycloak human with the coarse operator role/scope and an exact private Pending profile, or the already-Active closing Owner for idempotent status/replay. They use the registration rate limit and bounded request timeout.

| Endpoint | Purpose | Success |
|---|---|---|
| `GET /api/initialization` | Read authenticated initialization state and HAL actions | `200`; open state advertises proof, claim, and secret rotation, closed state only `self` |
| `POST /api/initialization/proof` | Constant-time deployment-secret verification and random subject-bound ten-minute proof issuance | `200` with proof and expiry for server-to-server BFF use |
| `POST /api/initialization/owner` | Consume the exact proof, activate the Pending account as Owner, and close initialization atomically | `200`; same Owner replay reports `alreadyClaimed` |
| `POST /api/initialization/secret` | Verify and replace the deployment secret while initialization remains open | `204` |

Browser setup uses the authenticated, antiforgery-protected `POST /auth/bootstrap/proof` and `POST /auth/bootstrap/owner` BFF routes. The first accepts only a bounded form `deploymentSecret`; the second accepts no browser proof. The BFF stores the proof only inside the encrypted server ticket and returns no credential material. Stable RFC 7807 codes distinguish `bootstrap_closed`, `bootstrap_invalid`, `bootstrap_expired`, `bootstrap_consumed`, and `bootstrap_conflict` without echoing input.

Closure is permanent. Setup relations disappear, secret rotation returns `bootstrap_closed`, and final-Owner recovery is not an API operation.

## Governed support access

`X-Support-Grant-ID` augments an already authenticated human operator; it never replaces or changes the caller's identity. The header is accepted only on managed-instance detail, managed-instance status reconciliation, and provisioning-operation detail. It is not accepted on partner-machine, callback, registration, Coolify, credential, tenant, or Event business-administration routes.

A grant is bound to one partner, customer, managed instance, real operator, reason, ticket, access mode, finite action set, start, and expiry of at most eight hours. Read-only grants cannot reconcile status. Successful authorization records a same-transaction audit entry before the requested action executes. Expiry and revocation are durable; there is no impersonation or secret bypass.

## HAL and authorization

HAL is the client source of truth for mutation affordances. Every `POST`, `PUT`, `PATCH`, or `DELETE` endpoint carries a relation and exact HTTP method from the central mutation registry, and startup fails if either is missing, unknown, or mismatched. Response links are emitted only through that explicit contract and only after Application authorization/state checks; customer `update` uses `PUT`, while current action endpoints declare `POST`. Clients must not infer actions from roles, claims, or local lifecycle rules.

Authorization absence, denial, and dependency failure are distinct. A missing or wrong-owner resource returns `404`; policy denial of an existing resource returns `403`; inability to obtain a Cerbos decision returns `503` with code `authorization_service_unavailable`. An unavailable or incomplete batch emits no mutation links and never falls back to local rules or Keycloak roles. Self and read links remain ordinary navigation, while clients continue to treat mutation links as the only action authority.

The native OpenAPI transformer declares the `application/problem+json` 503 contract on both protected bearer surfaces, including customer and fleet routes. Anonymous and registration-challenge authentication are not relabeled as bearer authorization. Runtime-document and real HTTP failure tests guard the distinction; generated-client currency is checked separately and does not prove provider availability.

## Webhook management

`POST /api/webhooks/portal-access` is the only webhook-management operation. It requires the partner-machine onboarding-create policy, creates or reuses the authenticated partner's opaque Svix application mapping, and returns only an absolute HTTPS App Portal URL plus its expiry. The URL expires after 15 minutes and the response carries `Cache-Control: no-store` and `Pragma: no-cache`; neither the Svix API token nor an endpoint signing secret is returned.

The previous custom subscription create/list/get/rotate/revoke routes, delivery-read routes, and request types are absent from OpenAPI. Partners manage endpoint URLs and endpoint signing secrets inside Svix through the explicitly scoped portal. Provider unavailability returns stable `503` without exposing a provider response body.

## Provider reconciliation

Ordinary human operators can request read-only Coolify reconciliation with `POST /api/managed-event-instances/{id}/provider:reconcile` and read the newest bounded evidence with `GET /api/managed-event-instances/{id}/provider-reconciliations?maximumCount=20`. These routes do not accept partner-machine authority or `X-Support-Grant-ID`. The managed-instance resource and reconciliation resources advertise the `reconcile-provider` HAL relation only while the current deployment connection has the required typed read capabilities.

Reconciliation verifies the exact deployment/customer/connection scope and the stored project, environment, service, and server references, bindings, ownership, and creator operation before calling Coolify. A successful read persists only hashes, closed drift codes, ownership, and timestamps. Materially identical observations within the two-minute observation bucket reuse one immutable snapshot; changed observations create history, with at most 100 snapshots retained per instance.

The checked Coolify schema provides typed project, environment, server, service, configuration, and domain readback. Database and backup responses remain untyped placeholders, while the available logs route identifies applications rather than the managed Compose service. Those capabilities are reported unavailable with stable reason codes and are not approximated by generic repair or mutation routes.

## Fleet and customer lifecycle

Human operators read the bounded attributed operations projection through `GET /api/fleet`. Closed filters cover customer, registration, Event deployment mode, health, provider reconciliation, unresolved incidents, and evidence freshness; deterministic sort and paging are applied after local evidence enrichment. The response reports when its 500-instance candidate ceiling truncated the projection.

Customer create, update, archive, and restore require `Idempotency-Key`. Update and lifecycle transitions also require the current monotonic revision. Archived customers remain readable with their deployments, instances, operations, incidents, and support evidence at `GET /api/customers/{id}/summary`, but no new profiles, onboarding, deployment provisioning, or managed-instance operations may be scheduled for them. HAL advertises `update`, `archive`, or `restore` only for the current server state.

Human customer mutations and partner-machine customer creation fingerprint their ordered, normalized fields as a JSON string array before SHA-256. Embedded newlines cannot make distinct requests replay one another. Identical retries retain their result; different requests under one key return `409 idempotency_key_conflict`.

This development change intentionally does not recognize the former newline-delimited fingerprint. Existing receipts remain intact and old-format keys conflict, including after expiry; there is no dual-hash replay, automatic reset or purge. Inspect the retained result/customer before choosing a new key so an uncertain previous success is not duplicated. A disposable-database reset requires separate explicit resource-bound approval and is not part of this change.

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
dotnet msbuild build/Contracts.proj
```

It regenerates the native private OpenAPI document, the Blazor Control Plane client, and the Coolify client from `src/Event.ControlPlane.Client/nswag.json`. Generated files must not be hand-edited. The release/CI stale and determinism gate is:

```bash
dotnet test --project tests/Event.ControlPlane.Operations.Tests/Event.ControlPlane.Operations.Tests.csproj --configuration Release --treenode-filter '/*/*/GeneratedContractTests/*'
```

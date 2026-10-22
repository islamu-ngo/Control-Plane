# ADR-001 — Separate code checks, qualification and production admission

Date: 2026-10-22
Status: accepted planning direction; not implemented or production-approved
Owners: Control Plane maintainer and release/security/recovery owners

## Context

Control Plane currently refuses Event provisioning because no source/schema/image/configuration combination has operational qualification. Native tests and recovery integrity checks exist, but a checksum or fresh fixture cannot prove a captured backup restores current authority. The readiness programme also crosses independently released public Event protocols.

## Decision

Keep private Clean Architecture, MediatR/MVC, manual validators, entity repositories, Cerbos authority, HAL affordances, durable operation identities and transactional outbox. Public Event remains independently self-hostable; integration uses explicit public contracts, never a public dependency on private code.

Deliver native candidate evidence/CI first and retain runtime release requirements as separately reviewable slices. Validate exact artifact bytes, trusted check inventory and producer identity independently. Code-check completion, actual operational qualification and human admission are distinct outcomes. A receipt cannot approve itself; a test project is never a runtime policy dependency.

Production admission is a separately protected deployment artifact bound to unchanged clean source/schema/image/configuration/policy identities. Build once, qualify those bytes and do not rebuild to record approval. Before live qualification, the same runtime policy must bind a named isolated environment and its allowed resources; production rejects qualification records. Recheck at acceptance and every provider mutation under the existing lease. Already dispatched effects require reconciliation, not a false promise of cancellation.

The principal recovery invariant is that old application/Control Plane state cannot expose erased data or revive revoked machine authority. Independent current erasure/revocation knowledge is reconciled before traffic or mutation. Captured-byte restore with independently supplied wrapping keys is required; BFF sessions are invalidated. No exactly-once external-effect claim is made.

Pre-v1 contracts may break directly. Do not build legacy DTO aliases, dual fingerprints, old-state converters or plaintext-ring rewrappers for disposable development environments. Generate current migrations/contracts through their owners. Unknown/shared resources are not disposable by assumption; post-launch rotation/recovery safety is still required.

## Trade-offs and consequences

Use existing Operations.Tests and framework parsers/reporters instead of a release framework or new runtime registry. Workflow provenance is adequate only within the verified trust boundary; external evidence requires its own issuer/access/retention contract. Integrity checks alone do not establish authenticity.

One MultiTenant PostgreSQL/Keycloak/local-media/SMTP deployment combination is the initial qualification target. Alternative tuples, HA and automated maintenance are separate capabilities. Missing real provider/restore/browser/operations or accountable-owner evidence keeps production admission closed.

## Delivery and verification

[Required follow-up slices](../../../dev/backlog/event-control-plane-production-readiness-follow-ups.md) retain owners, dependencies, adversarial acceptance and the original detailed requirements. [Testing](../../TESTING.md), [production operations](../../PRODUCTION_OPERATIONS.md) and [public/private boundary](../../PUBLIC_PRIVATE_BOUNDARY.md) remain current executable owners until their behavior is changed. This ADR records decisions; it supplies no runtime result, ownership grant or legal approval.

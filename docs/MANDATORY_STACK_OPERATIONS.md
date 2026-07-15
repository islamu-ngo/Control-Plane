<!-- ABOUTME: Consolidated operator handoff for the mandatory private Control Plane dependency stack. -->
<!-- ABOUTME: Routes each capability to its sole provider, executable evidence, and authoritative procedure. -->

# Mandatory Stack Operations

The private Control Plane uses **one provider per capability**. PostgreSQL owns durable state, Keycloak owns human identity, Cerbos owns fine-grained authorization, Svix owns outbound webhook endpoint and delivery management, and Coolify supplies deployment infrastructure through encrypted connector records. The public Event applications remain independent and do not acquire these private operator dependencies.

## Runtime Contract

| Capability | Provider and authority | Fail-closed behavior | Authoritative procedure |
|---|---|---|---|
| Durable state and transactional claims | PostgreSQL 18 | API startup waits for the one-shot migration gate; workers require healthy database state | [`PRODUCTION_OPERATIONS.md`](PRODUCTION_OPERATIONS.md) |
| Human identity and MFA | Keycloak 26.5.2 | Login, refresh, and operator admission stop when identity is unavailable | [`SECRET_ROTATION.md`](SECRET_ROTATION.md) |
| Fine-grained decisions and HAL mutations | Cerbos bundle `20260715_1` | Requests return `authorization_service_unavailable`; mutation links are absent | [`CERBOS_POLICY_CONTRIBUTING.md`](CERBOS_POLICY_CONTRIBUTING.md) |
| Outbound endpoint/signing/delivery management | Svix 1.96.1 | Durable publications remain queued; ambiguous acceptance keeps the same identity | [`SVIX_WEBHOOK_OPERATIONS.md`](SVIX_WEBHOOK_OPERATIONS.md) |
| Deployment infrastructure | External Coolify connector | Readiness degrades when absent and becomes unhealthy when an enabled connector is invalid; operation claims stop | [`PRODUCTION_OPERATIONS.md`](PRODUCTION_OPERATIONS.md) |
| Protected credentials and BFF sessions | ASP.NET Core Data Protection | Corrupt or unavailable protected state refuses use; plaintext is never a recovery artifact | [`SECRET_ROTATION.md`](SECRET_ROTATION.md) |

Keycloak roles are coarse admission only. Private operator status and roles come from PostgreSQL, and Cerbos remains the sole fine-grained decision source. Svix endpoint secrets and delivery attempts remain provider-owned. Coolify tokens remain encrypted connector state rather than global configuration.

## Deployment Ownership

Select managed or external ownership before creating Coolify resources. Both use the identical `mandatory-v1` runtime contract in [`../deploy/coolify/control-plane-topologies.json`](../deploy/coolify/control-plane-topologies.json). Ownership changes routing, isolation, backup responsibility, and recovery procedure only; it does not change application behavior.

Only API and Blazor application endpoints are public. PostgreSQL, Keycloak, Cerbos, Svix, and API management endpoints stay private. The production graph is hardened with non-root execution, read-only filesystems where the orchestrator permits them, dropped capabilities, and no-new-privileges.

## Release Gates

Before rollout:

1. Validate production inputs before network access and render the production Compose model.
2. Run [`../scripts/check-mandatory-architecture.sh`](../scripts/check-mandatory-architecture.sh). It is the closed source, configuration, policy, generated-contract, and serialized real-provider acceptance gate.
3. Run [`../scripts/check-mandatory-dependency-versions.sh`](../scripts/check-mandatory-dependency-versions.sh). It verifies [`../deploy/versions/mandatory-dependencies.json`](../deploy/versions/mandatory-dependencies.json), compiles Cerbos policies, checks generated contracts, and runs the serialized real-provider/full-stack suite.
4. Run [`../scripts/check-mandatory-failure-matrix.sh`](../scripts/check-mandatory-failure-matrix.sh) against [`../deploy/operations/mandatory-failure-matrix.json`](../deploy/operations/mandatory-failure-matrix.json).
5. Require the migration/partner/Svix application one-shot job to finish successfully before API and Blazor start.
6. Require Cerbos readiness to report equal nonempty `expectedPolicyBundleVersion` and `loadedPolicyBundleVersion`.

Keycloak provisioning is additive and convergent. Cerbos validation completes before the immutable policy server starts. Svix application convergence uses the stable partner UUID and stores only the opaque application reference. A failed gate blocks dependent services; rerun the same release inputs after correcting the dependency.

## Health and Recovery

`/alive` proves process liveness. Private management `/health` reports coarse aggregate state only:

- PostgreSQL, identity metadata, protected storage, or exact Cerbos policy failure is unhealthy.
- Missing external Coolify or temporary Svix outage is degraded.
- Cleanup claims require healthy database/protected storage.
- Operation claims additionally require healthy Coolify.
- Webhook publication claims additionally require healthy Svix.

The outage contract and executable evidence live in [`../deploy/operations/mandatory-failure-matrix.json`](../deploy/operations/mandatory-failure-matrix.json). Provider recovery occurs in the same process where supported; no successful decision or publication acceptance is cached through an outage.

## Rotation, Backup, and Upgrade

- Rotate each credential with its provider-specific order in [`SECRET_ROTATION.md`](SECRET_ROTATION.md): install candidate, verify, switch, revoke old evidence, and retain only bounded protocol-required overlap.
- Build and validate the coordinated recovery set described by [`../deploy/backup/control-plane-recovery-set.json`](../deploy/backup/control-plane-recovery-set.json) before any restore mutation.
- Run [`../scripts/run-control-plane-recovery-drill.sh`](../scripts/run-control-plane-recovery-drill.sh) after restore to prove real login/bootstrap, policy decisions, Svix identity/reconciliation, migrations, and API/Blazor health.
- Upgrade one component at a time under [`VERSION_COMPATIBILITY.md`](VERSION_COMPATIBILITY.md). Change every related pin together and use whole-release rollback within the documented provider/database compatibility boundary.

Plaintext secrets, externally owned provider databases, and external provider logs are not Control Plane backup artifacts. Direct SQL changes, mounted policy edits, changed webhook identities, and partial restore sets are refused.

## Incident Handoff

| Symptom | First evidence | Action |
|---|---|---|
| Login or refresh unavailable | Keycloak metadata health and provider logs | Restore the configured realm/client contract; do not create another human login path |
| `authorization_service_unavailable` or no mutation links | Cerbos expected/loaded version and policy validation job | Restore the pinned bundle or whole release, then verify the exact-version sentinel |
| Publications queued or ambiguous | Svix health, publication status, event UUID, attempt count | Follow [`SVIX_RECONCILIATION.md`](SVIX_RECONCILIATION.md) with the same UUID, bytes, and idempotency key |
| Deployment operations stop | Coolify connector health and reconciliation evidence | Validate the encrypted connector, reconcile provider state, then reopen claims |
| Protected state fails | Data Protection key/credential health | Restore the coordinated matching key and ciphertext set; never substitute plaintext |
| Partial recovery suspected | Recovery-set validator output | Quarantine the restore and rebuild a complete checksum-valid set before mutation |

Operational details remain in [`OPERATIONS.md`](OPERATIONS.md) and [`PRODUCTION_OPERATIONS.md`](PRODUCTION_OPERATIONS.md). This handoff is the capability and evidence index; those documents remain the procedure source of truth.

<!-- ABOUTME: Introduces the private ISLAMU Event Control Plane repository and source boundary. -->
<!-- ABOUTME: Points implementers to governance, provenance, security, and operations docs. -->

# Event Control Plane

Last Updated: 2026-07-10 Europe/Brussels

Event Control Plane is the private operator platform and fleet intelligence console for ISLAMU Event. It transcends basic infrastructure orchestration (Coolify, Dokploy, etc.) by providing multi-instance fleet governance, service plan and storage quota management (e.g., 5GB vs 500GB vs 5TB), a subsidized tenancy program for verified non-profit organizations, consolidated cross-instance analytics, centralized community moderation, and a Bring-Your-Own-Cloud (BYOC) offering — all while maintaining confidential Keycloak BFF security, fail-closed Cerbos authorization, durable operational evidence, and preserving the public Event repository as an independently self-hostable product.

## Current state

- Public source repository: `/home/amir/ISLAMU/Github/Event`
- Public remote recorded for provenance: `https://github.com/islamu-ngo/Event.git`
- Public branch recorded for provenance: `develop`
- Public commit recorded for provenance: `14b03d485d06fd2296f44223565fa3ee0858da92`
- Hash basis: current public filesystem working tree at `/home/amir/ISLAMU/Github/Event`; see `docs/provenance/import-decision.md` for the target-project dirty-file note.
- Import authorization basis: explicit user instruction to move the existing public `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client` projects into this private repository.
- Current human identity contract: Keycloak owns credentials/MFA/tokens/coarse admission; the Control Plane owns Pending/Active/Disabled membership, fixed application roles, one-time first-owner closure, and offline audited final-Owner recovery.

That instruction authorizes the technical move. It does not create proprietary ownership claims, contributor ownership claims, revenue terms, or legal advice. Public source license facts are recorded in `NOTICE.md` and `docs/provenance/import-decision.md`.

## Product boundary

The public ISLAMU Event repository remains independently self-hostable and may not reference private Control Plane code. The private Control Plane may integrate with public Event through planned, explicit boundaries such as public contracts, APIs, or generated clients.

## Documentation map

| Document | Purpose |
|---|---|
| `AGENTS.md` | Agent and maintainer rules for this private repository. |
| `NOTICE.md` | Factual license/provenance notice for the planned import. |
| `docs/PRODUCT_VISION.md` | Authoritative product vision, 6-layer architecture, and fleet operating profiles. |
| `docs/FLEET_MANAGEMENT.md` | Multi-instance fleet topologies, registration trust, provider abstraction, and reconciliation. |
| `docs/PLANS_AND_QUOTAS.md` | Service plan catalog, quota dimensions (5GB vs 5TB), and non-profit eligibility governance. |
| `docs/FLEET_ANALYTICS.md` | Consolidated cross-instance analytics, ethical zero-spyware telemetry, and dashboards. |
| `docs/BYOC_ARCHITECTURE.md` | Bring Your Own Cloud (BYOC) managed architecture, connection models, and shared responsibility. |
| `docs/CROSS_INSTANCE_MODERATION.md` | Cross-instance community moderation, abuse reporting, action dispatch, and Islamic due process. |
| `docs/ARCHITECTURE.md` | Product boundary and target architecture guardrails. |
| `docs/SECURITY.md` | Security and provenance controls for the private Control Plane. |
| `docs/API.md` | Inbound authentication, operator/bootstrap HTTP contracts, HAL, and stable errors. |
| `docs/OPERATIONS.md` | Operational checks for provenance, import readiness, and cleanup. |
| `docs/TESTING.md` | Native .NET build, test, contract generation, and explicit boundary verification commands. |
| `docs/PRODUCTION_OPERATIONS.md` | Production Compose/Coolify deployment, recovery, rotation, migration, upgrade, telemetry, and R10 drills. |
| `docs/MANDATORY_STACK_OPERATIONS.md` | Consolidated provider ownership, release gates, health, recovery, rotation, and incident handoff. |
| `docs/PUBLIC_PRIVATE_BOUNDARY.md` | Independent build graphs, immutable provenance, generated evidence, shared-extraction policy, and public CLA prerequisite. |
| `docs/CERBOS_POLICY_CONTRIBUTING.md` | Catalog, typed-fact, policy review, validation, activation, and rollback workflow. |
| `docs/WEBHOOK_EVENTS.md` | Bounded outbound event catalog, canonical envelope, compatibility, and data-minimization rules. |
| `docs/SVIX_RECONCILIATION.md` | Source-backed same-identity lookup, retry, deadline, and dead-letter contract. |
| `docs/SVIX_WEBHOOK_OPERATIONS.md` | Svix activation, protected-token rotation, monitoring, outage recovery, and cutover evidence. |
| `docs/SECRET_ROTATION.md` | Provider-specific mandatory credential rotation, verification, rollback, and revocation order. |
| `docs/VERSION_COMPATIBILITY.md` | Mandatory dependency ownership, pin consistency, compatibility gates, bounded upgrades, and rollback limits. |
| `docs/provenance/import-decision.md` | Approval basis, source facts, import decision, and adversarial probes. |
| `docs/provenance/*.manifest.csv` | Machine-reviewable tracked file manifests with SHA-256 hashes. |
| `docs/provenance/*.sha256` | Reproducible hash files for source verification. |

## Provenance record

The completed source import remains reviewable through these recorded checks:

1. Public `HEAD` still matches the recorded commit or the provenance docs are intentionally refreshed.
2. Every manifest row matches the tracked public tree.
3. `Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs` remains treated as generated.
4. The import preserves AGPL-3.0-or-later obligations from the public repository.

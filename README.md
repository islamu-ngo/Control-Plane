<!-- ABOUTME: Introduces the private ISLAMU Event Control Plane repository and source boundary. -->
<!-- ABOUTME: Points implementers to governance, provenance, security, and operations docs. -->

# Event Control Plane

Last Updated: 2026-07-10 Europe/Brussels

Event Control Plane is the private repository for ISLAMU Event operator/control-plane work. Phase 0 creates governance and provenance only; product source import is blocked until the manifests in `docs/provenance/` are reviewed and verified.

## Current state

- Public source repository: `/home/amir/ISLAMU/Github/Event`
- Public remote recorded for provenance: `https://github.com/islamu-ngo/Event.git`
- Public branch recorded for provenance: `develop`
- Public commit recorded for provenance: `14b03d485d06fd2296f44223565fa3ee0858da92`
- Hash basis: current public filesystem working tree at `/home/amir/ISLAMU/Github/Event`; see `docs/provenance/import-decision.md` for the target-project dirty-file note.
- Import authorization basis: explicit user instruction to move the existing public `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client` projects into this private repository.

That instruction authorizes the technical move. It does not create proprietary ownership claims, contributor ownership claims, revenue terms, or legal advice. Public source license facts are recorded in `NOTICE.md` and `docs/provenance/import-decision.md`.

## Product boundary

The public ISLAMU Event repository remains independently self-hostable and may not reference private Control Plane code. The private Control Plane may integrate with public Event through planned, explicit boundaries such as public contracts, APIs, or generated clients.

## Documentation map

| Document | Purpose |
|---|---|
| `AGENTS.md` | Agent and maintainer rules for this private repository. |
| `NOTICE.md` | Factual license/provenance notice for the planned import. |
| `docs/ARCHITECTURE.md` | Product boundary and target architecture guardrails. |
| `docs/SECURITY.md` | Security and provenance controls for the private Control Plane. |
| `docs/OPERATIONS.md` | Operational checks for provenance, import readiness, and cleanup. |
| `docs/PRODUCTION_OPERATIONS.md` | Production Compose/Coolify deployment, recovery, rotation, migration, upgrade, telemetry, and R10 drills. |
| `docs/provenance/import-decision.md` | Approval basis, source facts, import decision, and adversarial probes. |
| `docs/provenance/*.manifest.csv` | Machine-reviewable tracked file manifests with SHA-256 hashes. |
| `docs/provenance/*.sha256` | Reproducible hash files for source verification. |

## Phase gate

Phase 1 source import may start only after a worker verifies:

1. Public `HEAD` still matches the recorded commit or the provenance docs are intentionally refreshed.
2. Every manifest row matches the tracked public tree.
3. `Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs` remains treated as generated.
4. The import preserves AGPL-3.0-or-later obligations from the public repository.

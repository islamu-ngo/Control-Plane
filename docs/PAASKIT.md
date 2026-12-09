<!-- ABOUTME: Records the planned PaaSKit .NET library for PaaS adapter implementations. -->
<!-- ABOUTME: PaaSKit is not yet available; all provider integration remains in-repository. -->

# PaaSKit — Planned PaaS Adapter Library

Last Updated: 2026-10-22 Europe/Brussels

## Status

**Planned.** PaaSKit does not exist yet. All provider integration currently lives inside this repository's hosting adapter projects (e.g. `ControlPlane.Hosting.Coolify`). No code, project reference, package, or build dependency on PaaSKit exists today and none may be added until the library is released.

## Intent

PaaSKit is a .NET library developed by ISLAMU that will provide reusable PaaS adapter implementations and provider-neutral infrastructure contracts for the ISLAMU Control Plane and other ISLAMU software. It will own:

- Provider-neutral infrastructure operation contracts.
- Typed provider clients (Coolify, Dokploy, Kamal, bare Docker).
- Operation tracking, capability matrices, and provider compatibility handling.
- Credential storage and rotation helpers scoped to provider connections.

## Boundary with this repository

- This repository defines the operational model and product modules; PaaSKit implements provider mechanics.
- The adapter boundary (`IInfrastructureProvider` and related ports) must remain provider-neutral so PaaSKit can be swapped in without changing product modules.
- Until PaaSKit ships, the in-repository Coolify adapter is the reference implementation and must not be deleted or bypassed.
- When PaaSKit becomes available, migration will be a bounded adapter swap, not a rewrite of product modules or the operation engine.

## Non-goals until release

- No project references, NuGet packages, or generated clients.
- No build-time or runtime dependency.
- No API contract changes predicated on PaaSKit types.
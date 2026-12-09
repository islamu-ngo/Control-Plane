<!-- ABOUTME: Defines the ISLAMU Control Plane scope as a product-independent operations platform. -->
<!-- ABOUTME: Records the shared core, first-party product modules, and PaaS adapter boundary. -->

# ISLAMU Control Plane — Scope, Product Modules, and PaaS Boundary

Last Updated: 2026-10-22 Europe/Brussels

## Purpose

ISLAMU Control Plane manages the deployment and operational lifecycle of supported ISLAMU self-hosted software instances across supported hosting environments.

It is one application with a product-independent shared core and first-party product modules. It is not a generic "deploy any Docker image" platform and does not require a marketplace, arbitrary plugin uploads, or a universal workflow language.

## Scope

- **In scope:** inventory, operations, scheduling, credentials, permissions, fleet management, release management, recovery, administration, audit, and operator UI for supported ISLAMU products.
- **Out of scope:** duplicating each product's business logic, users, organizations, tenants, or content rules. Products remain the authority on their own domains.

## Shared core owns

- Instance identity and desired/observed/operational state.
- Operation coordination: queues, retries, progress, cancellation, recovery.
- Scheduling, concurrency limits, and leases.
- Credentials and provider connections.
- Permissions, authorization, audit, and notifications.
- Fleet dashboards and cross-instance operator views.

## Product modules own

- Product-specific deployment requirements, supported topologies, and upgrade rules.
- Readiness interpretation and product-specific health checks.
- Backup and restoration rules and consistency methods.
- Product-specific management clients and optional operator screens.
- Release compatibility rules and migration awareness.

Each module contributes operational knowledge about its product; it does not duplicate product business logic.

## Supported products

| Product | Status | Module |
|---|---|---|
| ISLAMU Event | Supported (first) | `ControlPlane.Products.Event` |
| ISLAMU Asset | Planned | `ControlPlane.Products.Asset` (when requirements are defined) |
| Future approved ISLAMU products | Planned | New bounded module per product |

Adding a product requires a registered product identity, a product module, approved release/deployment definitions, supported management contracts, and tests for intended deployment/recovery combinations. It must not require copying the scheduler, rebuilding audit, or creating another operator application.

## PaaS adapters (PaaSKit — planned)

Infrastructure operations are translated to provider APIs through PaaS adapters. The first provider is Coolify. Additional providers (Dokploy, Kamal, bare Docker) follow the same adapter contract.

The PaaS integration implementation is being developed as **PaaSKit**, a separate .NET library owned by ISLAMU. Until PaaSKit is available, provider integration remains implemented inside this repository's hosting adapter projects. PaaSKit is a planned dependency, not a current one; no code in this repository may assume it exists today.

See [`docs/PAASKIT.md`](PAASKIT.md).

## Product management path

Deep integration uses two paths to an instance:

1. **Infrastructure path** — provider adapter handles resource creation, deployment, health, backup, restore.
2. **Product management path** — product module communicates with the running product through its own authorized management contract (API, CLI, migration artifact, health endpoint) for readiness, migration status, maintenance, and recovery validation.

The product is the authority on its own application state. The Control Plane coordinates across instances and infrastructure.

## Instance model (summary)

An instance is a stable logical installation, not a container, provider resource, or tenant. Preserve identity when infrastructure changes; record provider bindings separately. Model shared infrastructure explicitly (dedicated/shared/externally managed/retained). Do not force a global tenant model on every product.

## Configuration

Keep product configuration strongly typed per product (`EventInstanceConfiguration`, `AssetInstanceConfiguration`, …). Shared fields live in the core; product-specific settings live in the relevant module with their own validation and schema version. Avoid one table with nullable columns for every product and avoid unvalidated key-value pairs.

## Current status

This repository currently implements the ISLAMU Event product module and Coolify adapter. Product-module boundaries are being established; existing Event-specific code paths are the reference implementation for future modules.
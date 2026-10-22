<!-- ABOUTME: Defines ownership, compatibility gates, and bounded upgrades for mandatory dependencies. -->
<!-- ABOUTME: Keeps package, provider, schema, and policy versions pinned and rollback claims honest. -->

# Mandatory Dependency Version Compatibility

`deploy/versions/mandatory-dependencies.json` is the machine-readable source for mandatory package, provider, API schema, and Cerbos bundle pins. `VersionCompatibilityTests` compares that matrix with the repository artifacts. The full `dotnet test` release gate in [`TESTING.md`](TESTING.md) includes policy compilation, remote registry digest verification, generated-contract checks, and real provider tests; locked restore and Release build remain explicit native .NET commands.

## Ownership and cadence

| Component | Owner | Review cadence | Required compatibility evidence |
|---|---|---|---|
| .NET and Aspire | Control Plane maintainers | Monthly patch review | Release build, project tests, serialized AppHost graphs |
| PostgreSQL, EF Core, Npgsql | Platform operations | Monthly patch review; planned major lifecycle | Migrations, real PostgreSQL tests, validated backup and recovery drill |
| Keycloak | Identity operations | Monthly security and patch review | Real code-plus-PKCE login, JWT, bootstrap, refresh, and outage tests |
| Cerbos server, SDK, bundle | Authorization maintainers | Monthly runtime review; bundle per policy change | Pinned compile, policy matrix, real decisions, outage and recovery |
| Svix | Webhook operations | Monthly security and patch review | Real application, portal, raw payload, idempotency, outage and recovery |
| Prometheus and OpenTelemetry Collector | Observability maintainers | Monthly security and patch review | Real scrape and query plus OTLP trace export against exact linux/amd64 image content |
| OpenAPI and generated clients | API maintainers | Every contract change | Two deterministic generations and generated-client build |
| Managed Event retained-erasure authority | Event and Control Plane maintainers | Every managed Event release selection | Typed mode/secret compatibility, separate authority graph, Event migrations, pre-traffic replay, and independent restore evidence |

## Managed Event support gate

**Provisioning and redeploy are unavailable.** No Event source/schema/immutable-image/migration-lineage tuple currently has the required compatibility and runtime evidence. Release channel, a plausible version label, an imported schema or a provider capability snapshot cannot establish support. There is no allow-unknown switch or legacy exception.

The Application policy rejects direct and dedicated provisioning, including previously approved/queued work and internal dedicated children, and rejects new redeploy admission and worker dispatch. Blocked compatibility participates in the persisted preview approval invariant. Managed-instance HAL does not advertise redeploy. Existing receipts and retained resources are not deleted or reset. Idempotent lifecycle replays retain their recorded results without authorizing another effect.

Restart remains subject to its existing owner, capability, lifecycle and incident checks. Read-only reconciliation of an already dispatched effect remains available; ambiguous dispatch is never retried to discover whether it succeeded. A historical dedicated workflow may finish readback/registration cleanup for an already accepted child, but cannot prepare a new instance, secret or child.

Re-enablement requires the exact source commit, management schema hash, immutable image digest and migration lineage plus non-skipped bootstrap, least-privilege database roles, explicit durable erasure authority, machine registration, configuration and provider convergence evidence. Verify the supported mode/provider/storage/mail combinations and recovery contract before adding any supported tuple. See the [observed reference receipt](provenance/event-management-reference.json) and [alignment programme](../dev/active/event-reference-alignment/event-reference-alignment-plan.md). The receipt is evidence inventory, not runtime authorization. Current `RetainedAuthority` manifest assumptions still require alignment with Event's current topology; they do not prove a usable managed release.

## Upgrade procedure

1. Upgrade one component at a time in a dedicated release change. Do not combine provider majors or a database major with an application framework major.
2. Update the matrix and every source/deployment pin in the same change. Mutable tags and unbounded ranges are prohibited.
3. Run the restore, build, and `dotnet test` commands in [`TESTING.md`](TESTING.md) as the pre-rollout gate. Include the real provider integration suite; unit-only evidence is insufficient.
4. For a database or provider change, take the validated recovery set and provider-specific backup before rollout.
5. For retained erasure authority, verify the chosen Event release implements both canonical keys, its authority migration, fail-closed startup replay, and bounded health behavior before materializing the retained graph.
6. Deploy one bounded step, verify migration completion, exact Cerbos bundle readiness, Keycloak login, Svix publication recovery, API/Blazor liveness, and external Coolify connectivity when credentials are available.
7. Record the tested source and target versions with the release evidence. There is no automatic major upgrade path.

## Rollback boundaries

A whole-release rollback restores the application, generated clients, provider images, SDK pins, and immutable policy bundle together; database rollback is not assumed. PostgreSQL, Keycloak, and Svix schema changes require the validated provider backup and recovery procedure. A failed rollout must stop dependants before restoring provider state.

Cerbos rolls back as one image/SDK/bundle unit. Svix keeps queued Control Plane publication identity stable across provider rollback. OpenAPI rolls back with its generated clients. If provider data has crossed a non-reversible migration boundary, recover into a compatible environment rather than claiming that an older binary can read the newer schema.

A managed Event downgrade from `RetainedAuthority` to `ApplicationDatabase` retains the authority database and backups but explicitly gives up independent replay for future erasures and restores. It is not a Control Plane database rollback and never deletes the authority automatically.

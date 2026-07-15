<!-- ABOUTME: Defines ownership, compatibility gates, and bounded upgrades for mandatory dependencies. -->
<!-- ABOUTME: Keeps package, provider, schema, and policy versions pinned and rollback claims honest. -->

# Mandatory Dependency Version Compatibility

`deploy/versions/mandatory-dependencies.json` is the machine-readable source for mandatory package, provider, API schema, and Cerbos bundle pins. `scripts/check-mandatory-dependency-versions.sh` compares that matrix with the repository artifacts and runs the existing policy, generated-contract, and real provider gates.

## Ownership and cadence

| Component | Owner | Review cadence | Required compatibility evidence |
|---|---|---|---|
| .NET and Aspire | Control Plane maintainers | Monthly patch review | Release build, project tests, serialized AppHost graphs |
| PostgreSQL, EF Core, Npgsql | Platform operations | Monthly patch review; planned major lifecycle | Migrations, real PostgreSQL tests, validated backup and recovery drill |
| Keycloak | Identity operations | Monthly security and patch review | Real code-plus-PKCE login, JWT, bootstrap, refresh, and outage tests |
| Cerbos server, SDK, bundle | Authorization maintainers | Monthly runtime review; bundle per policy change | Pinned compile, policy matrix, real decisions, outage and recovery |
| Svix | Webhook operations | Monthly security and patch review | Real application, portal, raw payload, idempotency, outage and recovery |
| OpenAPI and generated clients | API maintainers | Every contract change | Two deterministic generations and generated-client build |

## Upgrade procedure

1. Upgrade one component at a time in a dedicated release change. Do not combine provider majors or a database major with an application framework major.
2. Update the matrix and every source/deployment pin in the same change. Mutable tags and unbounded ranges are prohibited.
3. Run `scripts/check-mandatory-dependency-versions.sh` as the pre-rollout gate. It includes the real provider integration suite; unit-only evidence is insufficient.
4. For a database or provider change, take the validated recovery set and provider-specific backup before rollout.
5. Deploy one bounded step, verify migration completion, exact Cerbos bundle readiness, Keycloak login, Svix publication recovery, API/Blazor liveness, and external Coolify connectivity when credentials are available.
6. Record the tested source and target versions with the release evidence. There is no automatic major upgrade path.

## Rollback boundaries

A whole-release rollback restores the application, generated clients, provider images, SDK pins, and immutable policy bundle together; database rollback is not assumed. PostgreSQL, Keycloak, and Svix schema changes require the validated provider backup and recovery procedure. A failed rollout must stop dependants before restoring provider state.

Cerbos rolls back as one image/SDK/bundle unit. Svix keeps queued Control Plane publication identity stable across provider rollback. OpenAPI rolls back with its generated clients. If provider data has crossed a non-reversible migration boundary, recover into a compatible environment rather than claiming that an older binary can read the newer schema.

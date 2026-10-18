<!-- ABOUTME: Defines the review, test, release, and rollback workflow for private Cerbos authorization changes. -->
<!-- ABOUTME: Keeps the catalog, typed facts, immutable policies, API affordances, and deployed bundle synchronized. -->

# Cerbos Policy Contribution

Last Updated: 2026-07-15 Europe/Brussels

## Ownership and review boundary

`ControlPlaneAuthorizationCatalog` owns the closed resource/action/classification inventory. `AuthorizationResourceFactsResolver` owns typed, owner-scoped facts and must return not-found before policy for a missing or wrong-owner resource. `policies/cerbos/` owns fine-grained allow and deny rules. Domain lifecycle invariants, revisions, transactions, and repository ownership checks remain mandatory even when policy allows an action.

A change to a protected request or mutation relation must update the catalog, typed fact coverage, policy action set, positive and negative policy decisions, and HAL/request tests in the same change. Do not add a local decision helper, inspect Keycloak roles in Application code, fabricate an ownership attribute, add a second policy source, or introduce a runtime policy editor. Cerbos unavailability never permits a request and never serves cached allows.

## Reproducible contribution workflow

1. Add or change the protected request and identify its stable catalog resource, action, classification, and minimum principal/resource facts. Prefer an existing resource/action when semantics are identical; do not reuse a generic action merely to avoid a policy change.
2. Update `ControlPlaneAuthorizationCatalog` and, when resource facts are required, add a typed owner-scoped branch to `AuthorizationResourceFactsResolver.SupportedRequestTypes`. Missing or wrong-owner data must remain not-found before Cerbos.
3. Update exactly one policy under `policies/cerbos/resource_policies/`. Change `derived_roles/control_plane_operator_roles.yaml` only for a prerequisite shared by multiple resource policies. Add explicit allow and deny decisions to `policies/cerbos/tests/control_plane_policy_test.yaml`, including applicable lifecycle, cross-owner, disabled-operator, support-grant, and partner-scope cases.
4. For a mutation, keep the relation/resource pair in `ControlPlaneMutationRelations` and attach truthful `CerbosResourceFacts` to the HAL candidate. The request decision and mutation affordance must use the same catalog action.
5. Run the policy and boundary gates from the repository root:

```bash
dotnet test --project tests/Event.ControlPlane.Operations.Tests/Event.ControlPlane.Operations.Tests.csproj --configuration Release --treenode-filter '/*/*/CerbosPolicyTests/*'
dotnet test --project tests/Event.ControlPlane.Application.UnitTests/Event.ControlPlane.Application.UnitTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Architecture.Tests/Event.ControlPlane.Architecture.Tests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.Infrastructure.IntegrationTests/Event.ControlPlane.Infrastructure.IntegrationTests.csproj --configuration Release --verbosity quiet
dotnet test --project tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/Event.ControlPlane.PlatformDependencies.IntegrationTests.csproj --configuration Release --verbosity quiet
```

`CerbosPolicyTests` uses the release-pinned Cerbos image digest and runs compile plus the policy test suite. Architecture tests reject missing catalog requests, action drift, missing fact contributors, extra policy resources, runtime editors, alternate decision engines, and unfiltered mutation groups. The real provider suite is required before deleting or narrowing parity behavior because it exercises the production client and live bundle.

## Bundle version change

Policy content is immutable after release. A policy change requires a new release identifier matching the repository validation rules. Update `policies/cerbos/BUNDLE_VERSION`, every resource-policy `version`, the policy-test `defaultPolicyVersion`, `docker/cerbos/cerbos.yaml`, the AppHost constant, Compose/API `Cerbos:PolicyBundleVersion`, and affected documentation together. Do not change only the API expectation or reuse a released version for different policy bytes.

Run the full Release build and generated-contract gate after the policy/binary version set is synchronized. A pull request must show the policy decision count, catalog and contributor coverage, real-provider result, expected bundle version, image digest, and whether any Domain or owner-scoped query invariant changed.

## Release activation and rollback

Follow [`PRODUCTION_OPERATIONS.md#cerbos-policy-bundle-activation-and-rollback`](PRODUCTION_OPERATIONS.md#cerbos-policy-bundle-activation-and-rollback). The one-shot validation container must pass before the PDP and API start. Activation is complete only when `/health` is `200` and `expectedPolicyBundleVersion` equals the non-empty `loadedPolicyBundleVersion`.

An outage or version mismatch returns stable `503 authorization_service_unavailable`, emits no mutation links, and has no local or Keycloak-role fallback. Restore the approved PDP and retry through the same API process; the client keeps no allow cache and recovery requires no process restart. Rollback deploys a complete previously approved policy directory, `BUNDLE_VERSION`, Cerbos configuration/image digest, and compatible API binaries as one release set. Never edit mounted policies, enable disk watching or the Admin API, or roll back only one side of the version contract.

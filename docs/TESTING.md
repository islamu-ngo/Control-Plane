<!-- ABOUTME: Owns native .NET development and release verification commands. -->
<!-- ABOUTME: Separates actual executable checks from supplied-backup restore evidence. -->

# Build and verification

Use the exact SDK in `global.json`. There is no shell task runner, scripting framework, or compatibility shim. Application checks are C# tests; the browser refresh module has a platform-only JavaScript self-check. Contract generation is an explicit MSBuild target; the boundary verifier is the sole standalone maintenance tool. Historical plans and dated provenance observations retain their original commands, not current instructions.

## Release gate

From the repository root:

```sh
dotnet restore Event.ControlPlane.slnx --locked-mode
dotnet build Event.ControlPlane.slnx --configuration Release --no-restore -m:1
dotnet test --solution Event.ControlPlane.slnx --configuration Release --no-build --max-parallel-test-modules 1
node --test tests/Event.ControlPlane.Migration.CharacterizationTests/operation-refresh.test.mjs
```

Build serially because aliased project references can otherwise race when writing the same outputs. Test modules run serially to avoid shared provider-resource contention. Docker, its Buildx plugin, network access to pinned registries, and the existing real-provider prerequisites are required. Missing infrastructure fails its tests; do not treat a filtered local run as release approval. Existing explicitly opt-in external-provider scenarios retain their prerequisites.

The module self-check uses Node.js 22 or newer's built-in test/assert modules, with no package install. It exercises deterministic single-flight scheduling, generation changes, disconnect, terminal and disposal behavior. The deployment component tests exercise the real inbound callback and cancellation/identity fences; `CircuitBearerContinuityTests` separately exercise protected-session freshness and escaped-work denial. None replaces a real authenticated browser/circuit run.

| Protection | Implementation |
|---|---|
| Architecture, package/image/schema pins, failure contracts | Architecture tests, including `VersionCompatibilityTests` and `MandatoryFailureMatrixTests` |
| Provenance, XML/JSON dependency escapes, malformed documents, explicit sibling checks | Architecture boundary fixtures and `tools/Event.ControlPlane.Boundary` |
| Pinned policy compilation and positive/negative decisions | `CerbosPolicyTests` (`Docker`) |
| Exact registry index and Linux/amd64 identity | `RegistryImageTests` (`Registry`) |
| Current, byte-deterministic generated contracts without overwriting source | `GeneratedContractTests` (`Contracts`) |
| Recovery-set integrity, release binding, hostile input rejection | `RecoverySetTests`; supplied input is category `RecoverySet` |
| Real process death after credential deletion and durable restart settlement | `CredentialCrashRecoveryTests` (`Docker`) and its subprocess harness |
| Real provider failure/recovery and application behavior | Existing API, infrastructure, persistence, Blazor, migration, and platform-dependency suites |

## Bounded selector regression checks

```sh
dotnet test --project tests/Event.ControlPlane.Migration.CharacterizationTests/Event.ControlPlane.Migration.CharacterizationTests.csproj --configuration Release --treenode-filter '/*/*/*/*[Category=BoundedSelectorPaging]' --minimum-expected-tests 12
```

These exercise real-page later selection beyond 20/50/100 items, bounded page calls, readable retained identity, revoked targets, cancellation, disposal and late success/failure after a changed parent target. They do not prove real-browser accessibility, URL-state restoration or every page-level asynchronous-load path. The full characterization suite remains required.

## Contract generation

Intentionally update the three owned generated artifacts:

```sh
dotnet msbuild build/Contracts.proj
```

This restores the pinned local NSwag tool, builds the API documentation host in Development, generates both clients, and normalizes whitespace. Ordinary builds do not regenerate checked-in contracts. Review generated changes and refresh hashes/byte counts in `deploy/provenance/generated-artifacts-current.json` when accepting a change; never rewrite the immutable import receipts.

Check currency and determinism without changing those artifacts:

```sh
dotnet test --project tests/Event.ControlPlane.Operations.Tests/Event.ControlPlane.Operations.Tests.csproj --configuration Release --treenode-filter '/*/*/GeneratedContractTests/*'
```

The test generates twice into temporary output directories and compares both generations with the checked-in baseline. A stale contract fails rather than silently rewriting source.

## Boundary verification

```sh
# Private provenance and dependency graph only: no sibling inspection.
dotnet run --project tools/Event.ControlPlane.Boundary --configuration Release -- --root .
# Explicit read-only inspection of the configured sibling.
dotnet run --project tools/Event.ControlPlane.Boundary --configuration Release -- --root . --public-root ../Event
# Also require the dated remote, branch, commit, and literal status observation.
dotnet run --project tools/Event.ControlPlane.Boundary --configuration Release -- --root . --public-root ../Event --verify-current-reference
```

See [the boundary contract](PUBLIC_PRIVATE_BOUNDARY.md). Fixture tests use their own temporary repositories, never the real public sibling.

## Recovery-set validation is not a restore drill

Set `CONTROL_PLANE_RECOVERY_SET` to the absolute supplied recovery directory. This command must succeed before restoring:

```sh
: "${CONTROL_PLANE_RECOVERY_SET:?set an absolute recovery-set directory}"
dotnet test --project tests/Event.ControlPlane.Operations.Tests/Event.ControlPlane.Operations.Tests.csproj --configuration Release --treenode-filter '/*/*/RecoverySetTests/SuppliedRecoverySet_IsIntegrityCheckedBeforeRestore'
```

Without that environment variable the supplied-set test is explicitly skipped; hostile-input fixture tests still run. This checks required artifacts, strict checksums, forbidden/symlinked inputs, matching release contracts/version, and exact safe Cerbos archive contents without extracting them. It does **not** prove that SQL or application archives are usable, image/migration inventories are truthful, or provider recovery evidence is valid. It restores nothing.

No automated full restore drill is implemented. Restore onto an isolated matching host and collect the behavioral evidence required by [production operations](PRODUCTION_OPERATIONS.md). Passing provider tests against fresh fixtures is not backup recovery evidence.

## Documentation sources

- [ASP.NET Core build-time OpenAPI generation](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0)
- [NSwag MSBuild integration](https://github.com/RicoSuter/NSwag/wiki/NSwag.MSBuild)
- [TUnit tree-node filters](https://tunit.dev/docs/execution/test-filters/)

## Pull request CI and candidate evidence

[Control plane CI](../.github/workflows/control-plane-ci.yml) runs locked restore, one serialized Release build, all nine native test modules serially, the JavaScript self-check and private-only boundary verification. Ephemeral GitHub-hosted runners use a read-only token, no persisted checkout credentials, shared caches, sibling checkout, provider secrets or deployment authority. Docker-based disposable fixtures and public read-only registry checks still run. Native TRX files and process exits are retained for seven days; upload cannot turn a failed test step green. Unknown skips fail. Only the explicit external cases in [required checks](../deploy/release/required-checks.json) may skip: externally supplied PostgreSQL/Coolify connections and the operator-supplied recovery-set integrity check. These omissions remain non-release and do not prove Q01–Q08. The downstream `CandidateEvidence` category is excluded from the reports it later validates.

All action versions are full commit SHA pins verified against the official actions repositories. GitHub's native dependency lockfile mechanism is in public preview; this repository has no installed `gh actions-lock` extension or observed lockfile enforcement. Full SHA pins provide the supported explicit immutable boundary for this slice, with no cache shared into trusted execution. Enabling a native lockfile later requires generating it with the official tool and reviewing enforcement rather than hand-authoring one.

The trusted candidate lane and supplied-input command are specified in [production readiness](PRODUCTION_READINESS.md). PR reports are never imported into that lane. Workflow YAML does not prove required-check/environment enforcement. Observed on 2026-10-22: the branch-protection API reports `main` unprotected, and the `control-plane-qualification` environment lookup returns 404. Remote CI execution/settings acceptance remains pending; production is NO-GO.

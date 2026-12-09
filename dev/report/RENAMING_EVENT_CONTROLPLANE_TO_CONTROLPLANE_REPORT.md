# Renaming Plan Report: `Event.ControlPlane.*` → `ControlPlane.*`

Date: 2026-12-09  
Repository: `/home/amir/ISLAMU/Github/Event-Control-Plane`  
Scope: planning/analysis only. No source changes were made for this report.

## 1. Objective

Rename the private repository's .NET project, namespace, directory, and related identifier prefix from:

```text
Event.ControlPlane.<Component>
```

to:

```text
ControlPlane.<Component>
```

The goal is to align the private Control Plane codebase's naming with the product identity ("ISLAMU Control Plane") while preserving the public Event product's independent identity and provenance.

## 2. Executive summary

- The prefix is pervasive: **23 project directories**, **24 `.csproj` files**, **1 solution file**, **103 unique namespaces**, **858 namespace declarations**, **2,250 `using` directives**, and **1,060 source/config/documentation files** reference `Event.ControlPlane`.
- A naïve global replacement is feasible for C# source and project references, but several areas require deliberate, manual handling:
  - provenance manifests that record the public source project names `Event.ControlPlane.Blazor` / `Event.ControlPlane.Client`;
  - generated code and generated-artifact manifests;
  - CI/release metadata and test filter names;
  - Docker image/container/runtime names, which may be an external deployment contract;
  - architecture/boundary tests that may assert project or namespace names.
- Recommended approach: a phased, scripted rename with build/test gates, preserving public provenance identifiers where they describe the imported public source.

## 3. Current inventory

### 3.1 Project and directory inventory

Affected project directories and files:

| # | Current path | Proposed path |
|---:|---|---|
| 1 | `src/Event.ControlPlane.API` | `src/ControlPlane.API` |
| 2 | `src/Event.ControlPlane.AppHost` | `src/ControlPlane.AppHost` |
| 3 | `src/Event.ControlPlane.Application` | `src/ControlPlane.Application` |
| 4 | `src/Event.ControlPlane.Blazor` | `src/ControlPlane.Blazor` |
| 5 | `src/Event.ControlPlane.Client` | `src/ControlPlane.Client` |
| 6 | `src/Event.ControlPlane.Domain` | `src/ControlPlane.Domain` |
| 7 | `src/Event.ControlPlane.Infrastructure` | `src/ControlPlane.Infrastructure` |
| 8 | `src/Event.ControlPlane.Maintenance` | `src/ControlPlane.Maintenance` |
| 9 | `src/Event.ControlPlane.MigrationService` | `src/ControlPlane.MigrationService` |
| 10 | `src/Event.ControlPlane.Persistence` | `src/ControlPlane.Persistence` |
| 11 | `src/Event.ControlPlane.ServiceDefaults` | `src/ControlPlane.ServiceDefaults` |
| 12 | `tests/Event.ControlPlane.API.IntegrationTests` | `tests/ControlPlane.API.IntegrationTests` |
| 13 | `tests/Event.ControlPlane.Application.UnitTests` | `tests/ControlPlane.Application.UnitTests` |
| 14 | `tests/Event.ControlPlane.Architecture.Tests` | `tests/ControlPlane.Architecture.Tests` |
| 15 | `tests/Event.ControlPlane.Blazor.IntegrationTests` | `tests/ControlPlane.Blazor.IntegrationTests` |
| 16 | `tests/Event.ControlPlane.CredentialCrashHarness` | `tests/ControlPlane.CredentialCrashHarness` |
| 17 | `tests/Event.ControlPlane.Infrastructure.IntegrationTests` | `tests/ControlPlane.Infrastructure.IntegrationTests` |
| 18 | `tests/Event.ControlPlane.Migration.CharacterizationTests` | `tests/ControlPlane.Migration.CharacterizationTests` |
| 19 | `tests/Event.ControlPlane.Operations.Tests` | `tests/ControlPlane.Operations.Tests` |
| 20 | `tests/Event.ControlPlane.Persistence.IntegrationTests` | `tests/ControlPlane.Persistence.IntegrationTests` |
| 21 | `tests/Event.ControlPlane.PlatformDependencies.IntegrationTests` | `tests/ControlPlane.PlatformDependencies.IntegrationTests` |
| 22 | `tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver` | `tests/ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver` |
| 23 | `tools/Event.ControlPlane.Boundary` | `tools/ControlPlane.Boundary` |

Also affected:

- Solution file: `Event.ControlPlane.slnx` → `ControlPlane.slnx`
- Boundary tool project: `tools/Event.ControlPlane.Boundary/Event.ControlPlane.Boundary.csproj` → `tools/ControlPlane.Boundary/ControlPlane.Boundary.csproj`

### 3.2 Code-level inventory

| Metric | Count |
|---|---:|
| Source/config/documentation files referencing `Event.ControlPlane` (excluding `bin/`, `obj/`, `.git/`, graph DB) | 1,060 |
| Textual references (same scope) | 11,864 |
| Project directories | 23 |
| `.csproj` files | 24 |
| Unique namespaces | 103 |
| Namespace declaration lines | 858 |
| `using` directive lines | 2,250 |

File types with references (excluding build artifacts):

| Extension | Files |
|---|---:|
| `.cs` | 857 |
| `.md` | 68 |
| `.txt` | 61 |
| `.json` | 24 |
| `.csproj` | 19 |
| `.razor` | 6 |
| `.csv` | 5 |
| `.sha256` | 4 |
| `.yml` / `.yaml` | 3 |
| Dockerfiles | 3 |
| `.slnx` | 1 |
| `.proj` | 1 |
| `.mjs` | 1 |
| `.jsonl` / `.diag` / `.trx` / `.html` | 4 |

## 4. Affected categories and risk

### 4.1 Directory and project file names

- All `src/`, `tests/`, and `tools/` directories and `.csproj` files must be renamed.
- `.slnx` project paths must be updated.
- Risk: medium. Mechanical, but path strings are scattered across Dockerfiles, CI, scripts, and docs.

### 4.2 C# namespaces and `using` directives

- 103 unique namespaces and 2,250 `using` directives contain `Event.ControlPlane`.
- Most code uses file-scoped/braced namespaces matching the project name.
- Risk: medium-high. A global textual replacement is appropriate, but generated files and aliases must be reviewed.

### 4.3 Project references

- `.csproj` files contain many relative `ProjectReference` paths using `Event.ControlPlane.*`.
- One reference points to the public Event repository (`../../Event/src/Event.Domain/Event.Domain.csproj`) and must remain unchanged.
- Risk: medium. Relative path updates must preserve directory depth.

### 4.4 Generated code

- `src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs` declares `namespace Event.ControlPlane.Blazor.Api`.
- `src/Event.ControlPlane.Infrastructure/Coolify/Generated/CoolifyApiClient.g.cs` may contain generated namespaces/types.
- Generated artifact manifests under `deploy/provenance/generated-artifacts-current.json` reference these paths.
- Risk: medium. Regeneration or manual update plus manifest path updates required.

### 4.5 Docker and runtime artifacts

- Dockerfiles reference project paths and output names such as `Event.ControlPlane.API`.
- Compose/Aspire configuration may reference service/image names.
- Runtime container names, image tags, and healthcheck names may be external operational contracts.
- Risk: medium. Renaming code identifiers is safe; renaming runtime/image names may break deployments and should be an explicit decision.

### 4.6 CI/CD and release metadata

- `deploy/release/required-checks.json` contains thousands of fully qualified test names beginning with `Event.ControlPlane.*`.
- GitHub workflows and scripts likely reference project paths, test filters, and artifact names.
- Risk: high if incomplete. Test filter names must exactly match renamed projects/namespaces.

### 4.7 Tests and architecture enforcement

- Architecture tests may assert project names, namespaces, dependency direction, or forbidden references.
- Boundary tooling (`tools/Event.ControlPlane.Boundary`) may encode allowed project names.
- Risk: high. These tests are likely to fail until updated, and may reveal intended invariants.

### 4.8 Documentation

- 68 Markdown files reference `Event.ControlPlane`.
- README, AGENTS, internal specs, and operations docs contain project paths and commands.
- Risk: low-medium. Documentation updates are mechanical but must preserve links.

### 4.9 Provenance and public/private boundary (special handling)

The following must **not** be blindly renamed:

- `docs/provenance/Event.ControlPlane.Blazor.manifest.csv`
- `docs/provenance/Event.ControlPlane.Blazor.sha256`
- `docs/provenance/Event.ControlPlane.Client.manifest.csv`
- `docs/provenance/Event.ControlPlane.Client.sha256`
- `deploy/provenance/public-private-boundary.json` references to public source projects `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client`

These names describe the **public** imported source projects, not the private repository's own identity. They should remain unchanged to preserve provenance against `/home/amir/ISLAMU/Github/Event`.

However, local generated artifact paths recorded in provenance manifests (for example `src/Event.ControlPlane.API/schemas/openapi.json`) must be updated to the new private paths.

## 5. Recommended migration strategy

### Phase 0 — Preparation

1. Create a dedicated branch.
2. Remove or ignore generated build artifacts (`bin/`, `obj/`) from search/replace scope.
3. Record baseline build and test results.
4. Identify external operational contracts that must remain unchanged (container names, image names, service DNS).

### Phase 1 — Filesystem and project identity

1. Rename all project directories and `.csproj` files using `git mv`.
2. Rename solution file to `ControlPlane.slnx`.
3. Update `.slnx` project paths.

### Phase 2 — Mechanical source replacement

Perform a scoped replacement of `Event.ControlPlane.` → `ControlPlane.` in:

- `.cs`
- `.csproj`
- `.razor`
- `.json` (excluding provenance source identifiers)
- `.yml` / `.yaml`
- Dockerfiles
- scripts
- Markdown docs

Do **not** replace in:

- `docs/provenance/*` source project identifiers
- public repository references (`Event.Domain`, etc.)
- `.git` metadata

### Phase 3 — Generated and deployment artifacts

1. Regenerate or manually update NSwag-generated clients and namespaces.
2. Update generated artifact manifest paths.
3. Update CI workflow project/test paths.
4. Update release required-checks filters and expected test names.
5. Update Docker build paths and, if approved, image/container names.

### Phase 4 — Validation

1. `dotnet build ControlPlane.slnx`
2. Run unit, integration, architecture, and operations tests.
3. Run boundary tooling.
4. Verify no unintended `Event.ControlPlane.` references remain, except:
   - provenance source identifiers
   - historical docs/evidence intentionally preserving old names
   - external public repository references
5. Verify Docker builds.
6. Recompute provenance hashes if any provenance files were touched.

### Phase 5 — Documentation and cleanup

1. Update README, AGENTS, internal specs, operations runbooks, and examples.
2. Update repository-local scripts and developer onboarding docs.
3. Remove temporary compatibility aliases only after validation.

## 6. Open decisions for the maintainer

1. Should the solution file be renamed from `Event.ControlPlane.slnx` to `ControlPlane.slnx`, or should the repository/solution name remain unchanged for compatibility?
2. Should Docker image/container/runtime names change, or only code identifiers?
3. Should generated client namespaces change, or should public/imported generated client naming remain `Event.ControlPlane.Blazor.Api` for traceability?
4. Should provenance-generated artifact paths be updated, or should provenance remain entirely frozen?
5. Should compatibility aliases (for example old project names) be retained temporarily to reduce migration risk?

## 7. Validation checklist

- [ ] `dotnet build ControlPlane.slnx` succeeds.
- [ ] All unit tests pass.
- [ ] All integration tests pass.
- [ ] Architecture tests pass.
- [ ] Operations tests pass.
- [ ] Boundary tool passes.
- [ ] Docker builds succeed.
- [ ] No unintended `Event.ControlPlane.` references remain.
- [ ] Public provenance source identifiers remain unchanged.
- [ ] Generated artifact manifests updated consistently.
- [ ] CI workflows and release metadata updated.

## 8. Limitations of this report

- This is a planning document; no rename was performed.
- Counts exclude `bin/`, `obj/`, `.git/`, and the local code-review graph database, but may include other generated or evidence files.
- External references outside this repository (for example CI secrets, deployment manifests, or operator runbooks) were not inspected.
- The final rename should be executed and validated in a dedicated branch before merge.
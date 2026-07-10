<!-- ABOUTME: Records the approved Phase 0 provenance decision for moving public Control Plane projects. -->
<!-- ABOUTME: States exact source facts, license facts, hash manifests, and adversarial probe outcomes. -->

# Control Plane Import Decision

Last Updated: 2026-07-10 Europe/Brussels

## Decision

Approved for later intact import, after manifest verification: move the existing public `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client` projects from the public Event repository into this private repository.

Phase 0 does not copy product source. It creates governance, provenance, and reproducible manifests so Phase 1 can import source safely.

## Approval basis

The user explicitly ordered the existing public `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client` projects moved and continued in `/home/amir/ISLAMU/Github/Event-Control-Plane`.

That instruction authorizes the technical move. It does not, by itself, establish proprietary ownership, contributor ownership, revenue terms, relicensing, or legal advice.

## Source evidence

| Field | Value |
|---|---|
| Public repository path | `/home/amir/ISLAMU/Github/Event` |
| Public remote | `https://github.com/islamu-ngo/Event.git` |
| Public branch | `develop` |
| Public commit SHA | `14b03d485d06fd2296f44223565fa3ee0858da92` |
| Import timestamp | `2026-07-10 Europe/Brussels` |
| Hash source | Current public filesystem working tree at `/home/amir/ISLAMU/Github/Event`, not a clean checkout reconstructed from `HEAD` alone |
| Public license file inspected | `/home/amir/ISLAMU/Github/Event/LICENSE` |
| Public README license statement inspected | `/home/amir/ISLAMU/Github/Event/README.md` |

## Public working tree note

At provenance snapshot time, the public repository had unrelated dirty work and these dirty files inside the target project scope:

- `Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs`
- `Event.ControlPlane.Blazor/Program.cs`

The manifests hash the current filesystem contents for tracked files at `/home/amir/ISLAMU/Github/Event`, including those two modified tracked files. Phase 1 must either import that exact working-tree snapshot or refresh this provenance decision and manifests from a new approved source state.

## License facts

- `/home/amir/ISLAMU/Github/Event/LICENSE` contains the GNU Affero General Public License, version 3 text.
- The public README states: `This project is licensed under the terms of GNU AGPL-3.0-or-later`.
- Imported public files must preserve actual AGPL-3.0-or-later obligations and notices.
- This provenance decision does not add new license terms.

## Projects covered by this decision

| Project | Public path | Manifest | Hash file |
|---|---|---|---|
| `Event.ControlPlane.Blazor` | `/home/amir/ISLAMU/Github/Event/Event.ControlPlane.Blazor` | `Event.ControlPlane.Blazor.manifest.csv` | `Event.ControlPlane.Blazor.sha256` |
| `Event.ControlPlane.Client` | `/home/amir/ISLAMU/Github/Event/Event.ControlPlane.Client` | `Event.ControlPlane.Client.manifest.csv` | `Event.ControlPlane.Client.sha256` |

## Project and package references

`Event.ControlPlane.Blazor` package references: `Microsoft.Extensions.ApiDescription.Client`, `Microsoft.VisualStudio.Azure.Containers.Tools.Targets`, `MudBlazor`, `Serilog.AspNetCore`, `Serilog.Enrichers.Environment`, `Serilog.Enrichers.Process`, `Serilog.Enrichers.Thread`, `Serilog.Formatting.Compact`, `Serilog.Settings.Configuration`.

`Event.ControlPlane.Blazor` project references: `../Event.ControlPlane.Client/Event.ControlPlane.Client.csproj`, `../Event.Web.BffHosting/Event.Web.BffHosting.csproj`, `../Explore.Secrets/Explore.Secrets.csproj`, `../Explore.ServiceDefaults/Explore.ServiceDefaults.csproj`.

`Event.ControlPlane.Client` package references: `Microsoft.AspNetCore.Components.Web`, `MudBlazor`.

`Event.ControlPlane.Client` has no project references in the inspected public project file.

## Generated file marking

`Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs` is generated. Evidence: the public Blazor `.csproj` defines `GenerateApiClient` before `CoreCompile`, runs `dotnet nswag run nswag.json`, writes `Clients/EventApiClient.g.cs`, and marks the file with `<AutoGen>true</AutoGen>` and `<DependentUpon>nswag.json</DependentUpon>`.

## Public/private product boundary

The public Event repository remains independently self-hostable. It may not reference private Control Plane source, projects, packages, or repository paths. The private Control Plane may consume public Event through explicit planned boundaries only.

## Adversarial probes

| Probe | Result |
|---|---|
| stale_state | Applicable. Public `HEAD` must be re-read and hashes recomputed after generation; verification artifacts must show equality. |
| dirty_worktree | Applicable. Verification must prove only allowed private files changed and public repo remained unchanged. |
| misleading_success_output | Applicable. Verification must check actual file existence plus manifest/hash equality, not rely on command text alone. |
| malformed_input | Not applicable: inputs are fixed repository paths and explicit project names from the user request. |
| prompt_injection | Not applicable for Phase 0 docs: no untrusted external document is being executed or followed as instruction. |
| cancel_resume | Not applicable: no resumable long-running operation or partial source import is performed in this lane. |
| hung_commands | Not applicable: verification uses bounded filesystem and Git commands only. |
| flaky_tests | Not applicable: this lane uses deterministic documentation/path/hash checks, not external services or timing-sensitive tests. |
| repeated_interruptions | Not applicable: no interruptions occurred during this lane. |

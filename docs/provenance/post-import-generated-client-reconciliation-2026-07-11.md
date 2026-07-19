<!-- ABOUTME: Reconciles the immutable Phase 0 import hash with current private generated outputs. -->
<!-- ABOUTME: Keeps historical public observations distinct from maintained generated-contract evidence. -->

# Post-import generated-client reconciliation

Last Updated: 2026-07-18 Europe/Brussels

## Immutable import record

The canonical 2026-07-10 import snapshot remains unchanged in [the import decision](import-decision.md), [the Blazor manifest](Event.ControlPlane.Blazor.manifest.csv), and [the client manifest](Event.ControlPlane.Client.manifest.csv). The Blazor receipt records the imported `EventApiClient.g.cs` as `ca61c60eb0d038e96e70c518f331cf22fdbe3ff0de8be676e6a070806e687129` (5927850 bytes). That hash proves which public working-tree bytes entered the private repository; it does not require later public and private generated clients to remain identical.

The four canonical receipt files contain 73 manifest rows. Their exact file hashes are sealed in [`public-private-boundary.json`](../../deploy/provenance/public-private-boundary.json) and must not be refreshed after generation.

## Current private generated outputs

The maintained current hashes live in [`generated-artifacts-current.json`](../../deploy/provenance/generated-artifacts-current.json). They cover the actual generated paths:

| Generated output | Generator boundary |
|---|---|
| `src/Event.ControlPlane.API/schemas/openapi.json` | API OpenAPI generation |
| `src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs` | NSwag BFF client generation |
| `src/Event.ControlPlane.Infrastructure/Coolify/Generated/CoolifyApiClient.g.cs` | Coolify contract generation |

These are mutable reproducibility observations. Deterministic generation may update their hashes and sizes without changing any import receipt byte.

## Historical public recomputation

The 2026-07-11 recomputation observed public branch `develop` at `371b3069a40ca0171fada15423daa4aa94df8f66`. It recorded status SHA-256 `db7a5647a16ea4b739f45167314db28c5413d345a37cd4302a89fc3d70dbc7ae`, Blazor manifest SHA-256 `39b639959a29c6f82033f9263f71b087f907077b253ea99ea5948bc42ab07a6c`, Blazor hash-list SHA-256 `195440cb7a062e99454d1728cd252b1fad2be8725c45c15db08757aa53da4638`, client manifest SHA-256 `721e54a7e9fe6b18a6329ea69052b46dc00d938f159d8e540d37effc1e6119ea`, and client hash-list SHA-256 `56f6f81e63a887be6a0ef4a0f730a4e3f81c913573ebc34f8b32df4a21f6b9e7`.

Those values are historical observations, not maintained source paths or current generated-output claims. Current Event remote, branch, HEAD, and literal status observations are stored in dated tracked files, most recently [`event-reference-observation-2026-07-18.json`](event-reference-observation-2026-07-18.json), and are compared only through the explicit opt-in boundary command.

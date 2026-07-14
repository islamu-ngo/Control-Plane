<!-- ABOUTME: Reconciles the immutable Phase 0 import hash with current generated-client state. -->
<!-- ABOUTME: Links reproducible public manifests without rewriting the historical provenance snapshot. -->

# Post-Import Generated-Client Reconciliation

Last Updated: 2026-07-11 Europe/Brussels

## Immutable import record

The canonical 2026-07-10 import snapshot remains unchanged in [the import decision](import-decision.md) and [the Blazor manifest](Event.ControlPlane.Blazor.manifest.csv). Its generated client was **`ca61c60eb0d038e96e70c518f331cf22fdbe3ff0de8be676e6a070806e687129`** (5927850 bytes). That hash proves which public working-tree bytes entered the private repository during Phase 1; it is a historical receipt, not a requirement that later public and private clients remain identical.

## Current generated clients

| Location | SHA-256 | Bytes |
|---|---|---:|
| Public `Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs` | `b6b0fc94b85638e42d868e37220229cf80ba32e165652efb55d6fd430bba84f1` | 5936793 |
| Private `src/Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs` | `ab6160dfc47b9b427f632f626b183ee66b9a8d2b7e04c2fcd3f9a4f0dff41343` | 5933084 |

Post-import semantic divergence is expected. The public client was regenerated from the current public OpenAPI contract after tenant-lifecycle and tenant-configuration work, while the private client is maintained in the separately evolving private host. Neither current hash replaces or invalidates the original import receipt.

## Recomputed public evidence

The exact public filesystem snapshot was taken at `2026-07-11T09:50:54+02:00`, on branch `develop` at `371b3069a40ca0171fada15423daa4aa94df8f66`. It includes tracked and non-ignored untracked files returned by `git ls-files --cached --others --exclude-standard -- <project>`.

- [Snapshot metadata](../../.omo/start-work/artifacts/phase-2-tenant-configuration/provenance/snapshot-metadata.txt) records the public `HEAD`, exact status command, and status-output SHA-256 `db7a5647a16ea4b739f45167314db28c5413d345a37cd4302a89fc3d70dbc7ae`.
- [Current Blazor manifest](../../.omo/start-work/artifacts/phase-2-tenant-configuration/provenance/public-Event.ControlPlane.Blazor.manifest.csv) attests 23 files and 6052757 bytes; its SHA-256 is `39b639959a29c6f82033f9263f71b087f907077b253ea99ea5948bc42ab07a6c`.
- [Current Blazor hash list](../../.omo/start-work/artifacts/phase-2-tenant-configuration/provenance/public-Event.ControlPlane.Blazor.sha256) has SHA-256 `195440cb7a062e99454d1728cd252b1fad2be8725c45c15db08757aa53da4638`.
- [Current client manifest](../../.omo/start-work/artifacts/phase-2-tenant-configuration/provenance/public-Event.ControlPlane.Client.manifest.csv) attests 53 files and 213599 bytes; its SHA-256 is `721e54a7e9fe6b18a6329ea69052b46dc00d938f159d8e540d37effc1e6119ea`.
- [Current client hash list](../../.omo/start-work/artifacts/phase-2-tenant-configuration/provenance/public-Event.ControlPlane.Client.sha256) has SHA-256 `56f6f81e63a887be6a0ef4a0f730a4e3f81c913573ebc34f8b32df4a21f6b9e7`.

These artifacts are the reproducible proof of the current public recomputation. The canonical `docs/provenance/*.manifest.csv` and `*.sha256` import files were not overwritten.

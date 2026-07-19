<!-- ABOUTME: Defines the independently buildable public Event and private Control Plane provenance boundary. -->
<!-- ABOUTME: Records generated evidence, shared-extraction policy, and public contribution prerequisites. -->

# Public/private repository boundary

## Build independence

The public Event repository and this private Control Plane are independent products and build graphs. Public Event has no project, package, or repository-path dependency on private Control Plane code. The private repository has no project reference to public Event source. Runtime integration uses documented HTTP and protocol contracts only.

The original `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client` import receipts under [`docs/provenance`](provenance/) are immutable historical evidence. Their 73 manifest rows and four receipt-file hashes are sealed by [`public-private-boundary.json`](../deploy/provenance/public-private-boundary.json). Their public source directories were removed after the verified import, so those receipts must not be rewritten to resemble current private source.

Current generated private artifacts are mutable outputs, not import provenance. Their replaceable hashes and sizes live in [`generated-artifacts-current.json`](../deploy/provenance/generated-artifacts-current.json). A current generation updates that observation without changing any canonical receipt byte.

The Event reference repository also changes independently. Its remote, branch, HEAD, and literal working-tree status are captured in the dated [`event-reference-observation-2026-07-18.json`](provenance/event-reference-observation-2026-07-18.json) and adjacent status file. This observation is deliberately excluded from the default CI comparison because the public repository has a concurrent external writer. It is checked only when a maintainer explicitly claims equality with that dated state.

## Shared extraction decision

No shared package is approved by this work. Shared extraction requires separate approval and demonstrated genuine reuse across both repositories. Similar code, common naming, or possible future reuse is insufficient. Any approved extraction must define ownership, versioning, compatibility, release, license, and rollback boundaries before either repository consumes it.

## Public contribution prerequisite

Code proposed for the public Event repository is an external public contribution, not an implicit private-to-public copy. Every non-bot contributor must satisfy the public repository's CLA v1.0 before merge. The public CLA is an operational draft pending legal review; maintainers must confirm the active agreement and repository check before accepting a contribution. AGPL-3.0-or-later obligations and third-party provenance remain independent of the CLA.

Private implementation work does not authorize relicensing, public source mutation, or bypass of the public contribution workflow. If a reusable change is proposed publicly, submit the smallest independently reviewed public implementation after the separate extraction/contribution decision.

## Verification

Run from the private repository:

```bash
scripts/check-public-private-boundary.sh
scripts/check-public-private-boundary.sh --verify-current-reference
dotnet build --configuration Release --verbosity quiet
```

The default checker uses `xmllint` for dependency-bearing XML nodes and `jq` for lock files. It validates the immutable receipt, current generated-output observation, project/package/download/restore dependency boundary, and literal before/after Event state without mistaking comments or repository metadata for dependencies and without requiring today's Event tree to match a past observation. The opt-in command additionally requires exact remote, branch, HEAD, and literal status equality with the dated observation and fails on drift.

Run the public repository's canonical build separately from its own root. A dirty public worktree is recorded as evidence and is never reset, overwritten, or normalized by private Control Plane work. If an external writer changes Event during a check, the checker reports the before/after HEAD and status hashes and asks for a fresh run; it does not repair either state.

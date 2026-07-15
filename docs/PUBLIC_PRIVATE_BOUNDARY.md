<!-- ABOUTME: Defines the independently buildable public Event and private Control Plane provenance boundary. -->
<!-- ABOUTME: Records generated evidence, shared-extraction policy, and public contribution prerequisites. -->

# Public/private repository boundary

## Build independence

The public Event repository and this private Control Plane are independent products and build graphs. Public Event has no project, package, or repository-path dependency on private Control Plane code. The private repository has no project reference to public Event source. Runtime integration uses documented HTTP and protocol contracts only.

The original `Event.ControlPlane.Blazor` and `Event.ControlPlane.Client` import receipts under [`docs/provenance`](provenance/) are immutable historical evidence. Their public source directories were removed after the verified import, so those receipts must not be rewritten to resemble current private source. Current generated private artifacts are recorded separately in [`public-private-boundary.json`](../deploy/provenance/public-private-boundary.json) and verified by [`check-public-private-boundary.sh`](../scripts/check-public-private-boundary.sh).

## Shared extraction decision

No shared package is approved by this work. Shared extraction requires separate approval and demonstrated genuine reuse across both repositories. Similar code, common naming, or possible future reuse is insufficient. Any approved extraction must define ownership, versioning, compatibility, release, license, and rollback boundaries before either repository consumes it.

## Public contribution prerequisite

Code proposed for the public Event repository is an external public contribution, not an implicit private-to-public copy. Every non-bot contributor must satisfy the public repository's CLA v1.0 before merge. The public CLA is an operational draft pending legal review; maintainers must confirm the active agreement and repository check before accepting a contribution. AGPL-3.0-or-later obligations and third-party provenance remain independent of the CLA.

Private implementation work does not authorize relicensing, public source mutation, or bypass of the public contribution workflow. If a reusable change is proposed publicly, submit the smallest independently reviewed public implementation after the separate extraction/contribution decision.

## Verification

Run from the private repository:

```bash
scripts/check-public-private-boundary.sh
dotnet build --configuration Release --verbosity quiet
```

Run the public repository's canonical build separately from its own root. A dirty public worktree is recorded as evidence and is never reset, overwritten, or normalized by private Control Plane work.

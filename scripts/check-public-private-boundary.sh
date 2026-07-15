# ABOUTME: Verifies the independent public/private build graphs and immutable private provenance receipts.
# ABOUTME: Hashes current generated evidence while proving the public repository remains read-only.

#!/usr/bin/env bash

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
contract="$root/deploy/provenance/public-private-boundary.json"

command -v jq >/dev/null || {
  printf 'jq is required to validate the public/private boundary.\n' >&2
  exit 1
}

jq --exit-status '
  .schemaVersion == 1
  and .publicRepository.dependencyOnPrivate == "forbidden"
  and .privateRepository.dependencyOnPublicSource == "none"
  and .sharedExtraction.decision == "requires-separate-approval-and-genuine-reuse"
  and .externalContributions.claPath == "legal/CLA.md"
  and .externalContributions.claVersion == "1.0"
  and .externalContributions.legalStatus == "operational-draft-pending-legal-review"
' "$contract" >/dev/null || {
  printf 'Public/private boundary contract is invalid.\n' >&2
  exit 1
}

while IFS=$'\t' read -r relative expected; do
  actual="$(sha256sum "$root/$relative" | awk '{print $1}')"
  [[ "$actual" == "$expected" ]] || {
    printf 'Historical provenance receipt changed: %s\n' "$relative" >&2
    exit 1
  }
done < <(
  jq --raw-output \
    '.privateRepository.historicalReceipts[] | [.path, .sha256] | @tsv' \
    "$contract"
)

while IFS=$'\t' read -r relative expected_hash expected_bytes; do
  actual_hash="$(sha256sum "$root/$relative" | awk '{print $1}')"
  actual_bytes="$(wc --bytes < "$root/$relative")"
  [[ "$actual_hash" == "$expected_hash" && "$actual_bytes" == "$expected_bytes" ]] || {
    printf 'Current generated artifact drifted: %s\n' "$relative" >&2
    exit 1
  }
done < <(
  jq --raw-output \
    '.privateRepository.generatedArtifacts[] | [.path, .sha256, .bytes] | @tsv' \
    "$contract"
)

if find "$root" -name '*.csproj' -type f -print0 |
  xargs -0 grep --extended-regexp --line-number \
    'ProjectReference[^>]+(\.\./Event/|Event-Control-Plane)' >/dev/null 2>&1; then
  printf 'Private ProjectReference crosses the repository boundary.\n' >&2
  exit 1
fi

public_relative="$(jq --raw-output '.publicRepository.relativePath' "$contract")"
public_root="$(realpath --canonicalize-existing "$root/$public_relative")"
[[ -d "$public_root/.git" || -f "$public_root/.git" ]] || {
  printf 'Public repository is unavailable: %s\n' "$public_root" >&2
  exit 1
}
cla_path="$public_root/$(jq --raw-output '.externalContributions.claPath' "$contract")"
[[ -f "$cla_path" ]] || {
  printf 'Public legal/CLA.md is missing.\n' >&2
  exit 1
}
grep --fixed-strings --quiet '**Version:** 1.0' "$cla_path"
grep --fixed-strings --ignore-case --quiet 'operational draft pending legal review' "$cla_path"

public_head_before="$(git -C "$public_root" rev-parse HEAD)"
public_status_before="$(git -C "$public_root" status --short --untracked-files=all | sha256sum | awk '{print $1}')"
if find "$public_root" -name '*.csproj' -type f -print0 |
  xargs -0 grep --extended-regexp --line-number \
    'ProjectReference[^>]+Event-Control-Plane' >/dev/null 2>&1; then
  printf 'Public ProjectReference depends on the private Control Plane.\n' >&2
  exit 1
fi
public_head_after="$(git -C "$public_root" rev-parse HEAD)"
public_status_after="$(git -C "$public_root" status --short --untracked-files=all | sha256sum | awk '{print $1}')"
[[ "$public_head_before" == "$public_head_after" &&
   "$public_status_before" == "$public_status_after" ]] || {
  printf 'Public repository changed during boundary verification.\n' >&2
  exit 1
}

printf 'Public/private boundary is independent; public HEAD %s remained read-only.\n' \
  "$public_head_after"

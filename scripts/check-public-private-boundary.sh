#!/usr/bin/env bash
# ABOUTME: Verifies immutable import provenance and independent public/private dependency graphs.
# ABOUTME: Compares the mutable Event observation only through an explicit opt-in mode.

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
contract="$root/deploy/provenance/public-private-boundary.json"

dependency_files() {
  find "$1" -type f \( \
    -name '*.csproj' -o \
    -name '*.props' -o \
    -name '*.targets' -o \
    -name '*.slnx' -o \
    -iname 'nuget.config' -o \
    -name 'packages.lock.json' \
  \) -print0
}

scan_boundary_references() {
  local side="$1"
  local scan_root="$2"
  local file package_pattern path_values package_values

  command -v jq >/dev/null || {
    printf 'jq is required to scan repository dependency locks.\n' >&2
    return 1
  }
  command -v xmllint >/dev/null || {
    printf 'xmllint is required to scan repository dependency XML.\n' >&2
    return 1
  }

  while IFS= read -r -d '' file; do
    if [[ "$file" == */packages.lock.json ]]; then
      if [[ "$side" == "private" ]]; then
        package_pattern='^(ISLAMU\.)?Event\.'
      else
        package_pattern='^(ISLAMU\.)?Event\.ControlPlane(\.|$)'
      fi
      if jq --exit-status --arg pattern "$package_pattern" '
          [.. | objects | to_entries[]?
            | select(.key | test($pattern; "i"))
            | select(.value.type? != "Project")] | length > 0
        ' "$file" >/dev/null; then
        printf '%s package lock crosses the repository boundary: %s\n' \
          "${side^}" "$file" >&2
        return 1
      fi
      continue
    fi

    xmllint --noout "$file" 2>/dev/null || {
      printf 'Dependency XML is malformed: %s\n' "$file" >&2
      return 1
    }
    path_values="$(xmllint --xpath '
        //*[local-name()="ProjectReference"]/@Include
        | //*[local-name()="ProjectReference"]/@Update
        | //*[local-name()="Project"]/@Path
        | //*[local-name()="HintPath"]/text()
        | //*[local-name()="Import"]/@Project
        | //*[local-name()="RestoreSources"]/text()
        | //*[local-name()="RestoreAdditionalProjectSources"]/text()
        | //*[local-name()="RestoreFallbackFolders"]/text()
        | //*[local-name()="RestoreAdditionalProjectFallbackFolders"]/text()
        | //*[local-name()="packageSources"]/*[local-name()="add"]/@value
      ' "$file" 2>/dev/null | tr '\\' '/' || true)"
    package_values="$(xmllint --xpath '
        //*[local-name()="PackageReference"]/@Include
        | //*[local-name()="PackageReference"]/@Update
        | //*[local-name()="PackageDownload"]/@Include
        | //*[local-name()="PackageDownload"]/@Update
      ' "$file" 2>/dev/null || true)"

    if [[ "$side" == "private" ]]; then
      if grep --extended-regexp --ignore-case --quiet \
          '(^|[^A-Za-z0-9_.-])Event/' <<< "$path_values" \
        || grep --extended-regexp --ignore-case --quiet \
          '"(ISLAMU\.)?Event(\.[A-Za-z0-9_.-]+)?"' <<< "$package_values"; then
        printf 'Private dependency crosses the repository boundary: %s\n' "$file" >&2
        return 1
      fi
    elif grep --fixed-strings --ignore-case --quiet \
        'Event-Control-Plane' <<< "$path_values" \
      || grep --extended-regexp --ignore-case --quiet \
        '"(ISLAMU\.)?Event\.ControlPlane(\.[A-Za-z0-9_.-]+)?"' <<< "$package_values"; then
      printf 'Public dependency crosses the repository boundary: %s\n' "$file" >&2
      return 1
    fi
  done < <(dependency_files "$scan_root")
}

capture_public_state() {
  local public_root="$1"
  local status_path="$2"
  git -C "$public_root" status --short --untracked-files=all > "$status_path"
}

verify_current_reference() {
  local public_root="$1"
  local observation="$2"
  local observation_dir expected_status actual_status expected_remote expected_branch expected_head

  observation_dir="$(dirname "$observation")"
  expected_status="$observation_dir/$(jq --raw-output '.literalStatusPath' "$observation")"
  actual_status="$(mktemp)"
  trap 'rm -f "$actual_status"' RETURN

  expected_remote="$(jq --raw-output '.remote' "$observation")"
  expected_branch="$(jq --raw-output '.branch' "$observation")"
  expected_head="$(jq --raw-output '.head' "$observation")"
  [[ "$(git -C "$public_root" remote get-url origin)" == "$expected_remote" ]] || {
    printf 'Current Event remote differs from the dated observation.\n' >&2
    return 1
  }
  [[ "$(git -C "$public_root" branch --show-current)" == "$expected_branch" ]] || {
    printf 'Current Event branch differs from the dated observation.\n' >&2
    return 1
  }
  [[ "$(git -C "$public_root" rev-parse HEAD)" == "$expected_head" ]] || {
    printf 'Current Event HEAD differs from the dated observation.\n' >&2
    return 1
  }
  capture_public_state "$public_root" "$actual_status"
  cmp --silent "$expected_status" "$actual_status" || {
    printf 'Current Event literal status differs from the dated observation.\n' >&2
    return 1
  }
}

case "${1:-}" in
  --scan-private)
    [[ $# -eq 2 ]] || { printf 'Usage: %s --scan-private ROOT\n' "$0" >&2; exit 64; }
    scan_boundary_references private "$2"
    exit
    ;;
  --scan-public)
    [[ $# -eq 2 ]] || { printf 'Usage: %s --scan-public ROOT\n' "$0" >&2; exit 64; }
    scan_boundary_references public "$2"
    exit
    ;;
  --verify-current-reference)
    [[ $# -eq 1 ]] || { printf 'Usage: %s [--verify-current-reference]\n' "$0" >&2; exit 64; }
    verify_observation=true
    ;;
  '')
    verify_observation=false
    ;;
  *)
    printf 'Usage: %s [--verify-current-reference]\n' "$0" >&2
    exit 64
    ;;
esac

command -v jq >/dev/null || {
  printf 'jq is required to validate the public/private boundary.\n' >&2
  exit 1
}

jq --exit-status '
  .schemaVersion == 2
  and .publicRepository.dependencyOnPrivate == "forbidden"
  and .privateRepository.dependencyOnPublicSource == "none"
  and .privateRepository.canonicalImportReceipt.mutable == false
  and .privateRepository.canonicalImportReceipt.rowCount == 73
  and .sharedExtraction.decision == "requires-separate-approval-and-genuine-reuse"
  and .externalContributions.claPath == "legal/CLA.md"
  and .externalContributions.claVersion == "1.0"
  and .externalContributions.legalStatus == "operational-draft-pending-legal-review"
' "$contract" >/dev/null || {
  printf 'Public/private boundary contract is invalid.\n' >&2
  exit 1
}

receipt_rows=0
while IFS=$'\t' read -r relative expected; do
  actual="$(sha256sum "$root/$relative" | awk '{print $1}')"
  [[ "$actual" == "$expected" ]] || {
    printf 'Canonical import receipt changed: %s\n' "$relative" >&2
    exit 1
  }
  if [[ "$relative" == *.manifest.csv ]]; then
    receipt_rows=$((receipt_rows + $(wc --lines < "$root/$relative") - 1))
  fi
done < <(
  jq --raw-output \
    '.privateRepository.canonicalImportReceipt.artifacts[] | [.path, .sha256] | @tsv' \
    "$contract"
)
[[ "$receipt_rows" -eq 73 ]] || {
  printf 'Canonical import receipt must contain exactly 73 manifest rows.\n' >&2
  exit 1
}

generated_observation="$root/$(jq --raw-output \
  '.privateRepository.canonicalImportReceipt.generatedArtifactsObservation' "$contract")"
while IFS=$'\t' read -r relative expected_hash expected_bytes; do
  actual_hash="$(sha256sum "$root/$relative" | awk '{print $1}')"
  actual_bytes="$(wc --bytes < "$root/$relative")"
  [[ "$actual_hash" == "$expected_hash" && "$actual_bytes" == "$expected_bytes" ]] || {
    printf 'Current generated artifact drifted: %s\n' "$relative" >&2
    exit 1
  }
done < <(
  jq --raw-output '.artifacts[] | [.path, .sha256, .bytes] | @tsv' "$generated_observation"
)

scan_boundary_references private "$root"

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

public_status_before="$(mktemp)"
public_status_after="$(mktemp)"
trap 'rm -f "$public_status_before" "$public_status_after"' EXIT
public_head_before="$(git -C "$public_root" rev-parse HEAD)"
capture_public_state "$public_root" "$public_status_before"
scan_boundary_references public "$public_root"
public_head_after="$(git -C "$public_root" rev-parse HEAD)"
capture_public_state "$public_root" "$public_status_after"
if [[ "$public_head_before" != "$public_head_after" ]] || ! cmp --silent "$public_status_before" "$public_status_after"; then
  printf 'Public repository drifted during boundary verification; an external writer changed it.\n' >&2
  printf 'Before HEAD/status SHA-256: %s %s\n' \
    "$public_head_before" "$(sha256sum "$public_status_before" | awk '{print $1}')" >&2
  printf 'After HEAD/status SHA-256:  %s %s\n' \
    "$public_head_after" "$(sha256sum "$public_status_after" | awk '{print $1}')" >&2
  exit 1
fi

if [[ "$verify_observation" == true ]]; then
  reference_observation="$root/$(jq --raw-output '.currentReferenceObservation' "$contract")"
  verify_current_reference "$public_root" "$reference_observation"
fi

printf 'Public/private boundary is independent; public HEAD %s and literal status remained read-only.\n' \
  "$public_head_after"

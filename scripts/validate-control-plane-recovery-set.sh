# ABOUTME: Validates a complete checksum-bound Control Plane recovery set before any live mutation.
# ABOUTME: Rejects missing, altered, symlinked, excluded, or release-incompatible recovery artifacts.

#!/usr/bin/env bash

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
contract="$root/deploy/backup/control-plane-recovery-set.json"

refuse() {
  printf 'Partial recovery set refused: %s\n' "$1" >&2
  exit 1
}

(( $# == 1 )) || refuse 'provide exactly one recovery-set directory'
recovery_set="$1"
[[ -d "$recovery_set" && ! -L "$recovery_set" ]] ||
  refuse 'recovery-set path must be a real directory'

command -v jq >/dev/null || refuse 'jq is required'
jq --exit-status '
  .schemaVersion == 1
  and .contract == "mandatory-v1"
  and (.requiredArtifacts | type == "array" and length > 0)
  and (.excludedArtifacts | type == "array")
' "$contract" >/dev/null || refuse 'repository recovery contract is invalid'

mapfile -t required < <(jq --raw-output '.requiredArtifacts[]' "$contract")
declare -A expected_checksums=()
for artifact in "${required[@]}"; do
  [[ "$artifact" =~ ^[A-Za-z0-9._-]+$ ]] ||
    refuse "unsafe required artifact name: $artifact"
  [[ -f "$recovery_set/$artifact" && ! -L "$recovery_set/$artifact" ]] ||
    refuse "missing or symlinked artifact: $artifact"
  if [[ "$artifact" != "SHA256SUMS" ]]; then
    expected_checksums["$artifact"]=1
  fi
done

while IFS= read -r excluded; do
  [[ ! -e "$recovery_set/$excluded" && ! -L "$recovery_set/$excluded" ]] ||
    refuse "excluded artifact is present: $excluded"
done < <(jq --raw-output '.excludedArtifacts[]' "$contract")

declare -A seen_checksums=()
while IFS= read -r line || [[ -n "$line" ]]; do
  [[ "$line" =~ ^[0-9a-fA-F]{64}[[:space:]][[:space:]]([A-Za-z0-9._-]+)$ ]] ||
    refuse 'SHA256SUMS contains an unsafe or malformed entry'
  artifact="${BASH_REMATCH[1]}"
  [[ -n "${expected_checksums[$artifact]:-}" ]] ||
    refuse "SHA256SUMS contains an unexpected entry: $artifact"
  [[ -z "${seen_checksums[$artifact]:-}" ]] ||
    refuse "SHA256SUMS contains a duplicate entry: $artifact"
  seen_checksums["$artifact"]=1
done < "$recovery_set/SHA256SUMS"

for artifact in "${!expected_checksums[@]}"; do
  [[ -n "${seen_checksums[$artifact]:-}" ]] ||
    refuse "SHA256SUMS is missing: $artifact"
done

(
  cd "$recovery_set"
  sha256sum --check --strict SHA256SUMS
) || refuse 'checksum validation failed'

cmp --silent "$contract" "$recovery_set/recovery-contract.json" ||
  refuse 'recovery contract does not match this release'
cmp --silent \
  "$root/deploy/coolify/control-plane-topologies.json" \
  "$recovery_set/topology-contract.json" ||
  refuse 'topology contract does not match this release'

bundle_version="$(<"$root/policies/cerbos/BUNDLE_VERSION")"
recovered_version="$(<"$recovery_set/cerbos-bundle-version.txt")"
[[ "$recovered_version" == "$bundle_version" ]] ||
  refuse 'Cerbos BUNDLE_VERSION does not match this release'

while IFS= read -r archived_path; do
  [[ "$archived_path" != /* && "$archived_path" != *'/../'* && "$archived_path" != '../'* ]] ||
    refuse 'Cerbos archive contains an unsafe path'
done < <(tar --list --gzip --file "$recovery_set/cerbos-policy-bundle.tgz")

if tar --list --verbose --gzip --file "$recovery_set/cerbos-policy-bundle.tgz" |
  grep --extended-regexp --quiet '^[lh]'; then
  refuse 'Cerbos archive contains a link'
fi

extracted="$(mktemp -d)"
trap 'rm -rf "$extracted"' EXIT
tar --extract --gzip --file "$recovery_set/cerbos-policy-bundle.tgz" --directory "$extracted"
diff --brief --recursive --no-dereference "$root/policies/cerbos" "$extracted" >/dev/null ||
  refuse 'Cerbos policy archive does not match this release'

printf 'Control Plane recovery set is complete, checksum-valid, and release-compatible.\n'

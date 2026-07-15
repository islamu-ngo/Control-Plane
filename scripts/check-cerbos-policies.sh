# ABOUTME: Validates the immutable Cerbos release contract with the digest-pinned compiler and policy tests.
# ABOUTME: Rejects bundle, configuration, deployment, or policy-version drift before PDP activation.

#!/usr/bin/env bash

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
image='ghcr.io/cerbos/cerbos@sha256:c3fe64202e3793b7e9c41c5cbfcf390a51fb28ebce0a7d70754155e70db839c4'
bundle_version="$(<"$root/policies/cerbos/BUNDLE_VERSION")"

[[ "$bundle_version" =~ ^[0-9]{8}_[0-9]+$ ]] || {
  printf 'Cerbos BUNDLE_VERSION is not release-correlated.\n' >&2
  exit 1
}

mapfile -t policies < <(
  find "$root/policies/cerbos/resource_policies" \
    -maxdepth 1 -type f -name '*.yaml' -print | sort
)
(( ${#policies[@]} > 0 )) || {
  printf 'No Cerbos resource policies were found.\n' >&2
  exit 1
}
for policy in "${policies[@]}"; do
  grep --fixed-strings --quiet "version: \"$bundle_version\"" "$policy" || {
    printf 'Cerbos policy version mismatch: %s\n' "${policy#"$root/"}" >&2
    exit 1
  }
done

configuration="$root/docker/cerbos/cerbos.yaml"
compose="$root/compose.production.yaml"
app_host="$root/src/Event.ControlPlane.AppHost/Program.cs"
for required in \
  "defaultPolicyVersion: \"$bundle_version\"" \
  'directory: /policies' \
  'watchForChanges: false' \
  'enabled: false'
do
  grep --fixed-strings --quiet "$required" "$configuration" || {
    printf 'Cerbos configuration is missing: %s\n' "$required" >&2
    exit 1
  }
done
for source in "$compose" "$app_host"; do
  grep --fixed-strings --quiet "$image" "$source" || {
    printf 'Cerbos image digest drift: %s\n' "${source#"$root/"}" >&2
    exit 1
  }
  grep --fixed-strings --quiet "$bundle_version" "$source" || {
    printf 'Cerbos bundle version drift: %s\n' "${source#"$root/"}" >&2
    exit 1
  }
done

command -v docker >/dev/null || {
  printf 'docker is required for pinned Cerbos policy validation.\n' >&2
  exit 1
}
docker run --rm \
  --read-only \
  --network none \
  --cap-drop ALL \
  --security-opt no-new-privileges \
  --volume "$root/policies/cerbos:/policies:ro" \
  "$image" \
  compile /policies

printf 'Cerbos bundle %s compiled and passed its policy tests.\n' "$bundle_version"

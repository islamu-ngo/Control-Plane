# ABOUTME: Fails when checked OpenAPI or generated clients are stale or generation is nondeterministic.
# ABOUTME: Compares tracked inputs with one generation and then byte-compares a second generation.

#!/usr/bin/env bash

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
generator="$root/scripts/generate-control-plane-contracts.sh"
artifacts=(
  "src/Event.ControlPlane.API/schemas/openapi.json"
  "src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs"
  "src/Event.ControlPlane.Infrastructure/Coolify/Generated/CoolifyApiClient.g.cs"
)
baseline="$(mktemp -d)"
first="$(mktemp -d)"
trap 'rm -rf "$baseline" "$first"' EXIT

for artifact in "${artifacts[@]}"; do
  mkdir -p "$baseline/$(dirname "$artifact")" "$first/$(dirname "$artifact")"
  cp "$root/$artifact" "$baseline/$artifact"
done

bash "$generator"
stale=0
for artifact in "${artifacts[@]}"; do
  if ! cmp -s "$baseline/$artifact" "$root/$artifact"; then
    printf 'stale generated artifact: %s\n' "$artifact" >&2
    stale=1
  fi
  cp "$root/$artifact" "$first/$artifact"
done

bash "$generator"
for artifact in "${artifacts[@]}"; do
  if ! cmp -s "$first/$artifact" "$root/$artifact"; then
    printf 'nondeterministic generated artifact: %s\n' "$artifact" >&2
    exit 1
  fi
done

if (( stale != 0 )); then
  printf 'Regenerate and commit the listed artifacts.\n' >&2
  exit 1
fi

printf 'Generated contracts are current and deterministic.\n'

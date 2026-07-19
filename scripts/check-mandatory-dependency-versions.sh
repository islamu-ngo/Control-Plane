# ABOUTME: Validates mandatory dependency pins across source, deployment, policy, tools, and generated contracts.
# ABOUTME: Runs policy, deterministic contract, and serialized real-provider compatibility gates after static checks.

#!/usr/bin/env bash

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
matrix="$root/deploy/versions/mandatory-dependencies.json"

command -v jq >/dev/null || {
  printf 'jq is required to validate mandatory dependency versions.\n' >&2
  exit 1
}
jq --exit-status '
  .schemaVersion == 1
  and (.components | keys | sort)
    == ["aspire", "cerbos", "dotnet", "keycloak", "openapi", "postgresql", "svix"]
  and ([.components[] |
    (.owner | type == "string" and length > 0)
    and (.cadence | type == "string" and length > 0)
    and (.compatibilityGate | type == "string" and length > 0)
    and (.rollbackBoundary | type == "string" and length > 0)
  ] | all)
  and (.releaseImages.productionValidationBase |
    type == "string" and test("@sha256:[0-9a-f]{64}$"))
' "$matrix" >/dev/null || {
  printf 'Mandatory dependency version matrix is invalid.\n' >&2
  exit 1
}

require_pin() {
  local value="$1"
  shift
  for source in "$@"; do
    grep --fixed-strings --quiet "$value" "$source" || {
      printf 'Mandatory version %s is missing from %s\n' "$value" "${source#"$root/"}" >&2
      exit 1
    }
  done
}

verify_registry_image() {
  local image="$1"
  local expected_digest="${image##*@}"
  local result
  if ! result="$(docker buildx imagetools inspect "$image" --format \
    '{{.Name}}|{{.Manifest.Digest}}|{{range .Manifest.Manifests}}{{if and (eq .Platform.OS "linux") (eq .Platform.Architecture "amd64")}}linux/amd64={{.Digest}}{{end}}{{end}}')"; then
    printf 'Pinned registry image cannot be resolved: %s\n' "$image" >&2
    exit 1
  fi

  local observed_name observed_digest platform
  IFS='|' read -r observed_name observed_digest platform <<< "$result"
  if [[ "$observed_name" != "$image"
      || "$observed_digest" != "$expected_digest"
      || ! "$platform" =~ ^linux/amd64=sha256:[0-9a-f]{64}$ ]]; then
    printf 'Pinned registry image identity or linux/amd64 content is invalid: %s\n' "$image" >&2
    exit 1
  fi
}

packages="$root/Directory.Packages.props"
app_host="$root/src/Event.ControlPlane.AppHost/Program.cs"
compose="$root/compose.production.yaml"
topology="$root/deploy/coolify/control-plane-topologies.json"
api_dockerfile="$root/src/Event.ControlPlane.API/Dockerfile"
blazor_dockerfile="$root/src/Event.ControlPlane.Blazor/Dockerfile"
migration_dockerfile="$root/src/Event.ControlPlane.MigrationService/Dockerfile"
provisioner_dockerfile="$root/docker/keycloak/Dockerfile.provisioner"
validation_dockerfile="$root/docker/production-validation/Dockerfile"
application_dockerfiles=("$api_dockerfile" "$blazor_dockerfile" "$migration_dockerfile")

require_pin "$(jq --raw-output '.components.dotnet.sdk' "$matrix")" "$root/global.json"
require_pin '"rollForward": "disable"' "$root/global.json"
require_pin "$(jq --raw-output '.components.dotnet.sdkImage' "$matrix")" "${application_dockerfiles[@]}"
require_pin "$(jq --raw-output '.components.dotnet.runtimeImage' "$matrix")" "${application_dockerfiles[@]}"
require_pin "$(jq --raw-output '.components.aspire.hosting' "$matrix")" "$packages"
require_pin "$(jq --raw-output '.components.postgresql.image' "$matrix")" "$compose" "$topology"
require_pin "$(jq --raw-output '.components.postgresql.entityFrameworkCore' "$matrix")" "$packages"
require_pin "$(jq --raw-output '.components.postgresql.npgsql' "$matrix")" "$packages"
require_pin "$(jq --raw-output '.components.keycloak.image' "$matrix")" "$topology" "$provisioner_dockerfile"
require_pin 'quay.io/keycloak/keycloak' "$app_host"
require_pin '26.5.2' "$app_host"
require_pin "$(jq --raw-output '.releaseImages.productionValidationBase' "$matrix")" "$validation_dockerfile"
require_pin "$(jq --raw-output '.components.cerbos.serverImage' "$matrix")" "$compose" "$topology" "$app_host"
require_pin "$(jq --raw-output '.components.cerbos."Cerbos.Sdk"' "$matrix")" "$packages"
require_pin "$(jq --raw-output '.components.cerbos.policyBundle' "$matrix")" \
  "$root/policies/cerbos/BUNDLE_VERSION" "$compose" "$topology" "$app_host"
require_pin "$(jq --raw-output '.components.svix.serverImage' "$matrix")" "$topology" "$app_host"
require_pin "$(jq --raw-output '.components.openapi.nswag' "$matrix")" "$root/dotnet-tools.json"
require_pin "\"openapi\": \"$(jq --raw-output '.components.openapi.schema' "$matrix")\"" \
  "$root/src/Event.ControlPlane.API/schemas/openapi.json"

if grep --extended-regexp --ignore-case --quiet \
  ':(latest|edge)(["[:space:]]|$)' \
  "$matrix" "$compose" "$topology" "$app_host"; then
  printf 'Mutable mandatory dependency tag is prohibited.\n' >&2
  exit 1
fi

registry_images="$(jq --raw-output '
  [
    .components.dotnet.sdkImage,
    .components.dotnet.runtimeImage,
    .components.postgresql.image,
    .components.keycloak.image,
    .components.cerbos.serverImage,
    .components.svix.serverImage,
    .releaseImages.productionValidationBase
  ] | unique[]
' "$matrix")"
while IFS= read -r image; do
  verify_registry_image "$image"
done <<< "$registry_images"
printf 'Pinned registry images resolve exact linux/amd64 content.\n'

resolved_sdk="$(dotnet --version)"
expected_sdk="$(jq --raw-output '.components.dotnet.sdk' "$matrix")"
if [[ "$resolved_sdk" != "$expected_sdk" ]]; then
  printf 'Resolved SDK %s does not match mandatory SDK %s.\n' "$resolved_sdk" "$expected_sdk" >&2
  exit 1
fi

dotnet restore "$root/Event.ControlPlane.slnx" --locked-mode --verbosity quiet
bash "$root/scripts/check-cerbos-policies.sh"
bash "$root/scripts/check-generated-contracts.sh"
dotnet test --project \
  "$root/tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/Event.ControlPlane.PlatformDependencies.IntegrationTests.csproj" \
  --configuration Release \
  --verbosity quiet

printf 'Mandatory dependency versions are pinned and compatibility-gated.\n'

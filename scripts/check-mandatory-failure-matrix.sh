# ABOUTME: Validates the mandatory dependency outage matrix and runs its executable evidence suites.
# ABOUTME: Rejects incomplete, downgraded, fallback, cached authorization, and secret-bearing contracts.

#!/usr/bin/env bash

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
matrix="$root/deploy/operations/mandatory-failure-matrix.json"

command -v jq >/dev/null || {
  printf 'jq is required to validate the mandatory failure matrix.\n' >&2
  exit 1
}

jq --exit-status '
  .schemaVersion == 1
  and .contract == "mandatory-v1"
  and (.dependencies | keys | sort)
    == ["cerbos", "coolify", "credentials", "keycloak", "postgresql", "svix"]
  and ([.dependencies[] |
    (.outage | type == "string" and length > 0)
    and (.recovery | type == "string" and length > 0)
    and (.failureMode | type == "string" and length > 0)
    and (.evidence | type == "string" and length > 0)
  ] | all)
  and (.prohibitedBehavior | sort)
    == ["cached-success", "local-decision-downgrade", "new-identity-retry", "provider-substitution", "secret-bearing-log"]
' "$matrix" >/dev/null || {
  printf 'Mandatory failure matrix is incomplete or has an unsupported contract.\n' >&2
  exit 1
}

for evidence in \
  stale-policy-version \
  lost-response-ambiguous \
  same-process-recovery \
  secret-safe
do
  grep --fixed-strings --quiet "$evidence" "$matrix" || {
    printf 'Mandatory failure matrix is missing evidence: %s\n' "$evidence" >&2
    exit 1
  }
done

dotnet test --project \
  "$root/tests/Event.ControlPlane.API.IntegrationTests/Event.ControlPlane.API.IntegrationTests.csproj" \
  --configuration Release \
  --verbosity quiet
dotnet test --project \
  "$root/tests/Event.ControlPlane.Infrastructure.IntegrationTests/Event.ControlPlane.Infrastructure.IntegrationTests.csproj" \
  --configuration Release \
  --verbosity quiet
dotnet test --project \
  "$root/tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/Event.ControlPlane.PlatformDependencies.IntegrationTests.csproj" \
  --configuration Release \
  --verbosity quiet

printf 'Mandatory dependency failure matrix is complete and executable.\n'

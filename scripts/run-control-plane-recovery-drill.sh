# ABOUTME: Runs the disposable behavioral recovery drill for a validated Control Plane recovery set.
# ABOUTME: Reuses the serialized real-provider graph to prove identity, policy, webhook, and recovery behavior.

#!/usr/bin/env bash

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
(( $# == 1 )) || {
  printf 'Usage: %s RECOVERY_SET_DIRECTORY\n' "${0##*/}" >&2
  exit 1
}

bash "$root/scripts/validate-control-plane-recovery-set.sh" "$1"
dotnet test --project \
  "$root/tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/Event.ControlPlane.PlatformDependencies.IntegrationTests.csproj" \
  --configuration Release \
  --verbosity quiet

printf 'Control Plane disposable recovery drill passed.\n'

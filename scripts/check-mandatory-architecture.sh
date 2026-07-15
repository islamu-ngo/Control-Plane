# ABOUTME: Runs the closed mandatory-stack architecture, behavior, policy, contract, and provider acceptance gates.
# ABOUTME: Proves one fail-closed provider per capability with no local engine, selector, or fallback.

#!/usr/bin/env bash

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

dotnet test --project \
  "$root/tests/Event.ControlPlane.Architecture.Tests/Event.ControlPlane.Architecture.Tests.csproj" \
  --configuration Release \
  --verbosity quiet
dotnet test --project \
  "$root/tests/Event.ControlPlane.Application.UnitTests/Event.ControlPlane.Application.UnitTests.csproj" \
  --configuration Release \
  --verbosity quiet
dotnet test --project \
  "$root/tests/Event.ControlPlane.API.IntegrationTests/Event.ControlPlane.API.IntegrationTests.csproj" \
  --configuration Release \
  --verbosity quiet
dotnet test --project \
  "$root/tests/Event.ControlPlane.Infrastructure.IntegrationTests/Event.ControlPlane.Infrastructure.IntegrationTests.csproj" \
  --configuration Release \
  --verbosity quiet
bash "$root/scripts/check-cerbos-policies.sh"
bash "$root/scripts/check-generated-contracts.sh"
dotnet test --project \
  "$root/tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/Event.ControlPlane.PlatformDependencies.IntegrationTests.csproj" \
  --configuration Release \
  --verbosity quiet

printf 'Mandatory architecture acceptance gate passed.\n'

# ABOUTME: Regenerates the private Control Plane OpenAPI client and the checked Coolify transport client.
# ABOUTME: Uses repository-pinned .NET tools and project-local NSwag configurations from stable inputs.

#!/usr/bin/env bash

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

DOTNET_ENVIRONMENT=Development ASPNETCORE_ENVIRONMENT=Development \
dotnet build "$root/src/Event.ControlPlane.API/Event.ControlPlane.API.csproj" \
  --configuration Release \
  --verbosity quiet

(
  cd "$root/src/Event.ControlPlane.Blazor"
  dotnet nswag run nswag.json
)

(
  cd "$root/src/Event.ControlPlane.Client"
  dotnet nswag run nswag.json
)

sed -i 's/[[:space:]]*$//' \
  "$root/src/Event.ControlPlane.API/schemas/openapi.json" \
  "$root/src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs" \
  "$root/src/Event.ControlPlane.Infrastructure/Coolify/Generated/CoolifyApiClient.g.cs"

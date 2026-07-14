# ABOUTME: Probes a Control Plane HTTP health endpoint without adding a runtime HTTP package.
# ABOUTME: Uses the container-local listener and fails unless the first response status is 200.

#!/usr/bin/env bash

set -euo pipefail

host="${HEALTHCHECK_HOST:-127.0.0.1}"
port="${HEALTHCHECK_PORT:-8080}"
path="${HEALTHCHECK_PATH:-/alive}"
host_header="${HEALTHCHECK_HOST_HEADER:-localhost}"

exec 3<>"/dev/tcp/${host}/${port}"
printf 'GET %s HTTP/1.1\r\nHost: %s\r\nConnection: close\r\n\r\n' \
  "$path" "$host_header" >&3
read -r _ status _ <&3

[[ "$status" == "200" ]]

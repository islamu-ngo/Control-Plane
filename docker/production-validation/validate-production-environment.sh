# ABOUTME: Validates production secret references and the partner identity binding without printing values.
# ABOUTME: Fails before network access when deployment inputs are empty, sampled, duplicated, or malformed.

#!/bin/sh

set -eu

fail() {
  printf '[control-plane-production-validation] ERROR: %s\n' "$1" >&2
  exit 1
}

validate_secret() {
  name="$1"
  value="$2"
  normalized="$(printf '%s' "$value" | tr '[:upper:]' '[:lower:]')"

  [ "${#value}" -ge 16 ] || fail "$name must contain at least 16 characters."
  case "$normalized" in
    changeme|change-me|password|secret|sample|example|*sample*|*placeholder*|*static-validation-only*|*local-development-only*|replace-with-*)
      fail "$name contains a known sample or sentinel value."
      ;;
  esac
}

validate_production_url() {
  name="$1"
  value="$2"
  normalized="$(printf '%s' "$value" | tr '[:upper:]' '[:lower:]')"

  case "$normalized" in
    https://*example*|https://*.test*|http://*|*localhost*|*127.0.0.1*)
      fail "$name must identify a non-sample production HTTPS endpoint."
      ;;
    https://*) ;;
    *) fail "$name must be an HTTPS endpoint." ;;
  esac
}

validate_dedicated_realm() {
  name="$1"
  value="$2"

  case "$value" in
    ISLAMU-Control-Plane-Admin) ;;
    *) fail "$name must be ISLAMU-Control-Plane-Admin." ;;
  esac
}

validate_authority_realm() {
  name="$1"
  value="$2"
  realm="$3"
  authority_body="${value#https://}"

  case "$value" in
    https://*) ;;
    *) fail "$name must be an HTTPS endpoint." ;;
  esac

  case "$authority_body" in
    *:*@*|*\?*|*#*)
      fail "$name must be an HTTPS realm URL without credentials, query, or fragment."
      ;;
  esac

  case "$authority_body" in
    /*) fail "$name must include a host before /realms/$realm." ;;
  esac

  case "$authority_body" in
    */realms/$realm) ;;
    */realms/*) fail "$name realm must match KEYCLOAK_REALM." ;;
    *) fail "$name must include /realms/$realm." ;;
  esac

  case "$authority_body" in
    *//*) fail "$name must be an HTTPS realm URL without duplicate slashes." ;;
  esac
}

validate_dns_host() {
  name="$1"
  value="$2"

  [ -n "$value" ] && [ "${#value}" -le 253 ] \
    || fail "$name must be an exact DNS host containing at most 253 characters."
  case "$value" in
    \*|*\**|*://*|*:*|*/*|*\\*|.*|*.|*..*|*[!A-Za-z0-9.-]*)
      fail "$name must be an exact DNS host without wildcard, scheme, port, path, or whitespace."
      ;;
  esac

  case "$value" in
    *[!0-9.]*) ;;
    *) fail "$name must be an exact DNS host, not a numeric IP address." ;;
  esac

  printf '%s\n' "$value" | awk -F. '
    {
      for (field = 1; field <= NF; field++) {
        if (length($field) < 1 || length($field) > 63 ||
            ($field !~ /^[A-Za-z0-9][A-Za-z0-9-]*[A-Za-z0-9]$/ &&
             $field !~ /^[A-Za-z0-9]$/)) {
          exit 1
        }
      }
    }
  ' || fail "$name contains an invalid DNS label."
}

validate_public_url_host() {
  name="$1"
  value="$2"
  expected_host="$3"
  authority="${value#https://}"
  authority="${authority%%/*}"

  [ "$authority" = "$expected_host" ] \
    || fail "$name host must exactly match its configured public host."
}

validate_ipv6_literal() {
  value="$1"
  printf '%s\n' "$value" | awk '
    function valid_group(group) {
      return length(group) >= 1 && length(group) <= 4 && group ~ /^[0-9A-Fa-f]+$/
    }
    {
      address = $0
      if (address !~ /^[0-9A-Fa-f:]+$/) exit 1
      compressed = index(address, "::") > 0
      rest = address
      if (compressed) {
        sub(/::/, "#", rest)
        if (index(rest, "::") > 0) exit 1
      }
      count = split(rest, sides, "#")
      groups = 0
      for (side = 1; side <= count; side++) {
        if (sides[side] == "") continue
        group_count = split(sides[side], values, ":")
        for (field = 1; field <= group_count; field++) {
          if (!valid_group(values[field])) exit 1
          groups++
        }
      }
      if (compressed ? groups >= 8 : groups != 8) exit 1
    }
  '
}

validate_trusted_network() {
  name="$1"
  value="$2"
  case "$value" in
    */*) ;;
    *) fail "$name must be an IP network in CIDR notation." ;;
  esac

  address="${value%/*}"
  prefix="${value##*/}"
  case "$prefix" in
    ''|*[!0-9]*) fail "$name has an invalid prefix length." ;;
  esac
  [ "$prefix" = "0" ] || [ "${prefix#0}" = "$prefix" ] \
    || fail "$name has a non-canonical prefix length."

  case "$address" in
    *:*)
      [ "$prefix" -ge 64 ] && [ "$prefix" -le 128 ] \
        || fail "$name IPv6 prefixes must be between 64 and 128."
      validate_ipv6_literal "$address" \
        || fail "$name contains an invalid IPv6 address."
      normalized="$(printf '%s' "$address" | tr '[:upper:]' '[:lower:]')"
      case "$normalized" in
        ::1)
          [ "$prefix" -eq 128 ] || fail "$name loopback must use ::1/128."
          ;;
        fc*|fd*) ;;
        *) fail "$name must be loopback or an IPv6 unique-local network." ;;
      esac
      ;;
    *)
      [ "$prefix" -ge 16 ] && [ "$prefix" -le 32 ] \
        || fail "$name IPv4 prefixes must be between 16 and 32."
      printf '%s\n' "$address" | awk -v prefix="$prefix" -F. '
        NF != 4 { exit 1 }
        {
          for (field = 1; field <= 4; field++) {
            if ($field !~ /^[0-9]+$/ ||
                (length($field) > 1 && substr($field, 1, 1) == "0") ||
                $field < 0 || $field > 255) exit 1
          }
          if (!($1 == 10 || $1 == 127 ||
                ($1 == 172 && $2 >= 16 && $2 <= 31) ||
                ($1 == 192 && $2 == 168))) exit 1
          numeric_address = ((($1 * 256) + $2) * 256 + $3) * 256 + $4
          network_size = 2 ^ (32 - prefix)
          if (numeric_address % network_size != 0) exit 1
        }
      ' || fail "$name must be loopback or an RFC1918 network."
      ;;
  esac
}

validate_deployment_secrets_file() {
  name="$1"
  value="$2"
  expected_deployment_secret_metadata='1654:65532:440'

  [ -n "$value" ] && [ "${value#/}" != "$value" ] \
    || fail "$name must be an absolute path."
  [ ! -L "$value" ] || fail "$name must not identify a symbolic link."
  [ -f "$value" ] || fail "$name must identify a regular file."
  parent="${value%/*}"
  [ -n "$parent" ] || parent=/
  [ ! -L "$parent" ] \
    || fail "$name must have a non-symlink protected parent directory."
  canonical_parent="$(realpath "$parent" 2>/dev/null)" \
    || fail "$name parent could not be resolved."
  [ "$canonical_parent" = "$parent" ] \
    || fail "$name must have a non-symlink protected parent directory."
  parent_metadata="$(stat -c '%u:%a' "$parent" 2>/dev/null)" \
    || fail "$name parent metadata could not be read."
  printf '%s\n' "$parent_metadata" | awk -F: '
    $1 != 0 { exit 1 }
    $2 == "1777" { exit 0 }
    $2 !~ /^[0-7][0-7][0-7]$/ { exit 1 }
    {
      group = substr($2, 2, 1)
      other = substr($2, 3, 1)
      if (group == 2 || group == 3 || group == 6 || group == 7 ||
          other == 2 || other == 3 || other == 6 || other == 7) exit 1
    }
  ' || fail "$name must have a protected parent directory."
  metadata="$(stat -c '%u:%g:%a' "$value" 2>/dev/null)" \
    || fail "$name metadata could not be read."
  [ "$metadata" = "$expected_deployment_secret_metadata" ] \
    || fail "$name must be owned by UID 1654 and GID 65532 with mode 0440."
  [ -r "$value" ] || fail "$name must be readable by the validation process."
  size="$(wc -c 2>/dev/null < "$value")" \
    || fail "$name contents could not be read."
  size="$(printf '%s' "$size" | tr -d '[:space:]')"
  [ "$size" -ge 2 ] && [ "$size" -le 262144 ] \
    || fail "$name must contain between 2 bytes and 256 KiB."
}

validate_secret CONTROL_PLANE_POSTGRES_PASSWORD "${CONTROL_PLANE_POSTGRES_PASSWORD:-}"
validate_secret KEYCLOAK_ADMIN_CLIENT_SECRET "${KEYCLOAK_ADMIN_CLIENT_SECRET:-}"
validate_secret KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET "${KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET:-}"
validate_secret KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET "${KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET:-}"
validate_secret CONTROL_PLANE_INITIALIZATION_SECRET "${CONTROL_PLANE_INITIALIZATION_SECRET:-}"
validate_secret SVIX_AUTH_TOKEN "${SVIX_AUTH_TOKEN:-}"

if [ "$CONTROL_PLANE_POSTGRES_PASSWORD" = "$KEYCLOAK_ADMIN_CLIENT_SECRET" ] \
  || [ "$CONTROL_PLANE_POSTGRES_PASSWORD" = "$KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET" ] \
  || [ "$CONTROL_PLANE_POSTGRES_PASSWORD" = "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET" ] \
  || [ "$KEYCLOAK_ADMIN_CLIENT_SECRET" = "$KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET" ] \
  || [ "$KEYCLOAK_ADMIN_CLIENT_SECRET" = "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET" ] \
  || [ "$KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET" = "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET" ] \
  || [ "$CONTROL_PLANE_INITIALIZATION_SECRET" = "$CONTROL_PLANE_POSTGRES_PASSWORD" ] \
  || [ "$CONTROL_PLANE_INITIALIZATION_SECRET" = "$KEYCLOAK_ADMIN_CLIENT_SECRET" ] \
  || [ "$CONTROL_PLANE_INITIALIZATION_SECRET" = "$KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET" ] \
  || [ "$CONTROL_PLANE_INITIALIZATION_SECRET" = "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET" ]; then
  fail "Production database, identity, and initialization secrets must be distinct."
fi

if [ "$SVIX_AUTH_TOKEN" = "$CONTROL_PLANE_POSTGRES_PASSWORD" ] \
  || [ "$SVIX_AUTH_TOKEN" = "$KEYCLOAK_ADMIN_CLIENT_SECRET" ] \
  || [ "$SVIX_AUTH_TOKEN" = "$KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET" ] \
  || [ "$SVIX_AUTH_TOKEN" = "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET" ] \
  || [ "$SVIX_AUTH_TOKEN" = "$CONTROL_PLANE_INITIALIZATION_SECRET" ]; then
  fail "The Svix token must be distinct from database, identity, and initialization secrets."
fi

validate_production_url CONTROL_PLANE_API_PUBLIC_URL "${CONTROL_PLANE_API_PUBLIC_URL:-}"
validate_production_url CONTROL_PLANE_BLAZOR_PUBLIC_URL "${CONTROL_PLANE_BLAZOR_PUBLIC_URL:-}"
validate_production_url CONTROL_PLANE_OIDC_AUTHORITY "${CONTROL_PLANE_OIDC_AUTHORITY:-}"
validate_production_url KEYCLOAK_INTERNAL_URL "${KEYCLOAK_INTERNAL_URL:-}"
validate_production_url SVIX_ENDPOINT "${SVIX_ENDPOINT:-}"
validate_dedicated_realm KEYCLOAK_REALM "${KEYCLOAK_REALM:-}"
validate_authority_realm CONTROL_PLANE_OIDC_AUTHORITY "${CONTROL_PLANE_OIDC_AUTHORITY:-}" "$KEYCLOAK_REALM"
validate_dns_host CONTROL_PLANE_API_HOST "${CONTROL_PLANE_API_HOST:-}"
validate_dns_host CONTROL_PLANE_BLAZOR_HOST "${CONTROL_PLANE_BLAZOR_HOST:-}"
validate_public_url_host CONTROL_PLANE_API_PUBLIC_URL "${CONTROL_PLANE_API_PUBLIC_URL:-}" "$CONTROL_PLANE_API_HOST"
validate_public_url_host CONTROL_PLANE_BLAZOR_PUBLIC_URL "${CONTROL_PLANE_BLAZOR_PUBLIC_URL:-}" "$CONTROL_PLANE_BLAZOR_HOST"
validate_trusted_network CONTROL_PLANE_TRUSTED_PROXY_NETWORK "${CONTROL_PLANE_TRUSTED_PROXY_NETWORK:-}"
validate_deployment_secrets_file \
  CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE \
  "${CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE:-}"

case "${KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID:-}" in
  01980e90-4a80-7000-8000-000000000001|01980E90-4A80-7000-8000-000000000001)
    fail "KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID contains the documented sample value."
    ;;
esac
printf '%s' "${KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID:-}" \
  | grep -Eq '^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-7[0-9A-Fa-f]{3}-[89ABab][0-9A-Fa-f]{3}-[0-9A-Fa-f]{12}$' \
  || fail "KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID must be a non-sample UUIDv7 identifier."

[ -n "${CONTROL_PLANE_PARTNER_DISPLAY_NAME:-}" ] \
  || fail "CONTROL_PLANE_PARTNER_DISPLAY_NAME is required."
[ "${#CONTROL_PLANE_PARTNER_DISPLAY_NAME}" -le 200 ] \
  || fail "CONTROL_PLANE_PARTNER_DISPLAY_NAME exceeds 200 characters."

printf '[control-plane-production-validation] Production inputs passed structural validation.\n' >&2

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

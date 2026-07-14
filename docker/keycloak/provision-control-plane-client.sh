# ABOUTME: Adds the private Control Plane identity resources to an existing Keycloak realm.
# ABOUTME: Reconciles only owned resources and keeps bootstrap credentials in ephemeral CLI state.

#!/usr/bin/env bash

set -euo pipefail
umask 077

KEYCLOAK_INTERNAL_URL="${KEYCLOAK_INTERNAL_URL:-}"
KEYCLOAK_REALM="${KEYCLOAK_REALM:-ISLAMU}"
KEYCLOAK_ADMIN_REALM="${KEYCLOAK_ADMIN_REALM:-master}"
KEYCLOAK_ADMIN="${KEYCLOAK_ADMIN:-}"
KEYCLOAK_ADMIN_PASSWORD="${KEYCLOAK_ADMIN_PASSWORD:-}"
KEYCLOAK_ADMIN_CLIENT_ID="${KEYCLOAK_ADMIN_CLIENT_ID:-}"
KEYCLOAK_ADMIN_CLIENT_SECRET="${KEYCLOAK_ADMIN_CLIENT_SECRET:-}"
KEYCLOAK_ALLOW_INSECURE_HTTP="${KEYCLOAK_ALLOW_INSECURE_HTTP:-false}"
KEYCLOAK_CONTROL_PLANE_ALLOW_INSECURE_HTTP="${KEYCLOAK_CONTROL_PLANE_ALLOW_INSECURE_HTTP:-false}"
KEYCLOAK_CONTROL_PLANE_PUBLIC_URL="${KEYCLOAK_CONTROL_PLANE_PUBLIC_URL:-}"
KEYCLOAK_CONTROL_PLANE_CLIENT_ID="${KEYCLOAK_CONTROL_PLANE_CLIENT_ID:-islamu-event-control-plane}"
KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID="${KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID:-event-control-plane-api}"
KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET="${KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET:-}"
KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID="${KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID:-event-control-plane-partner-automation}"
KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET="${KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET:-}"
KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID="${KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID:-}"
KEYCLOAK_CONTROL_PLANE_PROVISIONING_REQUIRED="${KEYCLOAK_CONTROL_PLANE_PROVISIONING_REQUIRED:-false}"
KCADM="${KCADM:-/opt/keycloak/bin/kcadm.sh}"

OPERATOR_ROLE="control-plane-operator"
OPERATOR_SCOPE="control-plane.operator"
ROLES_SCOPE="control-plane.roles"
ONBOARDING_CREATE_SCOPE="control-plane.onboarding.create"
ONBOARDING_READ_SCOPE="control-plane.onboarding.read"
ONBOARDING_CANCEL_SCOPE="control-plane.onboarding.cancel"
CUSTOMERS_CREATE_SCOPE="control-plane.customers.create"
TEMP_DIRECTORY=""
KCADM_CONFIG=""

log() {
  printf '[control-plane-keycloak] %s\n' "$1" >&2
}

fail() {
  log "ERROR: $1"
  exit 1
}

require_non_empty() {
  local name="$1"
  local value="$2"

  if [[ -z "$value" ]]; then
    fail "$name is required when the Control Plane realm extension is enabled."
  fi
}

validate_identifier() {
  local name="$1"
  local value="$2"

  if [[ ! "$value" =~ ^[A-Za-z0-9._-]{1,200}$ ]]; then
    fail "$name must contain only letters, digits, dot, underscore, or hyphen."
  fi
}

cleanup() {
  if [[ -n "$TEMP_DIRECTORY" && -d "$TEMP_DIRECTORY" ]]; then
    rm -f "$TEMP_DIRECTORY/kcadm.config" "$TEMP_DIRECTORY/bff-secret.json" \
      "$TEMP_DIRECTORY/partner-machine-secret.json"
    rmdir "$TEMP_DIRECTORY" 2>/dev/null || true
  fi
}

kc() {
  local command="$1"
  shift
  "$KCADM" "$command" --config "$KCADM_CONFIG" "$@"
}

client_uuid() {
  local target="$1"
  local output
  local id
  local client_id
  local found=""

  output="$(kc get clients -r "$KEYCLOAK_REALM" -q "clientId=$target" \
    --fields id,clientId --format csv --noquotes)"
  while IFS=, read -r id client_id; do
    if [[ "$client_id" == "$target" ]]; then
      [[ -z "$found" ]] || fail "Keycloak returned duplicate clientId '$target'."
      found="${id//$'\r'/}"
    fi
  done <<< "$output"
  printf '%s' "$found"
}

client_scope_uuid() {
  local target="$1"
  local output
  local id
  local name
  local found=""

  output="$(kc get client-scopes -r "$KEYCLOAK_REALM" \
    --fields id,name --format csv --noquotes)"
  while IFS=, read -r id name; do
    if [[ "$name" == "$target" ]]; then
      [[ -z "$found" ]] || fail "Keycloak returned duplicate client scope '$target'."
      found="${id//$'\r'/}"
    fi
  done <<< "$output"
  printf '%s' "$found"
}

mapper_uuid() {
  local parent="$1"
  local target="$2"
  local output
  local id
  local name
  local found=""

  output="$(kc get "$parent/protocol-mappers/models" -r "$KEYCLOAK_REALM" \
    --fields id,name --format csv --noquotes)"
  while IFS=, read -r id name; do
    if [[ "$name" == "$target" ]]; then
      [[ -z "$found" ]] || fail "Keycloak returned duplicate protocol mapper '$target'."
      found="${id//$'\r'/}"
    fi
  done <<< "$output"
  printf '%s' "$found"
}

ensure_realm_role() {
  if ! kc get "roles/$OPERATOR_ROLE" -r "$KEYCLOAK_REALM" >/dev/null 2>&1; then
    if ! kc create roles -r "$KEYCLOAK_REALM" \
      -s "name=$OPERATOR_ROLE" \
      -s 'description=Permits assigned operators to use the private Event Control Plane.' >/dev/null 2>&1; then
      kc get "roles/$OPERATOR_ROLE" -r "$KEYCLOAK_REALM" >/dev/null 2>&1 \
        || fail "Could not create realm role '$OPERATOR_ROLE'."
    fi
  fi

  kc update "roles/$OPERATOR_ROLE" -r "$KEYCLOAK_REALM" \
    -s 'description=Permits assigned operators to use the private Event Control Plane.' >/dev/null
}

ensure_client_scope() {
  local name="$1"
  local description="$2"
  local include_in_token_scope="$3"
  local id
  local attributes

  attributes="{\"include.in.token.scope\":\"$include_in_token_scope\",\"display.on.consent.screen\":\"false\"}"
  id="$(client_scope_uuid "$name")"
  if [[ -z "$id" ]]; then
    if ! kc create client-scopes -r "$KEYCLOAK_REALM" \
      -s "name=$name" -s 'protocol=openid-connect' \
      -s "description=$description" -s "attributes=$attributes" >/dev/null 2>&1; then
      id="$(client_scope_uuid "$name")"
      [[ -n "$id" ]] || fail "Could not create client scope '$name'."
    fi
  fi

  id="$(client_scope_uuid "$name")"
  [[ -n "$id" ]] || fail "Client scope '$name' has no identifier after reconciliation."
  kc update "client-scopes/$id" -r "$KEYCLOAK_REALM" \
    -s 'protocol=openid-connect' -s "description=$description" \
    -s "attributes=$attributes" >/dev/null
  printf '%s' "$id"
}

ensure_mapper() {
  local parent="$1"
  local name="$2"
  local mapper_type="$3"
  local config="$4"
  local id

  id="$(mapper_uuid "$parent" "$name")"
  if [[ -z "$id" ]]; then
    if ! kc create "$parent/protocol-mappers/models" -r "$KEYCLOAK_REALM" \
      -s "name=$name" -s 'protocol=openid-connect' \
      -s "protocolMapper=$mapper_type" -s 'consentRequired=false' \
      -s "config=$config" >/dev/null 2>&1; then
      id="$(mapper_uuid "$parent" "$name")"
      [[ -n "$id" ]] || fail "Could not create protocol mapper '$name'."
    fi
  fi

  id="$(mapper_uuid "$parent" "$name")"
  [[ -n "$id" ]] || fail "Protocol mapper '$name' has no identifier after reconciliation."
  kc update "$parent/protocol-mappers/models/$id" -r "$KEYCLOAK_REALM" \
    -s 'protocol=openid-connect' -s "protocolMapper=$mapper_type" \
    -s 'consentRequired=false' -s "config=$config" >/dev/null
}

ensure_api_client() {
  local id

  id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID")"
  if [[ -z "$id" ]]; then
    if ! kc create clients -r "$KEYCLOAK_REALM" \
      -s "clientId=$KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID" \
      -s 'name=Event Control Plane API' -s 'protocol=openid-connect' \
      -s 'enabled=true' -s 'publicClient=false' -s 'bearerOnly=true' \
      -s 'standardFlowEnabled=false' -s 'implicitFlowEnabled=false' \
      -s 'directAccessGrantsEnabled=false' -s 'serviceAccountsEnabled=false' >/dev/null 2>&1; then
      id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID")"
      [[ -n "$id" ]] || fail "Could not create API client '$KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID'."
    fi
  fi

  id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID")"
  [[ -n "$id" ]] || fail "API client reconciliation did not return an identifier."
  kc update "clients/$id" -r "$KEYCLOAK_REALM" \
    -s 'name=Event Control Plane API' -s 'protocol=openid-connect' \
    -s 'enabled=true' -s 'publicClient=false' -s 'bearerOnly=true' \
    -s 'standardFlowEnabled=false' -s 'implicitFlowEnabled=false' \
    -s 'directAccessGrantsEnabled=false' -s 'serviceAccountsEnabled=false' >/dev/null
}

ensure_bff_client() {
  local origin="$1"
  local id
  local attributes

  attributes="{\"pkce.code.challenge.method\":\"S256\",\"post.logout.redirect.uris\":\"$origin/signout-callback-oidc\",\"backchannel.logout.session.required\":\"true\",\"backchannel.logout.revoke.offline.tokens\":\"false\",\"use.refresh.tokens\":\"true\",\"oauth2.device.authorization.grant.enabled\":\"false\",\"oidc.ciba.grant.enabled\":\"false\"}"
  id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_CLIENT_ID")"
  if [[ -z "$id" ]]; then
    if ! kc create clients -r "$KEYCLOAK_REALM" \
      -s "clientId=$KEYCLOAK_CONTROL_PLANE_CLIENT_ID" \
      -s 'name=ISLAMU Event Control Plane (BFF)' \
      -s 'description=Private confidential OIDC client for managed Event Control Plane operators.' \
      -s 'protocol=openid-connect' -s 'enabled=true' -s 'consentRequired=false' \
      -s 'clientAuthenticatorType=client-secret' -s 'publicClient=false' \
      -s 'bearerOnly=false' -s 'standardFlowEnabled=true' \
      -s 'implicitFlowEnabled=false' -s 'directAccessGrantsEnabled=false' \
      -s 'serviceAccountsEnabled=false' -s 'fullScopeAllowed=false' \
      -s "redirectUris=[\"$origin/signin-oidc\"]" \
      -s "webOrigins=[\"$origin\"]" -s "attributes=$attributes" >/dev/null 2>&1; then
      id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_CLIENT_ID")"
      [[ -n "$id" ]] || fail "Could not create BFF client '$KEYCLOAK_CONTROL_PLANE_CLIENT_ID'."
    fi
  fi

  id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_CLIENT_ID")"
  [[ -n "$id" ]] || fail "BFF client reconciliation did not return an identifier."
  kc update "clients/$id" -r "$KEYCLOAK_REALM" \
    -s 'name=ISLAMU Event Control Plane (BFF)' \
    -s 'description=Private confidential OIDC client for managed Event Control Plane operators.' \
    -s 'protocol=openid-connect' -s 'enabled=true' -s 'consentRequired=false' \
    -s 'clientAuthenticatorType=client-secret' -s 'publicClient=false' \
    -s 'bearerOnly=false' -s 'standardFlowEnabled=true' \
    -s 'implicitFlowEnabled=false' -s 'directAccessGrantsEnabled=false' \
    -s 'serviceAccountsEnabled=false' -s 'fullScopeAllowed=false' \
    -s "redirectUris=[\"$origin/signin-oidc\"]" \
    -s "webOrigins=[\"$origin\"]" -s "attributes=$attributes" >/dev/null
}

ensure_partner_machine_client() {
  local id

  id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID")"
  if [[ -z "$id" ]]; then
    if ! kc create clients -r "$KEYCLOAK_REALM" \
      -s "clientId=$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID" \
      -s 'name=Event Control Plane Partner Automation' \
      -s 'description=Confidential client credentials for one partner website or ERP integration.' \
      -s 'protocol=openid-connect' -s 'enabled=true' -s 'consentRequired=false' \
      -s 'clientAuthenticatorType=client-secret' -s 'publicClient=false' \
      -s 'bearerOnly=false' -s 'standardFlowEnabled=false' \
      -s 'implicitFlowEnabled=false' -s 'directAccessGrantsEnabled=false' \
      -s 'serviceAccountsEnabled=true' -s 'fullScopeAllowed=false' \
      -s 'redirectUris=[]' -s 'webOrigins=[]' >/dev/null 2>&1; then
      id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID")"
      [[ -n "$id" ]] || fail "Could not create partner automation client '$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID'."
    fi
  fi

  id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID")"
  [[ -n "$id" ]] || fail "Partner automation client reconciliation did not return an identifier."
  kc update "clients/$id" -r "$KEYCLOAK_REALM" \
    -s 'name=Event Control Plane Partner Automation' \
    -s 'description=Confidential client credentials for one partner website or ERP integration.' \
    -s 'protocol=openid-connect' -s 'enabled=true' -s 'consentRequired=false' \
    -s 'clientAuthenticatorType=client-secret' -s 'publicClient=false' \
    -s 'bearerOnly=false' -s 'standardFlowEnabled=false' \
    -s 'implicitFlowEnabled=false' -s 'directAccessGrantsEnabled=false' \
    -s 'serviceAccountsEnabled=true' -s 'fullScopeAllowed=false' \
    -s 'redirectUris=[]' -s 'webOrigins=[]' >/dev/null
}

attach_default_scope() {
  local client_id="$1"
  local scope_name="$2"
  local scope_id

  scope_id="$(client_scope_uuid "$scope_name")"
  [[ -n "$scope_id" ]] || fail "Required client scope '$scope_name' does not exist in realm '$KEYCLOAK_REALM'."
  kc update "clients/$client_id/default-client-scopes/$scope_id" \
    -r "$KEYCLOAK_REALM" -b '{}' >/dev/null
}

detach_all_client_scopes() {
  local client_id="$1"
  local association
  local output
  local scope_id

  for association in default-client-scopes optional-client-scopes; do
    output="$(kc get "clients/$client_id/$association" -r "$KEYCLOAK_REALM" \
      --fields id --format csv --noquotes)"
    while IFS= read -r scope_id; do
      scope_id="${scope_id//$'\r'/}"
      [[ -n "$scope_id" ]] || continue
      kc delete "clients/$client_id/$association/$scope_id" \
        -r "$KEYCLOAK_REALM" >/dev/null
    done <<< "$output"
  done
}

ensure_operator_role_scope_mapping() {
  local client_id="$1"
  local role_output
  local role_id
  local mapped_output

  role_output="$(kc get "roles/$OPERATOR_ROLE" -r "$KEYCLOAK_REALM" \
    --fields id --format csv --noquotes)"
  role_id="${role_output//$'\r'/}"
  [[ -n "$role_id" ]] || fail "Realm role '$OPERATOR_ROLE' has no identifier."

  mapped_output="$(kc get "clients/$client_id/scope-mappings/realm" -r "$KEYCLOAK_REALM" \
    --fields name --format csv --noquotes)"
  if ! grep -Fxq "$OPERATOR_ROLE" <<< "$mapped_output"; then
    kc create "clients/$client_id/scope-mappings/realm" -r "$KEYCLOAK_REALM" \
      -b "[{\"id\":\"$role_id\",\"name\":\"$OPERATOR_ROLE\"}]" >/dev/null
  fi
}

write_secret_patch() {
  local value="$1"
  local path="$2"
  local escaped="${value//\\/\\\\}"
  escaped="${escaped//\"/\\\"}"
  printf '{"secret":"%s"}\n' "$escaped" > "$path"
}

validate_secret() {
  local name="$1"
  local value="$2"
  local normalized="${value,,}"

  if [[ "$value" =~ [[:cntrl:]] || ${#value} -lt 16 || ${#value} -gt 2048 ]]; then
    fail "$name must be 16-2048 printable characters."
  fi

  case "$normalized" in
    changeme|change-me|password|secret|sample|example|*sample*|*placeholder*|*static-validation-only*|*local-development-only*|replace-with-*)
      fail "$name contains a known sample or sentinel value."
      ;;
  esac
}

authenticate() {
  if [[ -n "$KEYCLOAK_ADMIN_CLIENT_ID" || -n "$KEYCLOAK_ADMIN_CLIENT_SECRET" ]]; then
    require_non_empty "KEYCLOAK_ADMIN_CLIENT_ID" "$KEYCLOAK_ADMIN_CLIENT_ID"
    require_non_empty "KEYCLOAK_ADMIN_CLIENT_SECRET" "$KEYCLOAK_ADMIN_CLIENT_SECRET"
    validate_secret "KEYCLOAK_ADMIN_CLIENT_SECRET" "$KEYCLOAK_ADMIN_CLIENT_SECRET"
    KC_CLI_CLIENT_SECRET="$KEYCLOAK_ADMIN_CLIENT_SECRET" \
      "$KCADM" config credentials --config "$KCADM_CONFIG" \
      --server "$KEYCLOAK_INTERNAL_URL" --realm "$KEYCLOAK_ADMIN_REALM" \
      --client "$KEYCLOAK_ADMIN_CLIENT_ID" >/dev/null
    return
  fi

  require_non_empty "KEYCLOAK_ADMIN" "$KEYCLOAK_ADMIN"
  require_non_empty "KEYCLOAK_ADMIN_PASSWORD" "$KEYCLOAK_ADMIN_PASSWORD"
  validate_secret "KEYCLOAK_ADMIN_PASSWORD" "$KEYCLOAK_ADMIN_PASSWORD"
  KC_CLI_PASSWORD="$KEYCLOAK_ADMIN_PASSWORD" \
    "$KCADM" config credentials --config "$KCADM_CONFIG" \
    --server "$KEYCLOAK_INTERNAL_URL" --realm "$KEYCLOAK_ADMIN_REALM" \
    --user "$KEYCLOAK_ADMIN" >/dev/null
}

main() {
  local origin
  local roles_scope_id
  local bff_client_id
  local partner_machine_client_id
  local scope_name

  if [[ "$KEYCLOAK_CONTROL_PLANE_PROVISIONING_REQUIRED" != "true" \
    && "$KEYCLOAK_CONTROL_PLANE_PROVISIONING_REQUIRED" != "false" ]]; then
    fail "KEYCLOAK_CONTROL_PLANE_PROVISIONING_REQUIRED must be true or false."
  fi

  if [[ -z "$KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET" ]]; then
    if [[ "$KEYCLOAK_CONTROL_PLANE_PROVISIONING_REQUIRED" == "true" ]]; then
      fail "KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET is required for production provisioning."
    fi
    log "KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET is unset; skipping the private realm extension."
    return
  fi

  require_non_empty "KEYCLOAK_INTERNAL_URL" "$KEYCLOAK_INTERNAL_URL"
  require_non_empty "KEYCLOAK_CONTROL_PLANE_PUBLIC_URL" "$KEYCLOAK_CONTROL_PLANE_PUBLIC_URL"
  require_non_empty "KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET" \
    "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET"
  require_non_empty "KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID" \
    "$KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID"
  validate_identifier "KEYCLOAK_REALM" "$KEYCLOAK_REALM"
  validate_identifier "KEYCLOAK_ADMIN_REALM" "$KEYCLOAK_ADMIN_REALM"
  validate_identifier "KEYCLOAK_CONTROL_PLANE_CLIENT_ID" "$KEYCLOAK_CONTROL_PLANE_CLIENT_ID"
  validate_identifier "KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID" "$KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID"
  validate_identifier "KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID" \
    "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID"
  validate_secret "KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET" "$KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET"
  validate_secret "KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET" \
    "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET"
  if [[ "$KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET" == \
    "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET" ]]; then
    fail "Human BFF and partner automation clients must use different secrets."
  fi
  if [[ "$KEYCLOAK_CONTROL_PLANE_CLIENT_ID" == "$KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID" \
    || "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID" == "$KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID" \
    || "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID" == "$KEYCLOAK_CONTROL_PLANE_CLIENT_ID" ]]; then
    fail "API, human BFF, and partner automation client identifiers must be distinct."
  fi
  if [[ ! "$KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID" =~ \
    ^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-7[0-9A-Fa-f]{3}-[89ABab][0-9A-Fa-f]{3}-[0-9A-Fa-f]{12}$ ]]; then
    fail "KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID must be a UUIDv7 identifier."
  fi
  if [[ "${KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID,,}" == \
    "01980e90-4a80-7000-8000-000000000001" ]]; then
    fail "KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID contains the documented sample value."
  fi

  KEYCLOAK_INTERNAL_URL="${KEYCLOAK_INTERNAL_URL%/}"
  origin="${KEYCLOAK_CONTROL_PLANE_PUBLIC_URL%/}"
  if [[ ! "$KEYCLOAK_INTERNAL_URL" =~ ^https?://([A-Za-z0-9.-]+|\[[0-9A-Fa-f:]+\])(:[0-9]{1,5})?(/[A-Za-z0-9._~%/-]+)?$ ]]; then
    fail "KEYCLOAK_INTERNAL_URL must be an absolute HTTP(S) URL without credentials, query, or fragment."
  fi
  if [[ "$KEYCLOAK_INTERNAL_URL" == http://* && "$KEYCLOAK_ALLOW_INSECURE_HTTP" != "true" ]]; then
    fail "HTTP Keycloak access requires KEYCLOAK_ALLOW_INSECURE_HTTP=true for an explicitly trusted network."
  fi
  if [[ ! "$origin" =~ ^https?://([A-Za-z0-9.-]+|\[[0-9A-Fa-f:]+\])(:[0-9]{1,5})?$ ]]; then
    fail "KEYCLOAK_CONTROL_PLANE_PUBLIC_URL must be an exact HTTP(S) origin without path, wildcard, credentials, query, or fragment."
  fi
  if [[ "$origin" == http://* && "$KEYCLOAK_CONTROL_PLANE_ALLOW_INSECURE_HTTP" != "true" ]]; then
    fail "HTTP Control Plane callbacks require KEYCLOAK_CONTROL_PLANE_ALLOW_INSECURE_HTTP=true for local development."
  fi
  if [[ ! -x "$KCADM" ]]; then
    fail "kcadm.sh was not found at '$KCADM'. Run this job with the pinned Keycloak image or set KCADM."
  fi

  TEMP_DIRECTORY="$(mktemp -d "${TMPDIR:-/tmp}/event-control-plane-kcadm.XXXXXX")"
  KCADM_CONFIG="$TEMP_DIRECTORY/kcadm.config"
  trap cleanup EXIT

  log "Authenticating to Keycloak Admin API for additive realm extension '$KEYCLOAK_REALM'."
  authenticate
  kc get "realms/$KEYCLOAK_REALM" >/dev/null \
    || fail "Target realm '$KEYCLOAK_REALM' does not exist; import the core realm first."

  ensure_realm_role
  ensure_client_scope "$OPERATOR_SCOPE" \
    'Permits a human operator to call private Control Plane APIs.' true >/dev/null
  ensure_client_scope "$ONBOARDING_CREATE_SCOPE" \
    'Permits a bound partner machine to create onboarding orders.' true >/dev/null
  ensure_client_scope "$ONBOARDING_READ_SCOPE" \
    'Permits a bound partner machine to read onboarding resources.' true >/dev/null
  ensure_client_scope "$ONBOARDING_CANCEL_SCOPE" \
    'Permits a bound partner machine to cancel onboarding orders.' true >/dev/null
  ensure_client_scope "$CUSTOMERS_CREATE_SCOPE" \
    'Permits a bound partner machine to create customer accounts.' true >/dev/null
  roles_scope_id="$(ensure_client_scope "$ROLES_SCOPE" \
    'Emits the allowlisted Control Plane realm role in access tokens.' false)"
  ensure_mapper "client-scopes/$roles_scope_id" 'control-plane realm roles' \
    'oidc-usermodel-realm-role-mapper' \
    '{"multivalued":"true","userinfo.token.claim":"false","id.token.claim":"false","access.token.claim":"true","claim.name":"realm_access.roles","jsonType.label":"String"}'
  ensure_api_client
  ensure_bff_client "$origin"
  ensure_partner_machine_client
  bff_client_id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_CLIENT_ID")"
  [[ -n "$bff_client_id" ]] || fail "BFF client reconciliation did not return an identifier."
  partner_machine_client_id="$(client_uuid "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID")"
  [[ -n "$partner_machine_client_id" ]] \
    || fail "Partner automation client reconciliation did not return an identifier."

  for scope_name in openid profile email web-origins acr "$OPERATOR_SCOPE" "$ROLES_SCOPE"; do
    attach_default_scope "$bff_client_id" "$scope_name"
  done
  ensure_operator_role_scope_mapping "$bff_client_id"
  ensure_mapper "clients/$bff_client_id" 'event-control-plane-api-audience' \
    'oidc-audience-mapper' \
    "{\"included.client.audience\":\"$KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID\",\"id.token.claim\":\"false\",\"access.token.claim\":\"true\"}"

  detach_all_client_scopes "$partner_machine_client_id"
  for scope_name in "$ONBOARDING_CREATE_SCOPE" "$ONBOARDING_READ_SCOPE" \
    "$ONBOARDING_CANCEL_SCOPE" "$CUSTOMERS_CREATE_SCOPE"; do
    attach_default_scope "$partner_machine_client_id" "$scope_name"
  done
  ensure_mapper "clients/$partner_machine_client_id" 'event-control-plane-api-audience' \
    'oidc-audience-mapper' \
    "{\"included.client.audience\":\"$KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID\",\"id.token.claim\":\"false\",\"access.token.claim\":\"true\"}"
  ensure_mapper "clients/$partner_machine_client_id" 'partner-account-id' \
    'oidc-hardcoded-claim-mapper' \
    "{\"claim.name\":\"partner_account_id\",\"claim.value\":\"$KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID\",\"jsonType.label\":\"String\",\"id.token.claim\":\"false\",\"access.token.claim\":\"true\",\"userinfo.token.claim\":\"false\",\"access.tokenResponse.claim\":\"false\"}"

  write_secret_patch "$KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET" \
    "$TEMP_DIRECTORY/bff-secret.json"
  kc update "clients/$bff_client_id" -r "$KEYCLOAK_REALM" \
    -f "$TEMP_DIRECTORY/bff-secret.json" --merge >/dev/null
  : > "$TEMP_DIRECTORY/bff-secret.json"
  write_secret_patch "$KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET" \
    "$TEMP_DIRECTORY/partner-machine-secret.json"
  kc update "clients/$partner_machine_client_id" -r "$KEYCLOAK_REALM" \
    -f "$TEMP_DIRECTORY/partner-machine-secret.json" --merge >/dev/null
  : > "$TEMP_DIRECTORY/partner-machine-secret.json"

  log "Control Plane realm extension is converged; client secret values remained redacted."
}

main "$@"

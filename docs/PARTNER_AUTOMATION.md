<!-- ABOUTME: Documents private partner-machine onboarding and Svix webhook management. -->
<!-- ABOUTME: Gives redacted client-credentials, portal, idempotency, polling, replay, and recovery examples. -->

# Partner Automation

This API is for a partner's server-side marketing, ERP, or provisioning service. It is not a browser API. Keep the Keycloak client secret in the partner application's secret manager. The Control Plane never returns its Svix API token or stores partner webhook endpoints and signing secrets.

## Client credentials

The private Keycloak provisioner creates a confidential service-account client bound to one UUIDv7 `partner_account_id`. Obtain an access token from the configured realm and send it only to the Control Plane API:

```bash
TOKEN="$(curl --fail --silent --show-error \
  --request POST "${KEYCLOAK_URL}/realms/${KEYCLOAK_REALM}/protocol/openid-connect/token" \
  --data-urlencode 'grant_type=client_credentials' \
  --data-urlencode "client_id=${PARTNER_CLIENT_ID}" \
  --data-urlencode "client_secret=${PARTNER_CLIENT_SECRET}" \
  --data-urlencode 'scope=control-plane.customers.create control-plane.onboarding.create control-plane.onboarding.read control-plane.onboarding.cancel' \
  | jq --raw-output '.access_token')"
```

The API validates issuer, audience, allowlisted `azp`, machine actor kind, exact scope, and partner binding. A human token, Event directional credential, or Coolify token cannot substitute for this token.

## Webhook management

Request short-lived, owner-scoped Svix App Portal access from the partner service. The Control Plane creates or reuses one opaque Svix application mapping for the authenticated partner and returns only an HTTPS portal URL plus its expiry. The response is `no-store`, expires after 15 minutes, and grants only base viewing plus endpoint and endpoint-secret management. It contains no Svix API token.

```bash
curl --fail-with-body \
  --request POST "${CONTROL_PLANE_URL}/api/webhooks/portal-access" \
  --header "Authorization: Bearer ${TOKEN}"
```

Open the returned URL only in the intended partner administrator's browser, complete endpoint and signing-secret management in Svix, and discard the URL at expiry. Do not persist or proxy it. There is no Control Plane endpoint, secret-rotation, or secret-revocation API; Svix owns those lifecycle operations.

## Customer and order

Create or deterministically replay a partner-owned customer:

```bash
curl --fail-with-body \
  --request POST "${CONTROL_PLANE_URL}/api/partner-customers" \
  --header "Authorization: Bearer ${TOKEN}" \
  --header 'Content-Type: application/json' \
  --header 'Idempotency-Key: erp-customer-42-v1' \
  --data '{
    "displayName": "Redacted Customer",
    "externalReference": "erp-customer-42",
    "commercialAttributionReference": "partner-contract-redacted"
  }'
```

The exact approved profile revision and hash come from the operator-managed customer profile. A repeated external reference with the same canonical request replays the existing resource. Reusing an idempotency key or external reference with different content returns RFC 7807 conflict details.

### Dedicated instance

```json
{
  "customerAccountId": "01980000-0000-7000-8000-000000000042",
  "externalSource": "partner-erp",
  "externalReference": "order-dedicated-1042",
  "profileRevision": 3,
  "expectedProfileHash": "<64-lowercase-hex-profile-hash>",
  "fulfillmentMode": "dedicatedInstance",
  "eventDeploymentMode": "singleTenant",
  "infrastructurePlacement": "dedicatedServer",
  "targetManagedInstanceId": null,
  "dedicatedDeploymentId": "01980000-0000-7000-8000-000000000072"
}
```

### Tenant in an existing instance

```json
{
  "customerAccountId": "01980000-0000-7000-8000-000000000042",
  "externalSource": "partner-erp",
  "externalReference": "order-tenant-2042",
  "profileRevision": 4,
  "expectedProfileHash": "<64-lowercase-hex-profile-hash>",
  "fulfillmentMode": "tenantInExistingInstance",
  "eventDeploymentMode": "multiTenant",
  "infrastructurePlacement": null,
  "targetManagedInstanceId": "01980000-0000-7000-8000-000000000062",
  "tenant": {
    "tenantName": "Redacted Customer Community",
    "tenantSlug": "redacted-customer",
    "administrator": {
      "externalIdentity": null,
      "invitation": {
        "email": "tenant-admin@example.test",
        "firstName": "Tenant",
        "lastName": "Administrator",
        "displayName": "Tenant Administrator"
      }
    }
  }
}
```

First send the body to `POST /api/client-onboarding/preview`; use a stable `Idempotency-Key`. For either fulfillment mode, copy the returned `previewId` and `previewHash` into the otherwise identical create body as `previewId` and `expectedPreviewHash`, then send it to `POST /api/client-onboarding` with a distinct stable key. A dedicated request identifies only a Control Plane-owned deployment. It never sends a Coolify connection, server, project, environment, service, or credential reference. The deployment must already belong to the same customer and partner and have one blocker-free approved immutable revision whose overlapping choices match the approved customer profile.

Dedicated partner onboarding is limited to `DedicatedInstance` plus `SingleTenant`. The preview receipt binds the exact profile and request hashes, deployment and revision IDs, specification and deployment-preview hashes, infrastructure connection capability snapshot hash, and target server evidence. Approval and execution revalidate that entire binding before any provider effect. A changed profile, desired state, approved revision, target, capability snapshot, or request returns `409 Conflict`; the machine caller cannot amend provider intent through onboarding.

Create returns `202 Accepted` with order, event, operation, and state-derived HAL links. Dedicated execution first creates a pending managed-instance identity, then schedules the existing typed Coolify deployment runner. Status progresses through `WaitingForProvider` and `WaitingForEventRegistration`; completion occurs only after exact Event registration, healthy status, compatible version/API postflight, and durable server/project/environment/service bindings. The completed resource exposes `managed-instance` and `event-instance-admin-entry` links. Follow `_links`; do not infer an action from local roles or state guesses.

Poll `GET /api/client-onboarding/{id}`, `/events`, and `/operation` when needed. Custom subscription and delivery-read resources are absent; delivery status and endpoint management belong to Svix.

## Webhook envelope and verification

The exact ten event types, minimal versioned JSON envelope, additive compatibility rule, and forbidden fields are defined in [`WEBHOOK_EVENTS.md`](WEBHOOK_EVENTS.md). Svix signs each delivery using the endpoint secret managed through App Portal. Verify deliveries with the current Svix verification library and the endpoint secret; do not implement or infer a Control Plane signing format.

Atomically insert the envelope `eventId` into a durable replay store before applying the business effect. If the event ID already exists, return `2xx` without repeating the effect. The same UUID and canonical bytes are reused across retries and ambiguous-acceptance reconciliation.

## Retry and dead letter

Delivery is at least once. A crash after the partner accepted a callback but before the Control Plane committed success can cause a duplicate with the same event ID. That is why recipient replay protection is mandatory.

Svix owns endpoint delivery attempts and signing. The Control Plane owns only durable publication intent and provider acceptance evidence: transient provider outage schedules bounded publication retry, ambiguous acceptance reconciles the same event identity before an identical retry, and unresolved ambiguity reaches a durable operator-visible dead letter. See [`SVIX_RECONCILIATION.md`](SVIX_RECONCILIATION.md).

Operators follow [`SVIX_WEBHOOK_OPERATIONS.md`](SVIX_WEBHOOK_OPERATIONS.md) for activation, protected-token rotation, monitoring, outage recovery, and evidence-preserving rollback.

<!-- ABOUTME: Documents the private partner-machine customer onboarding and signed callback contract. -->
<!-- ABOUTME: Gives redacted client-credentials, idempotency, polling, signature, replay, and recovery examples. -->

# Partner Automation

This API is for a partner's server-side marketing, ERP, or provisioning service. It is not a browser API. Keep the Keycloak client secret and callback signing secret in the partner application's secret manager.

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

## Callback subscription

Create one customer-scoped HTTPS callback subscription. Private, loopback, link-local, local-name, redirected, or oversized endpoints are rejected. The response returns `signingSecret` exactly once; an idempotent replay returns `signingSecret: null` and `secretReturned: false`.

```bash
curl --fail-with-body \
  --request POST "${CONTROL_PLANE_URL}/api/callback-subscriptions" \
  --header "Authorization: Bearer ${TOKEN}" \
  --header 'Content-Type: application/json' \
  --header 'Idempotency-Key: erp-callback-customer-42-v1' \
  --data '{
    "customerAccountId": "01980000-0000-7000-8000-000000000042",
    "endpoint": "https://erp.partner.example/integrations/islamu-event"
  }'
```

Persist `subscription.id`, `subscription.signingKeyId`, `subscription.signingKeyVersion`, and the one-time secret. Do not log the response body. Rotate with `POST /api/callback-subscriptions/{id}/rotate`; the new secret is also returned once. Revoke with `POST /api/callback-subscriptions/{id}/revoke`. Both writes require a new `Idempotency-Key`. Rotation and revocation are audited and invalidate the prior protected secret reference.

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
  "dedicatedDeploymentId": "01980000-0000-7000-8000-000000000072",
  "callbackSubscriptionId": "01980000-0000-7000-8000-000000000052"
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
  "callbackSubscriptionId": "01980000-0000-7000-8000-000000000052",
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

Create returns `202 Accepted` with order, event, operation, callback-delivery, and state-derived HAL links. Dedicated execution first creates a pending managed-instance identity, then schedules the existing typed Coolify deployment runner. Status progresses through `WaitingForProvider` and `WaitingForEventRegistration`; completion occurs only after exact Event registration, healthy status, compatible version/API postflight, and durable server/project/environment/service bindings. The completed resource exposes `managed-instance` and `event-instance-admin-entry` links. Follow `_links`; do not infer an action from local roles or state guesses.

Poll `GET /api/client-onboarding/{id}`, `/events`, `/operation`, and `/callback-deliveries` when needed. A dead-letter link appears on the order only after a delivery is dead-lettered.

## Callback envelope

Each attempt is one HTTPS `POST` with `Content-Type: application/json` and these headers:

```text
X-Control-Plane-Schema-Version: 1
X-Control-Plane-Key-Id: <uuidv7>
X-Control-Plane-Key-Version: <positive integer>
X-Control-Plane-Event-Id: <stable uuidv7>
X-Control-Plane-Timestamp: <Unix seconds for this attempt>
X-Control-Plane-Signature: v1=<lowercase HMAC-SHA256 hex>
```

The bounded body contains only schema/event/delivery/subscription/order/customer IDs, lifecycle state, relative Control Plane status URLs, correlation ID, and occurrence time. It contains no raw onboarding request/profile, provider or Event credentials, customer name/contact data, or signing secret.

Construct the signed bytes exactly as UTF-8:

```text
schemaVersion + "\n" +
keyId-as-lowercase-D-guid + "\n" +
keyVersion + "\n" +
eventId-as-lowercase-D-guid + "\n" +
timestamp + "\n" +
exact-request-body-bytes
```

Minimal C# verification:

```csharp
using System.Security.Cryptography;
using System.Text;

string canonical = $"{schemaVersion}\n{keyId:D}\n{keyVersion}\n{eventId:D}\n{timestamp}\n{body}";
byte[] expected = HMACSHA256.HashData(
    Encoding.UTF8.GetBytes(signingSecret),
    Encoding.UTF8.GetBytes(canonical));
byte[] supplied = Convert.FromHexString(signatureHeader[3..]); // remove "v1="
bool valid = CryptographicOperations.FixedTimeEquals(expected, supplied);
```

Before accepting the event, require the expected schema/key version, compare the signature in fixed time, reject timestamps outside the partner's bounded clock-skew window, and atomically insert `X-Control-Plane-Event-Id` into a durable replay store. If the event ID already exists, return `2xx` without repeating the business effect. Keep replay IDs for at least the integration's maximum recovery window; 24 hours is the minimum recommended retention.

## Retry and dead letter

Delivery is at least once. A crash after the partner accepted a callback but before the Control Plane committed success can cause a duplicate with the same event ID. That is why recipient replay protection is mandatory.

Any `2xx` response with at most 4 KiB of body completes delivery. HTTP `408`, `429`, `5xx`, timeout, and transport failures retry with bounded exponential delay. Redirects, other `4xx`, private-address resolution, inactive subscriptions, and oversized responses are terminal. After five attempts a transient failure becomes `DeadLettered` and remains visible through the delivery status endpoints; it is never silently deleted.

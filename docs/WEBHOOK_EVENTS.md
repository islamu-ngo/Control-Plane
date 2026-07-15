<!-- ABOUTME: Defines the bounded external onboarding webhook catalog and canonical versioned envelope. -->
<!-- ABOUTME: Records event ownership, recipients, triggers, examples, compatibility, and forbidden sensitive fields. -->

# Outbound Webhook Events

The Control Plane publishes exactly ten partner-automation onboarding events. The durable `ClientOnboardingOrderEvent` owns each event identity and occurrence time; the receiving partner account is the only recipient scope. `Created` remains internal. Backup, upgrade, and health events remain excluded until the product has both a named consumer and a real capability.

`ControlPlaneWebhookEventCatalog` is the executable source of truth. This document is its reviewable schema companion. The current direct callback engine remains in service until the atomic D.10 cutover; it and the Svix publisher must never run concurrently.

## Canonical envelope

```json
{
  "eventId": "01982222-0000-7000-8000-000000000004",
  "eventType": "client_onboarding.provisioning",
  "schemaVersion": 1,
  "occurredAt": "2026-07-15T12:03:00+00:00",
  "partnerId": "01982222-0000-7000-8000-000000000101",
  "customerId": "01982222-0000-7000-8000-000000000102",
  "correlationId": "onboarding-executionscheduled",
  "data": {
    "onboardingOrderId": "01982222-0000-7000-8000-000000000100",
    "state": "Executing",
    "statusUrl": "/api/client-onboarding/01982222-0000-7000-8000-000000000100",
    "eventsUrl": "/api/client-onboarding/01982222-0000-7000-8000-000000000100/events",
    "operationId": "01982222-0000-7000-8000-000000000103",
    "operationStatusUrl": "/api/client-onboarding/01982222-0000-7000-8000-000000000100/operation"
  }
}
```

The envelope contains only stable UUIDv7 identity, type/version, UTC occurrence, partner/customer scope, a correlation ID of at most 200 characters, and typed minimal data. `customerId` is optional for future partner-scoped events, but all ten current onboarding events are customer-scoped.

## Approved catalog

Every row is owned by `client_onboarding_order`, delivered to `partner_automation`, and uses schema version `1` with the `additive-only` compatibility policy.

| Event type | Durable trigger | Example `data` additions beyond order/state/status/events |
|---|---|---|
| `client_onboarding.accepted` | `AwaitingApproval` | `{}` |
| `client_onboarding.approved` | `Approved` | `{}` |
| `client_onboarding.provisioning` | `ExecutionScheduled` | `{"operationId":"<uuidv7>","operationStatusUrl":"/api/client-onboarding/<order-id>/operation"}` |
| `client_onboarding.retried` | `RetryScheduled` | `{"operationId":"<uuidv7>","operationStatusUrl":"/api/client-onboarding/<order-id>/operation"}` |
| `client_onboarding.waiting_for_provider` | `WaitingForProvider` | `{"operationId":"<uuidv7>","operationStatusUrl":"/api/client-onboarding/<order-id>/operation"}` |
| `client_onboarding.waiting_for_registration` | `WaitingForEventRegistration` | `{"operationId":"<uuidv7>","operationStatusUrl":"/api/client-onboarding/<order-id>/operation"}` |
| `client_onboarding.waiting_for_tenant` | `WaitingForTenantProvisioning` | `{"operationId":"<uuidv7>","operationStatusUrl":"/api/client-onboarding/<order-id>/operation"}` |
| `client_onboarding.completed` | `Completed` | `{"managedEventInstanceId":"<uuidv7>"}` or `{"managedTenantBindingId":"<uuidv7>"}` according to fulfillment mode |
| `client_onboarding.failed` | `Failed` | `{"failureCode":"<bounded-stable-code>"}` |
| `client_onboarding.cancelled` | `Cancelled` | `{}` |

`onboardingOrderId`, operation/result IDs, lifecycle state, and relative status URLs appear only inside `data`. Consumers fetch further business or diagnostic detail from the authenticated Control Plane API rather than receiving it in the event.

## Compatibility

Version 1 permits only additive optional fields whose absence preserves the documented meaning. Renaming, removing, changing the type or meaning of a field, changing an event trigger, or widening a recipient scope requires a new schema version and an explicit consumer migration. Adding a new event type requires a named consumer, catalog review, positive and negative schema tests, and a separate compatibility decision.

`eventId` is the durable business-event identity and future Svix idempotency key. At-least-once recipients must deduplicate it before applying a business effect. Transport message IDs, attempts, retries, and endpoint management are not envelope fields.

## Forbidden data

The schema excludes `deliveryId`, `subscriptionId`, `deliveryStatusUrl`, endpoint URLs, signing secrets, credentials, tokens, raw onboarding/profile requests, provider responses, customer contact data, external references, preview/preflight/profile hashes, and arbitrary PII. The typed `ControlPlaneWebhookData` contract has no extension dictionary or provider response field. Sensitive or detailed state is available only through authenticated, owner-scoped API reads.

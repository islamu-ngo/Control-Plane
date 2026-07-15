<!-- ABOUTME: Defines the operational workflow for immutable Svix webhook publication, recovery, and rollback. -->
<!-- ABOUTME: Keeps provider ownership, stable event identity, protected credentials, and cutover evidence explicit. -->

# Svix Webhook Operations

## Ownership boundary

The Control Plane owns the ten-event catalog, canonical bytes, stable UUIDv7 event identity, publication state, idempotency key, and bounded audit evidence. Svix owns endpoint URLs, endpoint signing secrets, delivery attempts, and recipient delivery. Partners manage those provider-owned values only through the 15-minute `no-store` App Portal returned by `POST /api/webhooks/portal-access`.

The Svix API token stays in purpose-isolated Data Protection ciphertext. It is never returned through OpenAPI, HAL, the portal response, logs, health output, or browser storage. There is no local endpoint or signing-secret lifecycle and no parallel delivery engine.

## Activation and rollback

Set `SVIX_ENDPOINT` to the deployment-owned HTTPS API origin and `SVIX_AUTH_TOKEN` to a distinct provider token. Production validation rejects missing, sample, reused, non-HTTPS, credential-bearing, query-bearing, or fragment-bearing values before any provider request. Local Aspire alone sets the explicit loopback HTTP development flag; production has no provider selector, local mode, or fallback.

Before activation, verify the ten-event catalog and canonical schema, run the real Svix provider test, apply the reviewed corrective migration, and require API readiness plus worker heartbeat. The publication worker must be the only outbound runtime, and generated contracts must contain the portal operation but no subscription or delivery-read operations.

Rollback is a whole-release recovery. Restore the matching PostgreSQL and protected credential/Data Protection backup only when the prior binaries understand that schema. Never restore the deleted custom sender, reintroduce callback tables, replay audit-only Delivered evidence, or run legacy and Svix delivery concurrently.

## API token rotation

Rotate the Svix API token in the provider first, update the deployment secret input, and replace the protected credential through the approved deployment procedure. Restart the API so the sole adapter loads the new protected value, verify portal creation and the real-provider publish/reconcile probe, then revoke the old token. Rotate the token separately from partner endpoint signing secrets; partners rotate endpoint secrets inside Svix App Portal.

Do not place either secret in PostgreSQL, Compose output, command history, support artifacts, or health diagnostics. Back up the credential ciphertext and Data Protection key directory as one recovery set.

## Outage and recovery

Svix unavailability never rolls back the business transaction. Publication stays durable as Pending, RetryScheduled, or Ambiguous. Claims use an expiring one-minute lease; retries preserve the same event UUID, exact canonical bytes, and idempotency key.

For ambiguous acceptance, follow [`SVIX_RECONCILIATION.md`](SVIX_RECONCILIATION.md): look up the same event identity before any identical retry. Unresolved ambiguity is dead-lettered after 12 hours. Provider recovery requires no API process restart; the same adapter/client resumes after the endpoint is healthy. Never create a replacement identity or serve a cached success.

## Monitoring and evidence

Monitor API readiness, publication worker heartbeat, oldest due publication age, RetryScheduled/Ambiguous/DeadLettered counts, and bounded provider outcome totals. Alert on stale worker heartbeat, growing due backlog, any dead letter, repeated permanent failures, or provider unavailability beyond the publication SLO.

Use publication/event ID, event type, status, attempt count, correlation ID, and opaque provider application/message references for investigation. Do not record canonical payload bodies, endpoint URLs, endpoint secrets, API tokens, provider response bodies, or detailed provider attempts.

## Evidence-preserving cutover

Migration `20260715043207_CutOverToSvixPublications` preserves one bounded audit record per legacy delivery. Pending and retryable legacy work is transformed into the approved canonical envelope under the same event UUID; Processing ambiguity is terminally dead-lettered without automatic resend; Delivered rows remain audit-only evidence. Endpoint URLs, HMAC secrets, and detailed legacy attempts are deliberately not migrated.

Validate migration evidence with PostgreSQL SHA-256/length constraints and confirm the legacy tables, order binding, outbox pointers, routes, generated models, worker, sender, and policies are absent. Never repair cutover evidence with direct SQL.

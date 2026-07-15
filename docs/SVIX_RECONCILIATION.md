<!-- ABOUTME: Defines the source-backed workflow for reconciling ambiguous Svix message acceptance. -->
<!-- ABOUTME: Bounds lookup and identical retries to one event identity and a twelve-hour deadline. -->

# Svix Ambiguous-Acceptance Reconciliation

## Evidence Boundary

- Svix documents `Idempotency-Key` as the safe retry mechanism when a create response is lost; the first result is retained for subsequent requests using that key: <https://docs.svix.com/idempotency>.
- The official C# client documents `Message.GetAsync(appId, msgId)` as retrieving by message ID or `eventId`: <https://github.com/svix/svix-webhooks/blob/6955c1c4c9e1b0cf268dede91efe3b24a71fb934/csharp/Svix/Message.cs>.
- The same generated client documents `eventId` uniqueness enforcement as limited to one day. It is useful for lookup and correlation, but lookup is not promised forever.
- Payload retention controls payload availability, not the Control Plane's durable publication authority: <https://docs.svix.com/retention>.

The provider evidence supports safe same-key retries and application-scoped lookup. The 12 hours limit is a Control Plane safety decision inside the documented one-day uniqueness window, not a Svix availability promise.

## Reconciliation Workflow

The publication UUID is the Svix `eventId` and the `Idempotency-Key`. The opaque partner application reference, event type, exact canonical bytes, retention, event ID, and key form one immutable publish request.

After an unavailable or lost create response:

1. Persist `Ambiguous` once with the first ambiguity time and `reconcileUntil = ambiguousAt + 12 hours`.
2. Call `ReconcileAsync` for the same opaque application reference and `eventId`.
3. When found, mark the publication Published with the returned opaque message reference.
4. When absent before the deadline, submit the identical request with the identical `Idempotency-Key`; the event identity and canonical bytes never change.
5. When lookup is unavailable, retry lookup only. Do not publish while provider acceptance is unknown.
6. On permanent failure, or when an absent/unavailable result reaches the deadline, dead-letter the publication for operator action.

Automated reconciliation stops at 12 hours. Operators inspect the durable event identity, payload fingerprint, correlation, and bounded failure evidence; endpoint secrets, API credentials, payload copies, and provider response bodies are not incident evidence.

## Prohibited Recovery

- Do not create another UUID or idempotency key.
- Do not rebuild bytes from mutable current state.
- Do not retry publish before an absent lookup result.
- Do not extend the deadline automatically.
- Do not treat provider unavailability as absence.
- Do not add a local sender or alternate webhook provider.

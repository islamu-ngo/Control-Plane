<!-- ABOUTME: Defines provider-specific mandatory credential rotation, verification, rollback, and revocation order. -->
<!-- ABOUTME: Prevents plaintext persistence, indefinite overlap, and provider-dual-mode recovery. -->

# Mandatory Credential Rotation

Rotation is a release operation, not a provider-selection mode. Keep the previous deployment value available only until the replacement is verified, then destroy or revoke the old credential. Never write a secret to logs, command history, repository files, database columns, or support evidence. A failed step must end in the known recoverable state named below.

## PostgreSQL

Use the database provider's password or successor-role procedure. Validate the replacement against a non-production session, update `CONTROL_PLANE_POSTGRES_PASSWORD`, then run MigrationService before API and Blazor. Verify migrations, partner bootstrap, and database readiness before revocation. If the provider supports two roles, keep overlap only through that verification window and then drop the old role. If it supports one password, use a maintenance window and restore the previous provider password plus deployment value on failure. The known recoverable state is one documented working role/password pair and stopped dependants.

## Keycloak administrator

Create or rotate the administrator client credential in Keycloak, update `KEYCLOAK_ADMIN_CLIENT_SECRET`, and run the convergent provisioner. Verify realm/client reconciliation before revoking the old administrator credential. On failure, restore the previous provider credential and deployment value and rerun the same provisioner. Do not import/delete the realm or create a second authority.

## Keycloak browser client

Update `KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET` and run the convergent provisioner, which replaces only the owned confidential-client secret and clears its temporary JSON file. Roll API/BFF configuration forward, verify Authorization Code + PKCE login, refresh, and logout, then revoke any provider-supported transitional credential. If Keycloak exposes only one active client secret, rollback means reapplying the previous secret through the same provisioner before reopening traffic. The known recoverable state is a stopped BFF plus one matching provider/deployment secret.

## Keycloak partner automation client

Use `KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET` with the same provider-first convergent procedure. Verify a client-credentials token has the fixed audience, authorized party, partner claim, and scopes before revocation. Never reuse the browser secret or retain indefinite overlap. Roll back by reapplying the previous provider/deployment value through the same provisioner.

## Svix API token

Mint the replacement token from the existing Svix authority, update `SVIX_AUTH_TOKEN`, and restart the one-shot MigrationService/API release. Startup validates the value before network use and atomically reconciles the Data Protection ciphertext; an invalid value leaves the prior ciphertext untouched. Verify Svix application convergence, exact publication readiness, and one provider lookup before revocation. Rollback restores the previous deployment value and restarts; the protected store atomically restores that value. Bound overlap by the old token's expiry or immediate provider revocation after verification.

## Coolify connector token

Use the Owner-only rotate operation. The handler stores a protected candidate, validates the real endpoint/team/capabilities through that candidate, transactionally replaces the reference, and only then revokes the old encrypted file. A failed validation destroys the candidate and leaves the active connection/reference unchanged. If old-file deletion fails, the bounded warning identifies cleanup work without exposing either value; remove that orphan after confirming the active reference.

## First-owner deployment secret

The first-owner deployment secret is not a login credential. Rotate it only while initialization is open through the authenticated bootstrap rotation operation. Verify the new proof flow before destroying the previous deployment value. Once initialization is permanently closed, the ceremony secret has no runtime authority and must be removed from operator-accessible secret stores rather than rotated or re-enabled.

## Cerbos

Cerbos has no application credential in this trust model. Rotate policy authority by activating a compiled, version-pinned bundle through the documented whole-release process; do not invent a token, local decision fallback, or mutable Admin API. Data Protection keys and provider TLS credentials remain deployment-platform backup/restore concerns and follow their provider procedures.

## Completion evidence

For every rotation, record only provider, credential class, start/end time, release/correlation identifier, verification outcome, revocation outcome, and operator identity. Never record values or hashes of values. Rotation completes only after verify before revocation, old credential destruction, health/readiness confirmation, and removal of temporary files. If verification fails, stop dependants and execute the provider-specific rollback until the documented known recoverable state is restored.

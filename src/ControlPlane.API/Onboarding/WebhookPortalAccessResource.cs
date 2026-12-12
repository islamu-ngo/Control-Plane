// ABOUTME: Defines the secret-safe short-lived Svix App Portal access response.
// ABOUTME: Exposes only the portal URL and expiry while excluding provider credentials.

namespace ControlPlane.API.Onboarding;

public sealed record WebhookPortalAccessResource(Uri Url, DateTimeOffset ExpiresAt);

// ABOUTME: Defines the callback used to consume secret material without returning plaintext credentials.
// ABOUTME: Keeps credential access operation-scoped and cancellation-aware.

namespace ControlPlane.Application.Security;

public delegate Task<TResult> UseCredentialAsync<TResult>(
    ReadOnlyMemory<char> credential,
    CancellationToken cancellationToken);

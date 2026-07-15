// ABOUTME: Defines challenge-scoped access and revocation for registration bootstrap secrets.
// ABOUTME: Keeps recoverable registration secrets behind operation-scoped callbacks.

namespace Event.ControlPlane.Application.Security;

public interface IRegistrationBootstrapSecretStore
{
    Task<TResult> UseOrCreateAsync<TResult>(
        Guid challengeId,
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken);

    Task<TResult> UseAsync<TResult>(
        Guid challengeId,
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken);

    Task RevokeAsync(Guid challengeId, CancellationToken cancellationToken);
}

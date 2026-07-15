// ABOUTME: Defines storage and operation-scoped access for connector credentials.
// ABOUTME: Keeps connector secret material behind opaque references and callbacks.

namespace Event.ControlPlane.Application.Security;

public interface IConnectorCredentialStore
{
    Task<ConnectorCredentialReference> StoreAsync(
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken);

    Task<TResult> UseAsync<TResult>(
        ConnectorCredentialReference reference,
        UseCredentialAsync<TResult> useCredential,
        CancellationToken cancellationToken);

    Task<ConnectorCredentialReference> RotateAsync(
        ConnectorCredentialReference reference,
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken);

    Task RevokeAsync(ConnectorCredentialReference reference, CancellationToken cancellationToken);
}

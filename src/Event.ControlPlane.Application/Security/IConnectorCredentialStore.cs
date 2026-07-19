// ABOUTME: Defines storage and operation-scoped access for connector credentials.
// ABOUTME: Keeps connector secret material behind opaque references and callbacks.

namespace Event.ControlPlane.Application.Security;

public interface IConnectorCredentialStore
{
    ConnectorCredentialReference ReserveReference() =>
        throw new NotSupportedException("This credential store cannot pre-reserve references.");

    Task StoreAsync(
        ConnectorCredentialReference reference,
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("This credential store cannot materialize reserved references.");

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

// ABOUTME: Defines storage and operation-scoped access for machine credentials.
// ABOUTME: Keeps machine secret material behind opaque references and callbacks.

namespace Event.ControlPlane.Application.Security;

public interface IMachineCredentialStore
{
    MachineCredentialReference ReserveReference() =>
        throw new NotSupportedException("This credential store cannot pre-reserve references.");

    Task StoreAsync(
        MachineCredentialReference reference,
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("This credential store cannot materialize reserved references.");

    Task<MachineCredentialReference> StoreAsync(
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken);

    Task<TResult> UseAsync<TResult>(
        MachineCredentialReference reference,
        UseCredentialAsync<TResult> useCredential,
        CancellationToken cancellationToken);

    Task<MachineCredentialReference> RotateAsync(
        MachineCredentialReference reference,
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken);

    Task RevokeAsync(MachineCredentialReference reference, CancellationToken cancellationToken);
}

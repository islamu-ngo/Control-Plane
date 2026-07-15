// ABOUTME: Defines operation-scoped access and rotation for the deployment bootstrap secret.
// ABOUTME: Keeps recoverable bootstrap secret material behind an Application port.

namespace Event.ControlPlane.Application.Security;

public interface IDeploymentBootstrapSecretStore
{
    Task<TResult> UseAsync<TResult>(
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken);

    Task RotateAsync(
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken);
}

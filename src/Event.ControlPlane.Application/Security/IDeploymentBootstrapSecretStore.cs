// ABOUTME: Defines operation-scoped access and rotation for the deployment bootstrap secret.
// ABOUTME: Keeps recoverable bootstrap secret material behind an Application port.

namespace Event.ControlPlane.Application.Security;

public interface IDeploymentBootstrapSecretStore
{
    DeploymentBootstrapCredentialReference ReserveReference() =>
        new(Event.ControlPlane.Domain.Accounts.ControlPlaneInitialization
            .InitialDeploymentSecretCredentialReference);

    Task<TResult> UseAsync<TResult>(
        DeploymentBootstrapCredentialReference reference,
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken) =>
        UseAsync(useSecret, cancellationToken);

    Task<TResult> UseAsync<TResult>(
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken);

    Task StoreAsync(
        DeploymentBootstrapCredentialReference reference,
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken) =>
        RotateAsync(replacement, cancellationToken);

    Task RotateAsync(
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken);

    Task RevokeAsync(
        DeploymentBootstrapCredentialReference reference,
        CancellationToken cancellationToken) => Task.CompletedTask;
}

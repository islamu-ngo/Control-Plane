// ABOUTME: Defines the Application port for resolving referenced deployment secrets.
// ABOUTME: Returns command results without exposing secret-provider implementation details.

using ControlPlane.Application.Common;

namespace ControlPlane.Application.Infrastructure;

public interface IDeploymentSecretResolver
{
    Task<CommandResult<IReadOnlyDictionary<string, string>>> ResolveAsync(
        string reference,
        CancellationToken cancellationToken);
}

// ABOUTME: Defines the Application port for resolving referenced deployment secrets.
// ABOUTME: Returns command results without exposing secret-provider implementation details.

using Event.ControlPlane.Application.Common;

namespace Event.ControlPlane.Application.Infrastructure;

public interface IDeploymentSecretResolver
{
    Task<CommandResult<IReadOnlyDictionary<string, string>>> ResolveAsync(
        string reference,
        CancellationToken cancellationToken);
}

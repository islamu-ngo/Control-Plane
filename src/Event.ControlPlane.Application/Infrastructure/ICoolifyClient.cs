// ABOUTME: Defines explicit Coolify capabilities required by Control Plane use cases.
// ABOUTME: Keeps provider DTOs, credentials, and arbitrary API access outside Application.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Security;

namespace Event.ControlPlane.Application.Infrastructure;

public interface ICoolifyClient
{
    Task<CommandResult<CoolifyConnectionCapabilities>> ValidateConnectionAsync(
        Uri endpoint,
        string teamReference,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<IReadOnlyList<CoolifyProjectSummary>>> ListProjectsAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<IReadOnlyList<CoolifyEnvironmentSummary>>> ListEnvironmentsAsync(
        Uri endpoint,
        string projectUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<IReadOnlyList<CoolifyServiceSummary>>> ListServicesAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<IReadOnlyList<CoolifyRunningDeploymentSummary>>> ListRunningDeploymentsAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<IReadOnlyList<CoolifyServerSummary>>> ListServersAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<CoolifyResourceReference>> CreateProjectAsync(
        Uri endpoint,
        string name,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<CoolifyResourceReference>> CreateEnvironmentAsync(
        Uri endpoint,
        string projectUuid,
        string name,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<CoolifyResourceReference>> CreateServiceAsync(
        Uri endpoint,
        CoolifyServiceDefinition definition,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<CoolifyResourceReference>> UpdateServiceAsync(
        Uri endpoint,
        string serviceUuid,
        CoolifyServiceDefinition definition,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<bool>> UpdateServiceEnvironmentAsync(
        Uri endpoint,
        string serviceUuid,
        IReadOnlyList<CoolifyServiceEnvironmentVariable> variables,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<bool>> StartServiceAsync(
        Uri endpoint,
        string serviceUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<bool>> RedeployServiceAsync(
        Uri endpoint,
        string serviceUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<bool>> RestartServiceAsync(
        Uri endpoint,
        string serviceUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<CoolifyServiceStateObservation>> ObserveServiceStateAsync(
        Uri endpoint,
        string serviceUuid,
        CoolifyServiceDefinition definition,
        IReadOnlyList<CoolifyServiceEnvironmentVariable> variables,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);
}

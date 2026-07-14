// ABOUTME: Implements bounded allowlisted Coolify discovery through the generated read-only client.
// ABOUTME: Normalizes transport/provider failures and returns only mapped Application summary records.

using System.Net;
using System.Text.Json;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Infrastructure.Coolify.Generated;
using CoolifyEnvironment = Event.ControlPlane.Infrastructure.Coolify.Generated.Environment;

namespace Event.ControlPlane.Infrastructure.Coolify;

internal sealed partial class CoolifyClient
{
    public Task<CommandResult<IReadOnlyList<CoolifyProjectSummary>>> ListProjectsAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken) =>
        DiscoverAsync<Project, CoolifyProjectSummary>(
            endpoint,
            credentialReference,
            static (client, token) => client.ListProjectsAsync(token),
            CoolifyDiscoveryMapper.TryMapProject,
            cancellationToken);

    public Task<CommandResult<IReadOnlyList<CoolifyEnvironmentSummary>>> ListEnvironmentsAsync(
        Uri endpoint,
        string projectUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        var normalizedProjectUuid = projectUuid?.Trim();
        if (string.IsNullOrEmpty(normalizedProjectUuid) || normalizedProjectUuid.Length > 200)
        {
            return Task.FromResult(CommandResult<IReadOnlyList<CoolifyEnvironmentSummary>>.Failed(
                Error(
                    "coolify_project_reference_invalid",
                    ApplicationErrorCategory.Validation,
                    "The Coolify project reference is invalid.")));
        }

        return DiscoverAsync<CoolifyEnvironment, CoolifyEnvironmentSummary>(
            endpoint,
            credentialReference,
            (client, token) => client.GetEnvironmentsAsync(normalizedProjectUuid, token),
            (CoolifyEnvironment? source, out CoolifyEnvironmentSummary result) =>
                CoolifyDiscoveryMapper.TryMapEnvironment(source, normalizedProjectUuid, out result),
            cancellationToken);
    }

    public Task<CommandResult<IReadOnlyList<CoolifyServiceSummary>>> ListServicesAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken) =>
        DiscoverAsync<Service, CoolifyServiceSummary>(
            endpoint,
            credentialReference,
            static (client, token) => client.ListServicesAsync(token),
            CoolifyDiscoveryMapper.TryMapService,
            cancellationToken);

    public Task<CommandResult<IReadOnlyList<CoolifyRunningDeploymentSummary>>> ListRunningDeploymentsAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken) =>
        DiscoverAsync<ApplicationDeploymentQueue, CoolifyRunningDeploymentSummary>(
            endpoint,
            credentialReference,
            static (client, token) => client.ListDeploymentsAsync(token),
            CoolifyDiscoveryMapper.TryMapRunningDeployment,
            cancellationToken);

    public Task<CommandResult<IReadOnlyList<CoolifyServerSummary>>> ListServersAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken) =>
        DiscoverAsync<Server, CoolifyServerSummary>(
            endpoint,
            credentialReference,
            static (client, token) => client.ListServersAsync(token),
            CoolifyDiscoveryMapper.TryMapServer,
            cancellationToken);

    private async Task<CommandResult<IReadOnlyList<TResult>>> DiscoverAsync<TProvider, TResult>(
        Uri endpointValue,
        ConnectorCredentialReference credentialReference,
        Func<CoolifyApiClient, CancellationToken, Task<ICollection<TProvider>>> fetch,
        TryMap<TProvider, TResult> tryMap,
        CancellationToken cancellationToken)
        where TProvider : class
    {
        ArgumentNullException.ThrowIfNull(endpointValue);
        var settings = _options.Value;
        if (!CoolifyEndpoint.TryCreate(
                endpointValue,
                settings.AllowInsecureLocalHttp,
                out var endpoint))
        {
            return CommandResult<IReadOnlyList<TResult>>.Failed(Error(
                "coolify_endpoint_invalid",
                ApplicationErrorCategory.Validation,
                "The Coolify endpoint is not an approved origin."));
        }

        try
        {
            using var httpClient = _httpClientFactory.CreateClient(HttpClientName);
            httpClient.BaseAddress = endpoint!.ApiBaseAddress;
            var client = new CoolifyApiClient(httpClient)
            {
                RequestContext = new CoolifyRequestContext(credentialReference, endpoint.Origin)
            };
            var providerValues = await ExecuteReadAsync(
                token => fetch(client, token),
                settings,
                cancellationToken);
            if (providerValues.Count > settings.MaximumDiscoveryItems)
            {
                return CommandResult<IReadOnlyList<TResult>>.Failed(Error(
                    "coolify_discovery_limit_exceeded",
                    ApplicationErrorCategory.Dependency,
                    "Coolify returned too many discovery items."));
            }

            var results = new List<TResult>(providerValues.Count);
            foreach (var providerValue in providerValues)
            {
                if (!tryMap(providerValue, out var result))
                {
                    return CommandResult<IReadOnlyList<TResult>>.Failed(InvalidResponseError());
                }

                results.Add(result);
            }

            return CommandResult<IReadOnlyList<TResult>>.Succeeded(results);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Failed<TResult>(
                "coolify_timeout",
                "The Coolify request timed out.");
        }
        catch (CoolifyApiException exception)
        {
            return CommandResult<IReadOnlyList<TResult>>.Failed(
                ProviderError(exception.StatusCode));
        }
        catch (CoolifyResponseTooLargeException)
        {
            return CommandResult<IReadOnlyList<TResult>>.Failed(InvalidResponseError());
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return CommandResult<IReadOnlyList<TResult>>.Failed(InvalidResponseError());
        }
        catch (CoolifyCredentialUnavailableException)
        {
            return CommandResult<IReadOnlyList<TResult>>.Failed(Error(
                "coolify_credential_unavailable",
                ApplicationErrorCategory.Authentication,
                "The Coolify credential is unavailable or invalid."));
        }
        catch (HttpRequestException)
        {
            return Failed<TResult>(
                "coolify_unreachable",
                "The Coolify service could not be reached.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Failed<TResult>(
                "coolify_unreachable",
                "The Coolify response could not be read.");
        }
        catch (InvalidOperationException)
        {
            return CommandResult<IReadOnlyList<TResult>>.Failed(Error(
                "coolify_request_blocked",
                ApplicationErrorCategory.Unexpected,
                "The Coolify request was blocked by transport policy."));
        }
    }

    private static CommandResult<IReadOnlyList<TResult>> Failed<TResult>(
        string code,
        string message) =>
        CommandResult<IReadOnlyList<TResult>>.Failed(Error(
            code,
            ApplicationErrorCategory.Dependency,
            message));

    private delegate bool TryMap<in TProvider, TResult>(TProvider? source, out TResult result);
}

// ABOUTME: Compares owned Coolify service identity, placement, Compose, and exact environment evidence.
// ABOUTME: Keeps secret comparison inside Infrastructure and returns only a hash plus closed drift codes.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Infrastructure.Coolify.Generated;

namespace Event.ControlPlane.Infrastructure.Coolify;

internal sealed partial class CoolifyClient
{
    public async Task<CommandResult<CoolifyServiceStateObservation>> ObserveServiceStateAsync(
        Uri endpointValue,
        string serviceUuid,
        CoolifyServiceDefinition definition,
        IReadOnlyList<CoolifyServiceEnvironmentVariable> variables,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpointValue);
        var normalizedServiceUuid = Required(serviceUuid, 200, nameof(serviceUuid));
        ValidateDefinition(definition);
        ArgumentNullException.ThrowIfNull(variables);
        if (!HasValidExpectedEnvironment(variables))
        {
            return ObservationFailed(
                "coolify_expected_environment_invalid",
                ApplicationErrorCategory.Validation,
                "The expected service environment is not an exact bounded key set.");
        }

        var settings = _options.Value;
        if (!CoolifyEndpoint.TryCreate(
                endpointValue,
                settings.AllowInsecureLocalHttp,
                out var endpoint))
        {
            return ObservationFailed(
                "coolify_endpoint_invalid",
                ApplicationErrorCategory.Validation,
                "The Coolify endpoint is not an approved origin.");
        }

        try
        {
            using var httpClient = _httpClientFactory.CreateClient(HttpClientName);
            httpClient.BaseAddress = endpoint!.ApiBaseAddress;
            var client = new CoolifyApiClient(httpClient)
            {
                RequestContext = new CoolifyRequestContext(credentialReference, endpoint.Origin)
            };
            var service = await ExecuteReadAsync(
                token => client.GetServiceByUuidAsync(normalizedServiceUuid, token),
                settings,
                cancellationToken);
            var environment = await ExecuteReadAsync(
                token => client.ListEnvsByServiceUuidAsync(normalizedServiceUuid, token),
                settings,
                cancellationToken);
            var projects = await ExecuteReadAsync(
                token => client.ListProjectsAsync(token),
                settings,
                cancellationToken);
            var environments = await ExecuteReadAsync(
                token => client.GetEnvironmentsAsync(definition.ProjectUuid, token),
                settings,
                cancellationToken);
            var servers = await ExecuteReadAsync(
                token => client.ListServersAsync(token),
                settings,
                cancellationToken);
            if (environment.Count > settings.MaximumDiscoveryItems
                || projects.Count > settings.MaximumDiscoveryItems
                || environments.Count > settings.MaximumDiscoveryItems
                || servers.Count > settings.MaximumDiscoveryItems)
            {
                return ObservationFailed(
                    "coolify_discovery_limit_exceeded",
                    ApplicationErrorCategory.Dependency,
                    "Coolify returned too many observation items.");
            }

            var projectMatches = projects
                .Where(project => string.Equals(
                    project.Uuid,
                    definition.ProjectUuid,
                    StringComparison.Ordinal))
                .ToArray();
            var environmentMatches = environments
                .Where(item => string.Equals(
                    item.Uuid,
                    definition.EnvironmentUuid,
                    StringComparison.Ordinal))
                .ToArray();
            var serverMatches = servers
                .Where(server => string.Equals(
                    server.Uuid,
                    definition.ServerUuid,
                    StringComparison.Ordinal))
                .ToArray();
            var driftCodes = new SortedSet<ProviderReconciliationDriftCode>();
            AddDrift(
                driftCodes,
                ProviderReconciliationDriftCode.ProjectIdentity,
                projectMatches.Length != 1 || projectMatches[0].Id <= 0);
            AddDrift(
                driftCodes,
                ProviderReconciliationDriftCode.EnvironmentIdentity,
                environmentMatches.Length != 1 || environmentMatches[0].Id <= 0);
            AddDrift(
                driftCodes,
                ProviderReconciliationDriftCode.ServerIdentity,
                serverMatches.Length != 1 || serverMatches[0].Id <= 0);
            AddDrift(
                driftCodes,
                ProviderReconciliationDriftCode.ServiceIdentity,
                !string.Equals(service.Uuid, normalizedServiceUuid, StringComparison.Ordinal));
            AddDrift(
                driftCodes,
                ProviderReconciliationDriftCode.ServiceName,
                !string.Equals(service.Name, definition.Name, StringComparison.Ordinal));
            AddDrift(
                driftCodes,
                ProviderReconciliationDriftCode.ServicePlacement,
                environmentMatches.Length == 1
                    && service.Environment_id != environmentMatches[0].Id
                    || serverMatches.Length == 1
                    && service.Server_id != serverMatches[0].Id);
            AddDrift(
                driftCodes,
                ProviderReconciliationDriftCode.ServiceCompose,
                !string.Equals(
                    NormalizeCompose(service.Docker_compose_raw),
                    NormalizeCompose(definition.DockerCompose),
                    StringComparison.Ordinal));
            AddComparison(
                driftCodes,
                EnvironmentComparison(environment, variables),
                ProviderReconciliationDriftCode.ServiceEnvironment,
                ProviderReconciliationDriftCode.ServiceEnvironmentIndeterminate);
            driftCodes.Add(ProviderReconciliationDriftCode.ServiceDomainsIndeterminate);
            var normalizedDriftCodes = driftCodes.ToArray();
            return CommandResult<CoolifyServiceStateObservation>.Succeeded(new(
                ComputeObservationHash(
                    normalizedServiceUuid,
                    service.Config_hash,
                    service.Environment_id,
                    service.Server_id,
                    normalizedDriftCodes),
                normalizedDriftCodes));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return ObservationFailed(
                "coolify_timeout",
                ApplicationErrorCategory.Dependency,
                "The Coolify observation timed out.");
        }
        catch (CoolifyApiException exception)
        {
            return CommandResult<CoolifyServiceStateObservation>.Failed(
                ProviderError(exception.StatusCode));
        }
        catch (CoolifyResponseTooLargeException)
        {
            return CommandResult<CoolifyServiceStateObservation>.Failed(InvalidResponseError());
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return CommandResult<CoolifyServiceStateObservation>.Failed(InvalidResponseError());
        }
        catch (CoolifyCredentialUnavailableException)
        {
            return ObservationFailed(
                "coolify_credential_unavailable",
                ApplicationErrorCategory.Authentication,
                "The Coolify credential is unavailable or invalid.");
        }
        catch (HttpRequestException)
        {
            return ObservationFailed(
                "coolify_unreachable",
                ApplicationErrorCategory.Dependency,
                "The Coolify service could not be reached.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ObservationFailed(
                "coolify_unreachable",
                ApplicationErrorCategory.Dependency,
                "The Coolify response could not be read.");
        }
    }

    private static bool HasValidExpectedEnvironment(
        IReadOnlyList<CoolifyServiceEnvironmentVariable> expected)
    {
        if (expected.Count is < 1 or > 100)
        {
            return false;
        }

        var keys = new HashSet<string>(StringComparer.Ordinal);
        return expected.All(variable =>
            !string.IsNullOrWhiteSpace(variable.Key)
            && variable.Key.Length <= 200
            && string.Equals(variable.Key, variable.Key.Trim(), StringComparison.Ordinal)
            && variable.Value is not null
            && variable.Value.Length <= 65_536
            && keys.Add(variable.Key));
    }

    private static EvidenceComparison EnvironmentComparison(
        IEnumerable<EnvironmentVariable> observed,
        IEnumerable<CoolifyServiceEnvironmentVariable> expected)
    {
        var observedItems = observed.ToArray();
        if (observedItems.Any(value =>
                string.IsNullOrWhiteSpace(value.Key)
                || !string.Equals(value.Key, value.Key.Trim(), StringComparison.Ordinal)))
        {
            return EvidenceComparison.Indeterminate;
        }

        var observedValues = observedItems
            .GroupBy(value => value.Key!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        if (observedValues.Any(pair => pair.Value.Length != 1))
        {
            return EvidenceComparison.Indeterminate;
        }

        var expectedValues = expected.ToDictionary(value => value.Key, StringComparer.Ordinal);
        if (observedValues.Count != expectedValues.Count
            || observedValues.Keys.Any(key => !expectedValues.ContainsKey(key)))
        {
            return EvidenceComparison.Drifted;
        }

        foreach (var variable in expectedValues.Values)
        {
            if (!observedValues.TryGetValue(variable.Key, out var matches))
            {
                return EvidenceComparison.Drifted;
            }

            var match = matches[0];
            var observedValue = match.Real_value ?? match.Value;
            if (observedValue is null
                || match.Is_preview is null
                || match.Is_literal is null
                || match.Is_multiline is null
                || match.Is_shown_once is null)
            {
                return EvidenceComparison.Indeterminate;
            }

            if (!SecretSafeEquals(observedValue, variable.Value)
                || match.Is_preview.Value
                || !match.Is_literal.Value
                || match.Is_multiline.Value != variable.Value.Contains('\n', StringComparison.Ordinal)
                || match.Is_shown_once.Value != variable.IsSecret)
            {
                return EvidenceComparison.Drifted;
            }
        }

        return EvidenceComparison.Matched;
    }

    private static void AddComparison(
        ISet<ProviderReconciliationDriftCode> driftCodes,
        EvidenceComparison comparison,
        ProviderReconciliationDriftCode driftCode,
        ProviderReconciliationDriftCode indeterminateCode)
    {
        if (comparison == EvidenceComparison.Drifted)
        {
            driftCodes.Add(driftCode);
        }
        else if (comparison == EvidenceComparison.Indeterminate)
        {
            driftCodes.Add(indeterminateCode);
        }
    }

    private static string NormalizeCompose(string? value) =>
        (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();

    private static bool SecretSafeEquals(string left, string right)
    {
        var leftHash = SHA256.HashData(Encoding.UTF8.GetBytes(left));
        var rightHash = SHA256.HashData(Encoding.UTF8.GetBytes(right));
        return CryptographicOperations.FixedTimeEquals(leftHash, rightHash);
    }

    private static void AddDrift(
        ISet<ProviderReconciliationDriftCode> driftCodes,
        ProviderReconciliationDriftCode code,
        bool drifted)
    {
        if (drifted)
        {
            driftCodes.Add(code);
        }
    }

    private static string ComputeObservationHash(
        string serviceUuid,
        string? providerConfigurationHash,
        int? environmentId,
        int? serverId,
        IEnumerable<ProviderReconciliationDriftCode> driftCodes)
    {
        var canonical = string.Join(
            '\n',
            serviceUuid,
            providerConfigurationHash ?? string.Empty,
            environmentId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            serverId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            string.Join('\n', driftCodes));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))
            .ToLowerInvariant();
    }

    private static CommandResult<CoolifyServiceStateObservation> ObservationFailed(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<CoolifyServiceStateObservation>.Failed(Error(code, category, message));

    private enum EvidenceComparison
    {
        Matched,
        Drifted,
        Indeterminate
    }
}

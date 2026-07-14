// ABOUTME: Applies the allowlisted Coolify project, environment, and owned Compose service mutations.
// ABOUTME: Avoids blind write retries and maps provider results without exposing bodies or secret values.

using System.Net;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Infrastructure.Coolify.Generated;

namespace Event.ControlPlane.Infrastructure.Coolify;

internal sealed partial class CoolifyClient
{
    public Task<CommandResult<CoolifyResourceReference>> CreateProjectAsync(
        Uri endpoint,
        string name,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        var normalizedName = Required(name, 255, nameof(name));
        return MutateAsync(
            endpoint,
            credentialReference,
            (client, token) => client.CreateProjectAsync(
                new Body33 { Name = normalizedName },
                token),
            response => Reference(response.Uuid),
            cancellationToken);
    }

    public Task<CommandResult<CoolifyResourceReference>> CreateEnvironmentAsync(
        Uri endpoint,
        string projectUuid,
        string name,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        var normalizedProjectUuid = Required(projectUuid, 200, nameof(projectUuid));
        var normalizedName = Required(name, 255, nameof(name));
        return MutateAsync(
            endpoint,
            credentialReference,
            (client, token) => client.CreateEnvironmentAsync(
                normalizedProjectUuid,
                new Body35 { Name = normalizedName },
                token),
            response => Reference(response.Uuid),
            cancellationToken);
    }

    public Task<CommandResult<CoolifyResourceReference>> CreateServiceAsync(
        Uri endpoint,
        CoolifyServiceDefinition definition,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        ValidateDefinition(definition);
        return MutateAsync(
            endpoint,
            credentialReference,
            (client, token) => client.CreateServiceAsync(
                new Body44
                {
                    Project_uuid = definition.ProjectUuid,
                    Environment_uuid = definition.EnvironmentUuid,
                    Server_uuid = definition.ServerUuid,
                    Name = definition.Name,
                    Description = definition.Description,
                    Docker_compose_raw = Convert.ToBase64String(Encoding.UTF8.GetBytes(definition.DockerCompose)),
                    Urls = definition.Domains.Select(domain => new Urls
                    {
                        Name = domain.ServiceName,
                        Url = domain.Url
                    }).ToArray(),
                    Instant_deploy = false,
                    Force_domain_override = false,
                    Is_container_label_escape_enabled = true
                },
                token),
            response => Reference(response.Uuid),
            cancellationToken);
    }

    public Task<CommandResult<CoolifyResourceReference>> UpdateServiceAsync(
        Uri endpoint,
        string serviceUuid,
        CoolifyServiceDefinition definition,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        var normalizedServiceUuid = Required(serviceUuid, 200, nameof(serviceUuid));
        ValidateDefinition(definition);
        return MutateAsync(
            endpoint,
            credentialReference,
            (client, token) => client.UpdateServiceByUuidAsync(
                normalizedServiceUuid,
                new Body45
                {
                    Project_uuid = definition.ProjectUuid,
                    Environment_uuid = definition.EnvironmentUuid,
                    Server_uuid = definition.ServerUuid,
                    Name = definition.Name,
                    Description = definition.Description,
                    Docker_compose_raw = Convert.ToBase64String(Encoding.UTF8.GetBytes(definition.DockerCompose)),
                    Urls = definition.Domains.Select(domain => new Urls2
                    {
                        Name = domain.ServiceName,
                        Url = domain.Url
                    }).ToArray(),
                    Instant_deploy = false,
                    Connect_to_docker_network = false,
                    Force_domain_override = false,
                    Is_container_label_escape_enabled = true
                },
                token),
            response => Reference(response.Uuid),
            cancellationToken);
    }

    public Task<CommandResult<bool>> UpdateServiceEnvironmentAsync(
        Uri endpoint,
        string serviceUuid,
        IReadOnlyList<CoolifyServiceEnvironmentVariable> variables,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        var normalizedServiceUuid = Required(serviceUuid, 200, nameof(serviceUuid));
        ArgumentNullException.ThrowIfNull(variables);
        if (variables.Count is < 1 or > 100
            || variables.Any(variable =>
                string.IsNullOrWhiteSpace(variable.Key)
                || variable.Key.Length > 200
                || variable.Value is null
                || variable.Value.Length > 65_536))
        {
            throw new ArgumentException("The service environment variables are invalid.", nameof(variables));
        }

        return MutateAsync(
            endpoint,
            credentialReference,
            (client, token) => client.UpdateEnvsByServiceUuidAsync(
                normalizedServiceUuid,
                new Body48
                {
                    Data = variables.Select(variable => new Data3
                    {
                        Key = variable.Key,
                        Value = variable.Value,
                        Is_preview = false,
                        Is_literal = true,
                        Is_multiline = variable.Value.Contains('\n', StringComparison.Ordinal),
                        Is_shown_once = variable.IsSecret
                    }).ToArray()
                },
                token),
            _ => true,
            cancellationToken);
    }

    public Task<CommandResult<bool>> StartServiceAsync(
        Uri endpoint,
        string serviceUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        var normalizedServiceUuid = Required(serviceUuid, 200, nameof(serviceUuid));
        return MutateAsync(
            endpoint,
            credentialReference,
            (client, token) => client.StartServiceByUuidAsync(normalizedServiceUuid, token),
            _ => true,
            cancellationToken);
    }

    public Task<CommandResult<bool>> RedeployServiceAsync(
        Uri endpoint,
        string serviceUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        var normalizedServiceUuid = Required(serviceUuid, 200, nameof(serviceUuid));
        return MutateAsync(
            endpoint,
            credentialReference,
            (client, token) => client.RestartServiceByUuidAsync(
                normalizedServiceUuid,
                latest: true,
                token),
            _ => true,
            cancellationToken);
    }

    public Task<CommandResult<bool>> RestartServiceAsync(
        Uri endpoint,
        string serviceUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        var normalizedServiceUuid = Required(serviceUuid, 200, nameof(serviceUuid));
        return MutateAsync(
            endpoint,
            credentialReference,
            (client, token) => client.RestartServiceByUuidAsync(
                normalizedServiceUuid,
                latest: false,
                token),
            _ => true,
            cancellationToken);
    }

    private async Task<CommandResult<TResult>> MutateAsync<TProvider, TResult>(
        Uri endpointValue,
        ConnectorCredentialReference credentialReference,
        Func<CoolifyApiClient, CancellationToken, Task<TProvider>> mutate,
        Func<TProvider, TResult?> map,
        CancellationToken cancellationToken)
        where TProvider : class
        where TResult : notnull
    {
        ArgumentNullException.ThrowIfNull(endpointValue);
        var settings = _options.Value;
        if (!CoolifyEndpoint.TryCreate(
                endpointValue,
                settings.AllowInsecureLocalHttp,
                out var endpoint))
        {
            return CommandResult<TResult>.Failed(Error(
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
            var providerResult = await ExecuteWithTimeoutAsync(
                token => mutate(client, token),
                settings.RequestTimeout,
                cancellationToken);
            var result = map(providerResult);
            return result is null
                ? CommandResult<TResult>.Failed(InvalidResponseError())
                : CommandResult<TResult>.Succeeded(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return MutationFailed<TResult>(
                "coolify_timeout",
                ApplicationErrorCategory.Dependency,
                "The Coolify mutation timed out; the operation will reconcile before retrying.");
        }
        catch (CoolifyApiException exception)
        {
            return CommandResult<TResult>.Failed(MutationProviderError(exception.StatusCode));
        }
        catch (CoolifyResponseTooLargeException)
        {
            return CommandResult<TResult>.Failed(InvalidResponseError());
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return CommandResult<TResult>.Failed(InvalidResponseError());
        }
        catch (CoolifyCredentialUnavailableException)
        {
            return MutationFailed<TResult>(
                "coolify_credential_unavailable",
                ApplicationErrorCategory.Authentication,
                "The Coolify credential is unavailable or invalid.");
        }
        catch (HttpRequestException)
        {
            return MutationFailed<TResult>(
                "coolify_unreachable",
                ApplicationErrorCategory.Dependency,
                "The Coolify service could not be reached.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return MutationFailed<TResult>(
                "coolify_unreachable",
                ApplicationErrorCategory.Dependency,
                "The Coolify response could not be read.");
        }
    }

    private static void ValidateDefinition(CoolifyServiceDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Required(definition.ProjectUuid, 200, nameof(definition.ProjectUuid));
        Required(definition.EnvironmentUuid, 200, nameof(definition.EnvironmentUuid));
        Required(definition.ServerUuid, 200, nameof(definition.ServerUuid));
        Required(definition.Name, 255, nameof(definition.Name));
        Required(definition.Description, 500, nameof(definition.Description));
        Required(definition.DockerCompose, 262_144, nameof(definition.DockerCompose));
        if (definition.Domains.Count is < 1 or > 10
            || definition.Domains.Any(domain =>
                string.IsNullOrWhiteSpace(domain.ServiceName)
                || domain.ServiceName.Length > 200
                || !Uri.TryCreate(domain.Url, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("The service domains are invalid.", nameof(definition));
        }
    }

    private static CoolifyResourceReference? Reference(string? value)
    {
        var normalized = value?.Trim();
        return string.IsNullOrEmpty(normalized) || normalized.Length > 200
            ? null
            : new CoolifyResourceReference(normalized);
    }

    private static string Required(string? value, int maximumLength, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > maximumLength)
        {
            throw new ArgumentException(
                $"A non-empty value no longer than {maximumLength} characters is required.",
                parameterName);
        }

        return normalized;
    }

    private static ApplicationError MutationProviderError(int statusCode) =>
        statusCode switch
        {
            (int)HttpStatusCode.BadRequest or (int)HttpStatusCode.UnprocessableEntity => Error(
                "coolify_mutation_rejected",
                ApplicationErrorCategory.Validation,
                "Coolify rejected the typed mutation."),
            (int)HttpStatusCode.Unauthorized => Error(
                "coolify_authentication_failed",
                ApplicationErrorCategory.Authentication,
                "Coolify rejected the connector credential."),
            (int)HttpStatusCode.Forbidden => Error(
                "coolify_access_denied",
                ApplicationErrorCategory.Authorization,
                "The Coolify token lacks the required mutation access."),
            (int)HttpStatusCode.Conflict => Error(
                "coolify_resource_conflict",
                ApplicationErrorCategory.Dependency,
                "Coolify reported a resource conflict; the operation will reconcile before retrying."),
            (int)HttpStatusCode.TooManyRequests => Error(
                "coolify_rate_limited",
                ApplicationErrorCategory.Dependency,
                "Coolify rate limited the mutation."),
            >= 500 => Error(
                "coolify_unavailable",
                ApplicationErrorCategory.Dependency,
                "Coolify is temporarily unavailable."),
            _ => Error(
                "coolify_mutation_failed",
                ApplicationErrorCategory.Dependency,
                "Coolify rejected the typed mutation.")
        };

    private static CommandResult<TResult> MutationFailed<TResult>(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<TResult>.Failed(Error(code, category, message));
}

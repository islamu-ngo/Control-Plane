// ABOUTME: Validates a Coolify connection through a narrow read-only provider anti-corruption layer.
// ABOUTME: Maps health, version, team, transport, and credential failures into redacted Application results.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Infrastructure.Coolify.Generated;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Infrastructure.Coolify;

internal sealed partial class CoolifyClient(
    IHttpClientFactory httpClientFactory,
    IOptions<CoolifyOptions> options,
    IClock clock) : ICoolifyClient
{
    internal const string HttpClientName = "coolify";
    private const int MaximumHealthResponseBytes = 256;
    private const string CurrentVerifiedVersion = "4.1.2";
    private static readonly string[] ValidationCapabilities =
        [CoolifyCapabilityNames.VersionRead, CoolifyCapabilityNames.TeamRead];
    private static readonly string[] CurrentVerifiedCapabilities =
    [
        CoolifyCapabilityNames.VersionRead,
        CoolifyCapabilityNames.TeamRead,
        CoolifyCapabilityNames.ProjectsRead,
        CoolifyCapabilityNames.EnvironmentsRead,
        CoolifyCapabilityNames.ServicesRead,
        CoolifyCapabilityNames.ServicesSensitiveRead,
        CoolifyCapabilityNames.DeploymentsRead,
        CoolifyCapabilityNames.ServersRead,
        CoolifyCapabilityNames.ProjectsWrite,
        CoolifyCapabilityNames.EnvironmentsWrite,
        CoolifyCapabilityNames.ServicesWrite,
        CoolifyCapabilityNames.DeploymentsTrigger,
        CoolifyCapabilityNames.ResourcesStartStop,
        CoolifyCapabilityNames.ServicesRestart,
        CoolifyCapabilityNames.ServicesRedeploy
    ];
    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IOptions<CoolifyOptions> _options = options;

    public async Task<CommandResult<CoolifyConnectionCapabilities>> ValidateConnectionAsync(
        Uri endpointValue,
        string teamReference,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpointValue);
        var normalizedTeamReference = teamReference?.Trim();
        if (string.IsNullOrEmpty(normalizedTeamReference) || normalizedTeamReference.Length > 200)
        {
            return Failure(
                "coolify_team_reference_invalid",
                ApplicationErrorCategory.Validation,
                "The Coolify team reference is invalid.");
        }

        var settings = _options.Value;
        if (!CoolifyEndpoint.TryCreate(
                endpointValue,
                settings.AllowInsecureLocalHttp,
                out var endpoint))
        {
            return Failure(
                "coolify_endpoint_invalid",
                ApplicationErrorCategory.Validation,
                "The Coolify endpoint is not an approved origin.");
        }

        try
        {
            using var httpClient = _httpClientFactory.CreateClient(HttpClientName);
            httpClient.BaseAddress = endpoint!.ApiBaseAddress;

            var healthError = await ValidateHealthAsync(
                httpClient,
                endpoint.HealthAddress,
                settings.RequestTimeout,
                cancellationToken);
            if (healthError is not null)
            {
                return CommandResult<CoolifyConnectionCapabilities>.Failed(healthError);
            }

            var requestContext = new CoolifyRequestContext(credentialReference, endpoint.Origin);
            var generatedClient = new CoolifyApiClient(httpClient)
            {
                RequestContext = requestContext
            };
            var version = await GetVersionAsync(
                httpClient,
                requestContext,
                settings,
                cancellationToken);
            if (string.IsNullOrWhiteSpace(version) || version.Trim().Length > 100)
            {
                return InvalidResponse();
            }

            var team = await ExecuteReadAsync(
                generatedClient.GetCurrentTeamAsync,
                settings,
                cancellationToken);
            if (team.Id is null or <= 0)
            {
                return InvalidResponse();
            }

            var observedTeamReference = team.Id.Value.ToString(CultureInfo.InvariantCulture);
            if (!observedTeamReference.Equals(normalizedTeamReference, StringComparison.Ordinal))
            {
                return Failure(
                    "coolify_team_mismatch",
                    ApplicationErrorCategory.Authorization,
                    "The Coolify token does not belong to the configured team.");
            }

            var normalizedVersion = version.Trim().TrimStart('v', 'V');
            var supportedCapabilities = string.Equals(
                normalizedVersion,
                CurrentVerifiedVersion,
                StringComparison.Ordinal)
                ? CurrentVerifiedCapabilities
                : ValidationCapabilities;
            return CommandResult<CoolifyConnectionCapabilities>.Succeeded(
                new CoolifyConnectionCapabilities(
                    normalizedVersion,
                    CoolifyCapabilityNames.SnapshotVersion,
                    supportedCapabilities));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Failure(
                "coolify_timeout",
                ApplicationErrorCategory.Dependency,
                "The Coolify request timed out.");
        }
        catch (CoolifyApiException exception)
        {
            return MapProviderError(exception.StatusCode);
        }
        catch (CoolifyProviderStatusException exception)
        {
            return MapProviderError(exception.StatusCode);
        }
        catch (CoolifyResponseTooLargeException)
        {
            return InvalidResponse();
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return InvalidResponse();
        }
        catch (CoolifyCredentialUnavailableException)
        {
            return Failure(
                "coolify_credential_unavailable",
                ApplicationErrorCategory.Authentication,
                "The Coolify credential is unavailable or invalid.");
        }
        catch (HttpRequestException)
        {
            return Failure(
                "coolify_unreachable",
                ApplicationErrorCategory.Dependency,
                "The Coolify service could not be reached.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Failure(
                "coolify_unreachable",
                ApplicationErrorCategory.Dependency,
                "The Coolify response could not be read.");
        }
        catch (InvalidOperationException)
        {
            return Failure(
                "coolify_request_blocked",
                ApplicationErrorCategory.Unexpected,
                "The Coolify request was blocked by transport policy.");
        }
    }

    private async Task<T> ExecuteReadAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CoolifyOptions settings,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ExecuteWithTimeoutAsync(operation, settings.RequestTimeout, cancellationToken);
        }
        catch (CoolifyApiException exception) when (
            exception.StatusCode == (int)HttpStatusCode.TooManyRequests
            && TryGetRetryDelay(exception, settings.MaximumRateLimitDelay, out var delay))
        {
            await Task.Delay(delay, cancellationToken);
            return await ExecuteWithTimeoutAsync(operation, settings.RequestTimeout, cancellationToken);
        }
    }

    private async Task<string> GetVersionAsync(
        HttpClient httpClient,
        CoolifyRequestContext requestContext,
        CoolifyOptions settings,
        CancellationToken cancellationToken)
    {
        try
        {
            return await GetVersionOnceAsync(
                httpClient,
                requestContext,
                settings.RequestTimeout,
                cancellationToken);
        }
        catch (CoolifyProviderStatusException exception) when (
            exception.StatusCode == (int)HttpStatusCode.TooManyRequests
            && exception.RetryDelay is { } delay
            && delay <= settings.MaximumRateLimitDelay)
        {
            await Task.Delay(delay, cancellationToken);
            return await GetVersionOnceAsync(
                httpClient,
                requestContext,
                settings.RequestTimeout,
                cancellationToken);
        }
    }

    private async Task<string> GetVersionOnceAsync(
        HttpClient httpClient,
        CoolifyRequestContext requestContext,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        await ExecuteWithTimeoutAsync(
            async requestCancellationToken =>
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "version");
                request.Options.Set(CoolifyRequestContext.Key, requestContext);
                using var response = await httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    requestCancellationToken);
                if (response.StatusCode != HttpStatusCode.OK)
                {
                    throw new CoolifyProviderStatusException(
                        (int)response.StatusCode,
                        GetRetryDelay(response.Headers.RetryAfter));
                }

                return await response.Content.ReadAsStringAsync(requestCancellationToken);
            },
            timeout,
            cancellationToken);

    private TimeSpan? GetRetryDelay(RetryConditionHeaderValue? retryAfter)
    {
        var delay = retryAfter?.Delta
            ?? (retryAfter?.Date is { } retryAt ? retryAt - clock.UtcNow : null);
        return delay < TimeSpan.Zero ? TimeSpan.Zero : delay;
    }

    private static async Task<T> ExecuteWithTimeoutAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        return await operation(timeoutSource.Token);
    }

    private bool TryGetRetryDelay(
        CoolifyApiException exception,
        TimeSpan maximumDelay,
        out TimeSpan delay)
    {
        delay = default;
        var rawValue = exception.Headers
            .FirstOrDefault(header => header.Key.Equals("Retry-After", StringComparison.OrdinalIgnoreCase))
            .Value?
            .FirstOrDefault();
        if (rawValue is null)
        {
            return false;
        }

        if (!RetryConditionHeaderValue.TryParse(rawValue, out var retryAfter))
        {
            return false;
        }

        delay = GetRetryDelay(retryAfter) ?? TimeSpan.Zero;
        return delay <= maximumDelay;
    }

    private static async Task<ApplicationError?> ValidateHealthAsync(
        HttpClient httpClient,
        Uri healthAddress,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, healthAddress);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));
        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            timeoutSource.Token);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            return Error(
                "coolify_health_failed",
                ApplicationErrorCategory.Dependency,
                "The Coolify health endpoint is unavailable.");
        }

        var payload = await ReadBoundedTextAsync(
            response.Content,
            MaximumHealthResponseBytes,
            timeoutSource.Token);
        return payload is not null && payload.Trim().Equals("OK", StringComparison.Ordinal)
            ? null
            : Error(
                "coolify_health_invalid",
                ApplicationErrorCategory.Dependency,
                "The Coolify health response is invalid.");
    }

    private static async Task<string?> ReadBoundedTextAsync(
        HttpContent content,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength > maximumBytes)
        {
            return null;
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[maximumBytes + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken);
            if (read == 0)
            {
                return Encoding.UTF8.GetString(buffer, 0, total);
            }

            total += read;
        }

        return null;
    }

    private static CommandResult<CoolifyConnectionCapabilities> MapProviderError(int statusCode) =>
        CommandResult<CoolifyConnectionCapabilities>.Failed(ProviderError(statusCode));

    private static ApplicationError ProviderError(int statusCode) =>
        statusCode switch
        {
            >= 200 and < 300 => InvalidResponseError(),
            (int)HttpStatusCode.BadRequest or (int)HttpStatusCode.Unauthorized => Error(
                "coolify_authentication_failed",
                ApplicationErrorCategory.Authentication,
                "Coolify rejected the connector credential."),
            (int)HttpStatusCode.Forbidden => Error(
                "coolify_access_denied",
                ApplicationErrorCategory.Authorization,
                "The Coolify token lacks the required read access."),
            (int)HttpStatusCode.NotFound => Error(
                "coolify_api_not_found",
                ApplicationErrorCategory.Dependency,
                "The required Coolify API endpoint is unavailable."),
            (int)HttpStatusCode.TooManyRequests => Error(
                "coolify_rate_limited",
                ApplicationErrorCategory.Dependency,
                "Coolify rate limited the validation request."),
            >= 500 => Error(
                "coolify_unavailable",
                ApplicationErrorCategory.Dependency,
                "Coolify is temporarily unavailable."),
            _ => Error(
                "coolify_request_failed",
                ApplicationErrorCategory.Dependency,
                "Coolify rejected the validation request.")
        };

    private static CommandResult<CoolifyConnectionCapabilities> InvalidResponse() =>
        CommandResult<CoolifyConnectionCapabilities>.Failed(InvalidResponseError());

    private static ApplicationError InvalidResponseError() =>
        Error(
            "coolify_invalid_response",
            ApplicationErrorCategory.Dependency,
            "Coolify returned an invalid validation response.");

    private static CommandResult<CoolifyConnectionCapabilities> Failure(
        string code,
        ApplicationErrorCategory category,
        string redactedMessage) =>
        CommandResult<CoolifyConnectionCapabilities>.Failed(Error(code, category, redactedMessage));

    private static ApplicationError Error(
        string code,
        ApplicationErrorCategory category,
        string redactedMessage) =>
        new(code, category, redactedMessage);
}

internal sealed class CoolifyProviderStatusException(int statusCode, TimeSpan? retryDelay)
    : Exception
{
    public int StatusCode { get; } = statusCode;

    public TimeSpan? RetryDelay { get; } = retryDelay;
}

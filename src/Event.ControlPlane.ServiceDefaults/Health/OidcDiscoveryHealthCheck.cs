// ABOUTME: Checks canonical OIDC discovery readiness without returning provider details.
// ABOUTME: Bounds every discovery attempt to five seconds and reports only generic health state.

using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace Event.ControlPlane.ServiceDefaults.Health;

internal sealed class OidcDiscoveryHealthCheck(
    IConfiguration configuration,
    IHttpClientFactory httpClientFactory,
    IHostEnvironment environment) : IHealthCheck
{
    internal const string HttpClientName = "ControlPlaneOidcDiscovery";
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var authority = configuration["ApiJwt:Authority"]
            ?? configuration["BlazorOidc:Authority"];
        if (!TryCreateDiscoveryUri(authority, out var discoveryUri))
        {
            return environment.IsDevelopment()
                ? HealthCheckResult.Degraded("OIDC discovery is not configured for development.")
                : Unavailable();
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.GetAsync(
                discoveryUri,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return Unavailable();
            }

            await using var content = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var document = await JsonDocument.ParseAsync(
                content,
                cancellationToken: timeout.Token);
            var root = document.RootElement;
            return HasString(root, "issuer")
                && HasString(root, "authorization_endpoint")
                && HasString(root, "token_endpoint")
                    ? HealthCheckResult.Healthy()
                    : Unavailable();
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable();
        }
    }

    private static bool TryCreateDiscoveryUri(string? authority, out Uri discoveryUri)
    {
        discoveryUri = null!;
        if (!Uri.TryCreate(authority, UriKind.Absolute, out var parsed)
            || parsed.Scheme is not ("http" or "https"))
        {
            return false;
        }

        discoveryUri = new Uri(
            $"{parsed.AbsoluteUri.TrimEnd('/')}/.well-known/openid-configuration",
            UriKind.Absolute);
        return true;
    }

    private static bool HasString(JsonElement root, string propertyName) =>
        root.TryGetProperty(propertyName, out var value)
        && value.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(value.GetString());

    private static HealthCheckResult Unavailable() =>
        HealthCheckResult.Unhealthy("OIDC discovery is unavailable.");
}

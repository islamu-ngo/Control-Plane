// ABOUTME: Warms and verifies the exact JwtBearer metadata and signing-key configuration used by the API.
// ABOUTME: Bounds identity-provider readiness without exposing issuer, key, or provider-response details.

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.Authentication;

internal sealed class JwtMetadataHealthCheck(
    IOptionsMonitor<JwtBearerOptions> options) : IHealthCheck
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);

        try
        {
            var configurationManager = options
                .Get(JwtBearerDefaults.AuthenticationScheme)
                .ConfigurationManager;
            if (configurationManager is null)
            {
                return Unavailable();
            }

            var configuration = await configurationManager.GetConfigurationAsync(timeout.Token);
            return !string.IsNullOrWhiteSpace(configuration.Issuer)
                && configuration.SigningKeys.Count > 0
                    ? HealthCheckResult.Healthy()
                    : Unavailable();
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable();
        }
    }

    private static HealthCheckResult Unavailable() =>
        HealthCheckResult.Unhealthy("JWT metadata is unavailable.");
}

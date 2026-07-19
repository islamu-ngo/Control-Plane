// ABOUTME: Defines Interactive Server readiness for its API, protected session storage, and shutdown state.
// ABOUTME: Keeps external dependencies out of liveness while returning secret-free readiness failures.

using System.Security.Claims;
using Event.ControlPlane.Blazor.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Event.ControlPlane.Blazor.Health;

internal sealed class ControlPlaneApiHealthCheck(HttpClient client) : IHealthCheck
{
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);

        try
        {
            using HttpResponseMessage response = await client.GetAsync(
                "health",
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy()
                : Unavailable();
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable();
        }
    }

    private static HealthCheckResult Unavailable() =>
        HealthCheckResult.Unhealthy("Control Plane API is unavailable.");
}

internal sealed class ProtectedTicketStoreHealthCheck(
    ProtectedTicketStore store,
    ILogger<ProtectedTicketStoreHealthCheck> logger) : IHealthCheck
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        string? key = null;

        try
        {
            var properties = new AuthenticationProperties
            {
                IssuedUtc = DateTimeOffset.UtcNow,
                ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(1)
            };
            var ticket = new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity("health")),
                properties,
                CookieAuthenticationDefaults.AuthenticationScheme);
            key = await store.StoreAsync(ticket, timeout.Token);
            AuthenticationTicket? stored = await store.RetrieveAsync(key, timeout.Token);
            if (stored is null)
            {
                return Unavailable();
            }

            await store.RemoveAsync(key, timeout.Token);
            key = null;
            return HealthCheckResult.Healthy();
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable();
        }
        finally
        {
            if (key is not null)
            {
                try
                {
                    using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    await store.RemoveAsync(key, cleanup.Token);
                }
                catch (Exception)
                {
                    logger.LogWarning("Protected ticket readiness cleanup failed.");
                }
            }
        }
    }

    private static HealthCheckResult Unavailable() =>
        HealthCheckResult.Unhealthy("Protected ticket storage is unavailable.");
}

internal sealed class DataProtectionKeyDirectoryHealthCheck(DirectoryInfo keyDirectory) : IHealthCheck
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        string? probePath = null;

        try
        {
            keyDirectory.Refresh();
            if (!keyDirectory.Exists || !await HasReadableKeyMaterialAsync(keyDirectory, timeout.Token))
            {
                return Unavailable();
            }

            Guid probeId = Guid.NewGuid();
            byte[] expected = probeId.ToByteArray();
            probePath = Path.Combine(
                keyDirectory.FullName,
                $".control-plane-readiness-{probeId:N}.readiness-probe");
            await using (var probe = new FileStream(
                probePath,
                FileMode.CreateNew,
                FileAccess.ReadWrite,
                FileShare.None,
                expected.Length,
                FileOptions.Asynchronous))
            {
                await probe.WriteAsync(expected, timeout.Token);
                await probe.FlushAsync(timeout.Token);
                probe.Position = 0;
                var actual = new byte[expected.Length];
                await probe.ReadExactlyAsync(actual, timeout.Token);
                if (!actual.AsSpan().SequenceEqual(expected))
                {
                    return Unavailable();
                }
            }

            File.Delete(probePath);
            if (File.Exists(probePath))
            {
                return Unavailable();
            }

            probePath = null;
            return HealthCheckResult.Healthy();
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable();
        }
        finally
        {
            if (probePath is not null)
            {
                try
                {
                    File.Delete(probePath);
                }
                catch (Exception)
                {
                    // Readiness is already unhealthy; never expose the configured path.
                }
            }
        }
    }

    private static async Task<bool> HasReadableKeyMaterialAsync(
        DirectoryInfo directory,
        CancellationToken cancellationToken)
    {
        bool found = false;
        foreach (FileInfo keyFile in directory.EnumerateFiles(
            "key-*.xml",
            SearchOption.TopDirectoryOnly))
        {
            await using var stream = new FileStream(
                keyFile.FullName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 1,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var firstByte = new byte[1];
            if (await stream.ReadAsync(firstByte, cancellationToken) != 1)
            {
                return false;
            }

            found = true;
        }

        return found;
    }

    private static HealthCheckResult Unavailable() =>
        HealthCheckResult.Unhealthy("Data Protection key storage is unavailable.");
}

internal sealed class HostStoppingHealthCheck(IHostApplicationLifetime lifetime) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(lifetime.ApplicationStopping.IsCancellationRequested
            ? HealthCheckResult.Unhealthy("Interactive Server shutdown is in progress.")
            : HealthCheckResult.Healthy());
}

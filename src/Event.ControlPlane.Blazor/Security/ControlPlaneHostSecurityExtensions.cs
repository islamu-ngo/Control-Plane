// ABOUTME: Configures explicit reverse-proxy trust and bounded browser security headers for the host.
// ABOUTME: Preserves framework loopback trust while accepting only configured proxy addresses and networks.

using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace Event.ControlPlane.Blazor.Security;

public static class ControlPlaneHostSecurityExtensions
{
    private const string ContentSecurityPolicy =
        "default-src 'self'; " +
        "img-src 'self' data: https: blob:; " +
        "font-src 'self' data:; " +
        "style-src 'self' 'unsafe-inline'; " +
        "script-src 'self' 'wasm-unsafe-eval'; " +
        "connect-src 'self' https: http: ws: wss:; " +
        "frame-ancestors 'none'; " +
        "base-uri 'self'; " +
        "object-src 'none'; " +
        "form-action 'self'";

    public static IServiceCollection AddControlPlaneProxyTrust(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
                | ForwardedHeaders.XForwardedProto
                | ForwardedHeaders.XForwardedHost;
            options.ForwardLimit = 1;

            foreach (var value in Values(configuration, "ForwardedHeaders:KnownProxies"))
            {
                if (IPAddress.TryParse(value, out var proxy)
                    && !options.KnownProxies.Contains(proxy))
                {
                    options.KnownProxies.Add(proxy);
                }
            }

            foreach (var value in Values(configuration, "ForwardedHeaders:KnownNetworks"))
            {
                if (System.Net.IPNetwork.TryParse(value, out var network)
                    && !options.KnownIPNetworks.Contains(network))
                {
                    options.KnownIPNetworks.Add(network);
                }
            }

            foreach (var value in Values(configuration, "ForwardedHeaders:AllowedHosts"))
            {
                options.AllowedHosts.Add(value);
            }
        });
        return services;
    }

    public static WebApplication UseControlPlaneSecurityHeaders(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers[HeaderNames.ContentSecurityPolicy] = ContentSecurityPolicy;
                headers[HeaderNames.XFrameOptions] = "DENY";
                headers[HeaderNames.XContentTypeOptions] = "nosniff";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                return Task.CompletedTask;
            });
            await next();
        });
        return app;
    }

    private static IEnumerable<string> Values(IConfiguration configuration, string path) =>
        configuration.GetSection(path)
            .GetChildren()
            .Select(child => child.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!);
}

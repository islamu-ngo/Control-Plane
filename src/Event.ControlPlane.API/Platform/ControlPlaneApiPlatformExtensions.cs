// ABOUTME: Configures the Control Plane API's bounded transport middleware and platform policies.
// ABOUTME: Normalizes correlation, proxy trust, headers, timeouts, rate limits, and RFC7807 responses.

using System.Net;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Abstractions;
using System.Threading.RateLimiting;
using Event.ControlPlane.API.ProblemDetails;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Hosting;
using Microsoft.Net.Http.Headers;
using Serilog;
using Serilog.Context;

namespace Event.ControlPlane.API.Platform;

public static class ControlPlaneApiPlatformExtensions
{
    public const string LookupTimeoutPolicy = "control-plane-lookup";
    public const string MutationTimeoutPolicy = "control-plane-mutation";
    public const string ProviderOperationTimeoutPolicy = "control-plane-provider-operation";
    public const string EvidenceExportTimeoutPolicy = "control-plane-evidence-export";
    public const string ReadRatePolicy = "control-plane-read";
    public const string WriteRatePolicy = "control-plane-write";
    public const string RegistrationRatePolicy = "control-plane-registration";
    public const string CorrelationItemKey = RequestContextKeys.CorrelationId;
    public const string CorrelationHeader = "X-Correlation-ID";
    public const string RequestIdHeader = "X-Request-ID";

    private static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddControlPlaneApiPlatform(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddControllers()
            .AddMvcOptions(options =>
                options.Filters.Add<ControlPlaneHalAuthorizationMvcFilter>())
            .AddJsonOptions(options =>
                ConfigureJsonSerializerOptions(options.JsonSerializerOptions));
        services.Configure<ApiBehaviorOptions>(options =>
            options.InvalidModelStateResponseFactory = InvalidModelStateResponse);
        services.AddControlPlaneApiVersioning();
        services.Configure<HostOptions>(options =>
            options.ShutdownTimeout = TimeSpan.FromMinutes(2));
        services.ConfigureHttpJsonOptions(options =>
            ConfigureJsonSerializerOptions(options.SerializerOptions));
        services.AddAuthentication();
        services.AddAuthorization();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            int status = context.ProblemDetails.Status ?? context.HttpContext.Response.StatusCode;
            string code = context.ProblemDetails.Extensions.TryGetValue("code", out object? value)
                && value is string configuredCode
                    ? configuredCode
                    : $"http-{status}";
            context.ProblemDetails.Status = status;
            context.ProblemDetails.Title ??= ReasonPhrases.GetReasonPhrase(status);
            context.ProblemDetails.Type ??= $"urn:event-control-plane:problem:{code}";
            context.ProblemDetails.Detail ??= $"The request failed with HTTP status {status}.";
            context.ProblemDetails.Instance ??= context.HttpContext.Request.Path;
            context.ProblemDetails.Extensions["code"] = code;
            context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
            context.ProblemDetails.Extensions["timestamp"] = DateTimeOffset.UtcNow;
            if (context.HttpContext.Items.TryGetValue(CorrelationItemKey, out var correlationId))
            {
                context.ProblemDetails.Extensions["correlationId"] = correlationId;
            }
        });
        services.AddExceptionHandler<RequestAuthorizationExceptionHandler>();
        services.AddExceptionHandler<RequestTransportExceptionHandler>();
        services.AddExceptionHandler<ValidationExceptionHandler>();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddRequestTimeouts(options =>
        {
            AddTimeoutPolicy(options, LookupTimeoutPolicy, TimeSpan.FromSeconds(10));
            AddTimeoutPolicy(options, MutationTimeoutPolicy, TimeSpan.FromSeconds(20));
            AddTimeoutPolicy(options, ProviderOperationTimeoutPolicy, TimeSpan.FromSeconds(30));
            AddTimeoutPolicy(options, EvidenceExportTimeoutPolicy, TimeSpan.FromSeconds(60));
        });
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(ReadRatePolicy, context => ActorPartition(context, 300));
            options.AddPolicy(WriteRatePolicy, context => ActorPartition(context, 30));
            options.AddPolicy(RegistrationRatePolicy, context => IpPartition(context, 10));
            options.OnRejected = WriteRateLimitProblemAsync;
        });
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
                | ForwardedHeaders.XForwardedProto
                | ForwardedHeaders.XForwardedHost;
            options.ForwardLimit = 1;
            AddTrustedProxies(options, configuration);
        });
        return services;
    }

    public static WebApplication UseControlPlaneApiPlatform(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.Use(CorrelateAsync);
        app.Use(SecurityHeadersAsync);
        app.UseSerilogRequestLogging();
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            SuppressDiagnosticsCallback = _ => true
        });
        app.UseStatusCodePages(async statusCodeContext =>
        {
            var response = statusCodeContext.HttpContext.Response;
            if (response.StatusCode < 400 || response.HasStarted)
            {
                return;
            }

            var problemDetails = statusCodeContext.HttpContext.RequestServices
                .GetRequiredService<IProblemDetailsService>();
            await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = statusCodeContext.HttpContext,
                ProblemDetails = new Microsoft.AspNetCore.Mvc.ProblemDetails
                {
                    Status = response.StatusCode,
                    Title = ReasonPhrases.GetReasonPhrase(response.StatusCode),
                    Type = $"urn:event-control-plane:problem:http-{response.StatusCode}",
                    Instance = statusCodeContext.HttpContext.Request.Path,
                    Extensions = { ["code"] = $"http-{response.StatusCode}" }
                }
            });
        });
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseRouting();
        app.UseRequestTimeouts();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        return app;
    }

    private static async Task CorrelateAsync(HttpContext context, RequestDelegate next)
    {
        var correlationId = TryNormalizeCorrelationId(context.Request.Headers[CorrelationHeader])
            ?? TryNormalizeCorrelationId(context.Request.Headers[RequestIdHeader])
            ?? Guid.CreateVersion7().ToString("N");
        context.Items[CorrelationItemKey] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationHeader] = correlationId;
            return Task.CompletedTask;
        });
        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next(context);
        }
    }

    private static void ConfigureJsonSerializerOptions(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        options.AllowDuplicateProperties = false;
        options.Converters.Add(new JsonStringEnumConverter(
            JsonNamingPolicy.CamelCase,
            allowIntegerValues: false));
    }

    private static IActionResult InvalidModelStateResponse(ActionContext context)
    {
        bool invalidJson = context.ModelState.Any(entry =>
            entry.Key.StartsWith('$')
            || entry.Value?.Errors.Any(error => ContainsJsonException(error.Exception)) == true);
        throw invalidJson
            ? new InvalidJsonRequestException()
            : new BadHttpRequestException("Invalid request.");
    }

    private static bool ContainsJsonException(Exception? exception)
    {
        while (exception is not null)
        {
            if (exception is JsonException)
            {
                return true;
            }

            exception = exception.InnerException;
        }

        return false;
    }

    private static async Task SecurityHeadersAsync(HttpContext context, RequestDelegate next)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers[HeaderNames.ContentSecurityPolicy] = "default-src 'none'; frame-ancestors 'none'; sandbox";
            headers[HeaderNames.XFrameOptions] = "DENY";
            headers[HeaderNames.XContentTypeOptions] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            return Task.CompletedTask;
        });
        await next(context);
    }

    private static string? TryNormalizeCorrelationId(Microsoft.Extensions.Primitives.StringValues values)
    {
        var value = values.Count == 1 ? values[0] : null;
        return value is { Length: > 0 and <= 128 }
            && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-')
                ? value
                : null;
    }

    private static async ValueTask WriteRateLimitProblemAsync(
        OnRejectedContext rejected,
        CancellationToken cancellationToken)
    {
        if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            rejected.HttpContext.Response.Headers.RetryAfter =
                Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        var policyName = rejected.HttpContext.GetEndpoint()?
            .Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        rejected.HttpContext.Response.Headers["X-RateLimit-Limit"] = policyName switch
        {
            RegistrationRatePolicy => "10",
            WriteRatePolicy => "30",
            _ => "300"
        };
        rejected.HttpContext.Response.Headers["X-RateLimit-Remaining"] = "0";

        var problemDetails = rejected.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = rejected.HttpContext,
            ProblemDetails = new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too Many Requests",
                Type = "urn:event-control-plane:problem:rate-limit",
                Detail = "The request rate limit was exceeded.",
                Instance = rejected.HttpContext.Request.Path,
                Extensions = { ["code"] = "rate_limit_exceeded" }
            }
        });
    }

    internal static Task WriteTimeoutProblemAsync(HttpContext context)
    {
        var problemDetails = context.RequestServices.GetRequiredService<IProblemDetailsService>();
        return problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = StatusCodes.Status504GatewayTimeout,
                Title = "Gateway Timeout",
                Type = "urn:event-control-plane:problem:request_timeout",
                Detail = "The request did not complete within its bounded timeout.",
                Instance = context.Request.Path,
                Extensions = { ["code"] = "request_timeout" }
            }
        }).AsTask();
    }

    private static void AddTimeoutPolicy(
        RequestTimeoutOptions options,
        string name,
        TimeSpan timeout) =>
        options.AddPolicy(name, new RequestTimeoutPolicy
        {
            Timeout = timeout,
            TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
            WriteTimeoutResponse = WriteTimeoutProblemAsync
        });

    private static RateLimitPartition<string> ActorPartition(HttpContext context, int permitLimit)
    {
        string key;
        if (context.User.Identity?.IsAuthenticated == true
            && context.Items[RequestContextKeys.CurrentActorKind] is CurrentActorKind actorKind
            && ControlPlaneJwtAuthenticationExtensions.RequiredSubject(context.User) is { } subject)
        {
            key = actorKind switch
            {
                CurrentActorKind.HumanOperator => $"human:{subject}",
                CurrentActorKind.PartnerMachine
                    when ControlPlaneJwtAuthenticationExtensions.RequiredPartnerAccountId(context.User) is { } partnerId =>
                    $"partner:{partnerId:N}:{subject}",
                _ => RemoteIpKey(context)
            };
        }
        else
        {
            key = RemoteIpKey(context);
        }

        return FixedWindowPartition(key, permitLimit);
    }

    private static RateLimitPartition<string> IpPartition(HttpContext context, int permitLimit) =>
        FixedWindowPartition(RemoteIpKey(context), permitLimit);

    private static RateLimitPartition<string> FixedWindowPartition(string key, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = RateWindow,
            QueueLimit = 0,
            AutoReplenishment = true
        });

    private static string RemoteIpKey(HttpContext context)
    {
        IPAddress? address = context.Connection.RemoteIpAddress;
        if (address?.IsIPv4MappedToIPv6 == true)
        {
            address = address.MapToIPv4();
        }

        return $"ip:{address?.ToString() ?? "unknown"}";
    }

    private static void AddTrustedProxies(
        ForwardedHeadersOptions options,
        IConfiguration configuration)
    {
        foreach (var value in Values(configuration, "ForwardedHeaders:KnownProxies"))
        {
            if (IPAddress.TryParse(value, out var proxy) && !options.KnownProxies.Contains(proxy))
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
    }

    private static IEnumerable<string> Values(IConfiguration configuration, string path) =>
        configuration.GetSection(path)
            .GetChildren()
            .Select(child => child.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!);
}

internal sealed class InvalidJsonRequestException : Exception
{
    public InvalidJsonRequestException()
        : base("The JSON request body is invalid.")
    {
    }
}

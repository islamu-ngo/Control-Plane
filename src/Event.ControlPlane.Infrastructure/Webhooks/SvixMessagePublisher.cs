// ABOUTME: Publishes exact canonical webhook bytes through the sole bounded Svix transport adapter.
// ABOUTME: Maps explicit provider and transport outcomes without exposing credentials or response bodies.

using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Webhooks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Infrastructure.Webhooks;

internal sealed class SvixMessagePublisher : ISvixMessagePublisher
{
    internal const string HttpClientName = "svix";
    internal const string SuppressHttpClientTraceOptionName =
        "Event.ControlPlane.SuppressHttpClientTrace";
    private const int MaximumReferenceLength = 200;
    private const int MaximumPortalUrlLength = 2_048;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly HttpClient _httpClient;
    private readonly ProtectedSvixAuthTokenStore _authTokenStore;
    private readonly SvixOptions _options;
    private readonly ILogger<SvixMessagePublisher> _logger;

    public SvixMessagePublisher(
        IHttpClientFactory httpClientFactory,
        ProtectedSvixAuthTokenStore authTokenStore,
        IOptions<SvixOptions> options,
        ILogger<SvixMessagePublisher> logger)
        : this(httpClientFactory.CreateClient(HttpClientName), authTokenStore, options.Value, logger)
    {
    }

    internal SvixMessagePublisher(
        HttpClient httpClient,
        ProtectedSvixAuthTokenStore authTokenStore,
        SvixOptions options,
        ILogger<SvixMessagePublisher> logger)
    {
        _httpClient = httpClient;
        _authTokenStore = authTokenStore;
        _options = options;
        _logger = logger;
    }

    public Task<SvixPublishResult> PublishAsync(
        SvixPublishRequest request,
        CancellationToken cancellationToken)
    {
        Validate(request);
        return _authTokenStore.UseAsync(
            (token, innerToken) => SendPublishAsync(request, token, innerToken),
            cancellationToken);
    }

    public Task<SvixReconciliationResult> ReconcileAsync(
        SvixReconcileRequest request,
        CancellationToken cancellationToken)
    {
        Validate(request);
        return _authTokenStore.UseAsync(
            (token, innerToken) => SendReconcileAsync(request, token, innerToken),
            cancellationToken);
    }

    public Task<SvixApplicationResult> EnsureApplicationAsync(
        SvixEnsureApplicationRequest request,
        CancellationToken cancellationToken)
    {
        Validate(request);
        return _authTokenStore.UseAsync(
            (token, innerToken) => SendEnsureApplicationAsync(request, token, innerToken),
            cancellationToken);
    }

    public Task<SvixPortalAccessResult> CreatePortalAccessAsync(
        SvixPortalAccessRequest request,
        CancellationToken cancellationToken)
    {
        Validate(request);
        return _authTokenStore.UseAsync(
            (token, innerToken) => SendPortalAccessAsync(request, token, innerToken),
            cancellationToken);
    }

    private async Task<SvixPublishResult> SendPublishAsync(
        SvixPublishRequest request,
        ReadOnlyMemory<char> authToken,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.RequestTimeout);
        using var message = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/app/{Uri.EscapeDataString(request.ApplicationReference)}/msg");
        AddAuthorization(message, authToken);
        message.Headers.TryAddWithoutValidation("Idempotency-Key", request.IdempotencyKey);
        message.Content = new ByteArrayContent(BuildPublishBody(request));
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        try
        {
            using HttpResponseMessage response = await _httpClient.SendAsync(
                message,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                string? reference = await ReadStringPropertyAsync(
                    response,
                    "id",
                    MaximumReferenceLength,
                    timeout.Token);
                return reference is null
                    ? AmbiguousPublish("svix_response_invalid")
                    : new SvixPublishResult(SvixPublishOutcome.Created, reference, null);
            }

            return response.StatusCode switch
            {
                HttpStatusCode.Conflict => new(SvixPublishOutcome.AlreadyCreated, null, null),
                HttpStatusCode.TooManyRequests => UnavailablePublish(),
                HttpStatusCode.RequestTimeout => AmbiguousPublish("svix_publish_request_timeout"),
                _ when (int)response.StatusCode >= 500 =>
                    AmbiguousPublish("svix_publish_provider_failure"),
                _ when (int)response.StatusCode is >= 400 and < 500 =>
                    PermanentPublish("svix_request_rejected"),
                _ => AmbiguousPublish("svix_publish_response_uncertain")
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new SvixPublishResult(SvixPublishOutcome.Ambiguous, null, "svix_publish_timeout");
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning("Svix publish transport failed with {ExceptionType}.", exception.GetType().Name);
            return new SvixPublishResult(SvixPublishOutcome.Ambiguous, null, "svix_publish_transport");
        }
        catch (IOException exception)
        {
            _logger.LogWarning("Svix publish response failed with {ExceptionType}.", exception.GetType().Name);
            return new SvixPublishResult(SvixPublishOutcome.Ambiguous, null, "svix_publish_transport");
        }
    }

    private async Task<SvixReconciliationResult> SendReconcileAsync(
        SvixReconcileRequest request,
        ReadOnlyMemory<char> authToken,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.RequestTimeout);
        using var message = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/app/{Uri.EscapeDataString(request.ApplicationReference)}/msg/{request.EventId:D}");
        AddAuthorization(message, authToken);

        try
        {
            using HttpResponseMessage response = await _httpClient.SendAsync(
                message,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                string? reference = await ReadStringPropertyAsync(
                    response,
                    "id",
                    MaximumReferenceLength,
                    timeout.Token);
                return reference is null
                    ? UnavailableReconcile()
                    : new SvixReconciliationResult(
                        SvixReconciliationOutcome.Found,
                        reference,
                        null);
            }

            return response.StatusCode switch
            {
                HttpStatusCode.NotFound => new(SvixReconciliationOutcome.NotFound, null, null),
                HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests =>
                    UnavailableReconcile(),
                _ when (int)response.StatusCode >= 500 => UnavailableReconcile(),
                _ => PermanentReconcile("svix_request_rejected")
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UnavailableReconcile();
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning("Svix reconciliation transport failed with {ExceptionType}.", exception.GetType().Name);
            return UnavailableReconcile();
        }
        catch (IOException exception)
        {
            _logger.LogWarning("Svix reconciliation response failed with {ExceptionType}.", exception.GetType().Name);
            return UnavailableReconcile();
        }
    }

    private async Task<SvixApplicationResult> SendEnsureApplicationAsync(
        SvixEnsureApplicationRequest request,
        ReadOnlyMemory<char> authToken,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.RequestTimeout);
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/app/");
        AddAuthorization(message, authToken);
        message.Headers.TryAddWithoutValidation("Idempotency-Key", request.IdempotencyKey);
        message.Content = JsonContent(new
        {
            uid = request.StableUid,
            name = request.DisplayName
        });

        try
        {
            using HttpResponseMessage response = await _httpClient.SendAsync(
                message,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                string? reference = await ReadStringPropertyAsync(
                    response,
                    "id",
                    MaximumReferenceLength,
                    timeout.Token);
                return reference is null
                    ? PermanentApplication("svix_response_invalid")
                    : new(SvixApplicationOutcome.Ready, reference, null);
            }

            return IsTransient(response.StatusCode)
                ? UnavailableApplication()
                : PermanentApplication("svix_application_rejected");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UnavailableApplication();
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning("Svix application transport failed with {ExceptionType}.", exception.GetType().Name);
            return UnavailableApplication();
        }
    }

    private async Task<SvixPortalAccessResult> SendPortalAccessAsync(
        SvixPortalAccessRequest request,
        ReadOnlyMemory<char> authToken,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.RequestTimeout);
        using var message = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/auth/app-portal-access/{Uri.EscapeDataString(request.ApplicationReference)}/");
        AddAuthorization(message, authToken);
        message.Content = JsonContent(new
        {
            capabilities = request.Capabilities,
            expiry = checked((int)request.ExpiresIn.TotalSeconds)
        });

        try
        {
            using HttpResponseMessage response = await _httpClient.SendAsync(
                message,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                string? value = await ReadStringPropertyAsync(
                    response,
                    "url",
                    MaximumPortalUrlLength,
                    timeout.Token);
                return Uri.TryCreate(value, UriKind.Absolute, out Uri? url)
                    && url.Scheme == Uri.UriSchemeHttps
                    ? new(SvixPortalAccessOutcome.Created, url, null)
                    : PermanentPortal("svix_response_invalid");
            }

            return IsTransient(response.StatusCode)
                ? UnavailablePortal()
                : PermanentPortal("svix_portal_rejected");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UnavailablePortal();
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning("Svix portal transport failed with {ExceptionType}.", exception.GetType().Name);
            return UnavailablePortal();
        }
    }

    private static byte[] BuildPublishBody(SvixPublishRequest request)
    {
        string rawPayload = StrictUtf8.GetString(request.Payload.Span);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("eventType", request.EventType);
            writer.WriteStartObject("payload");
            writer.WriteEndObject();
            writer.WriteString("eventId", request.EventId);
            writer.WriteNumber(
                "payloadRetentionPeriod",
                checked((long)request.Retention.TotalDays));
            writer.WriteStartObject("transformationsParams");
            writer.WriteString("rawPayload", rawPayload);
            writer.WriteStartObject("headers");
            writer.WriteString("content-type", "application/json");
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private async Task<string?> ReadStringPropertyAsync(
        HttpResponseMessage response,
        string propertyName,
        int maximumValueLength,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > _options.MaximumResponseBytes)
        {
            return null;
        }

        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[_options.MaximumResponseBytes + 1];
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        if (total == buffer.Length)
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(buffer.AsMemory(0, total));
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty(propertyName, out JsonElement property))
            {
                return null;
            }

            if (property.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            string? value = property.GetString();
            return string.IsNullOrWhiteSpace(value)
                || value.Length > maximumValueLength
                || value != value.Trim()
                || !ContainsOnlyValidRunes(value)
                ? null
                : value;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static ByteArrayContent JsonContent<T>(T value)
    {
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    private static void AddAuthorization(
        HttpRequestMessage request,
        ReadOnlyMemory<char> authToken)
    {
        request.Options.Set(
            new HttpRequestOptionsKey<bool>(SuppressHttpClientTraceOptionName),
            true);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", new string(authToken.Span));
    }

    private static void Validate(SvixPublishRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateReference(request.ApplicationReference, nameof(request.ApplicationReference));
        ValidateEvent(request.EventId, request.EventType);
        if (request.Payload.IsEmpty || request.Payload.Length > 65_536)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Payload must contain 1 to 65536 bytes.");
        }

        ValidateReference(request.IdempotencyKey, nameof(request.IdempotencyKey));
        if (request.Retention < TimeSpan.FromDays(1)
            || request.Retention > TimeSpan.FromDays(90)
            || request.Retention.TotalDays != Math.Truncate(request.Retention.TotalDays))
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Retention must contain one to ninety whole days.");
        }
    }

    private static void Validate(SvixReconcileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateReference(request.ApplicationReference, nameof(request.ApplicationReference));
        if (request.EventId.Version != 7)
        {
            throw new ArgumentException("Event identity must be UUIDv7.", nameof(request));
        }
    }

    private static void Validate(SvixEnsureApplicationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.PartnerAccountId.Version != 7)
        {
            throw new ArgumentException("Partner identity must be UUIDv7.", nameof(request));
        }

        ValidateReference(request.StableUid, nameof(request.StableUid));
        ValidateReference(request.DisplayName, nameof(request.DisplayName));
        ValidateReference(request.IdempotencyKey, nameof(request.IdempotencyKey));
    }

    private static void Validate(SvixPortalAccessRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateReference(request.ApplicationReference, nameof(request.ApplicationReference));
        if (request.ExpiresIn < TimeSpan.FromMinutes(1) || request.ExpiresIn > TimeSpan.FromMinutes(30))
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Portal access must expire within one to thirty minutes.");
        }

        if (request.Capabilities.Count is < 1 or > 10
            || request.Capabilities.Any(value => string.IsNullOrWhiteSpace(value) || value.Length > 100))
        {
            throw new ArgumentException("Portal capabilities must be bounded.", nameof(request));
        }
    }

    private static void ValidateEvent(Guid eventId, string eventType)
    {
        if (eventId.Version != 7)
        {
            throw new ArgumentException("Event identity must be UUIDv7.", nameof(eventId));
        }

        ValidateReference(eventType, nameof(eventType));
    }

    private static void ValidateReference(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.Length > MaximumReferenceLength
            || value != value.Trim()
            || !ContainsOnlyValidRunes(value))
        {
            throw new ArgumentException("Value must contain 1 to 200 bounded characters.", parameterName);
        }
    }

    private static bool ContainsOnlyValidRunes(string value)
    {
        ReadOnlySpan<char> remaining = value;
        while (!remaining.IsEmpty)
        {
            OperationStatus status = Rune.DecodeFromUtf16(
                remaining,
                out Rune rune,
                out int consumed);
            if (status != OperationStatus.Done || Rune.IsControl(rune))
            {
                return false;
            }

            remaining = remaining[consumed..];
        }

        return true;
    }

    private static SvixPublishResult UnavailablePublish() =>
        new(SvixPublishOutcome.Unavailable, null, "svix_unavailable");

    private static SvixPublishResult PermanentPublish(string code) =>
        new(SvixPublishOutcome.PermanentFailure, null, code);

    private static SvixPublishResult AmbiguousPublish(string code) =>
        new(SvixPublishOutcome.Ambiguous, null, code);

    private static SvixReconciliationResult UnavailableReconcile() =>
        new(SvixReconciliationOutcome.Unavailable, null, "svix_unavailable");

    private static SvixReconciliationResult PermanentReconcile(string code) =>
        new(SvixReconciliationOutcome.PermanentFailure, null, code);

    private static bool IsTransient(HttpStatusCode status) =>
        status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
        || (int)status >= 500;

    private static SvixApplicationResult UnavailableApplication() =>
        new(SvixApplicationOutcome.Unavailable, null, "svix_unavailable");

    private static SvixApplicationResult PermanentApplication(string code) =>
        new(SvixApplicationOutcome.PermanentFailure, null, code);

    private static SvixPortalAccessResult UnavailablePortal() =>
        new(SvixPortalAccessOutcome.Unavailable, null, "svix_unavailable");

    private static SvixPortalAccessResult PermanentPortal(string code) =>
        new(SvixPortalAccessOutcome.PermanentFailure, null, code);
}

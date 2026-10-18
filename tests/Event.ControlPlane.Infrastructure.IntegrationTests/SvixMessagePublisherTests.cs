// ABOUTME: Verifies the sole Svix publisher preserves canonical bytes and maps bounded provider outcomes.
// ABOUTME: Covers protected credentials, idempotent create, reconciliation, timeout ambiguity, and redaction.

using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Infrastructure;
using Event.ControlPlane.Infrastructure.Webhooks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class SvixMessagePublisherTests
{
    [Test]
    public async Task NamedClient_DoesNotLogProviderUrl()
    {
        const string providerUrl = "https://svix-log-canary.invalid";
        string root = Path.Combine(Path.GetTempPath(), $"control-plane-svix-log-{Guid.CreateVersion7():N}");
        var messages = new ConcurrentQueue<string>();
        var handler = new RecordingHandler(_ => Task.FromResult(Json(HttpStatusCode.OK, "{}")));
        try
        {
            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["CredentialProtection:KeyDirectory"] = Path.Combine(root, "keys"),
                    ["CredentialProtection:CredentialDirectory"] = Path.Combine(root, "credentials"),
                    ["Svix:Endpoint"] = providerUrl,
                    ["Svix:AuthToken"] = "svix_log_token_123456",
                    ["Svix:RequestTimeout"] = "00:00:01",
                    ["Svix:MaximumResponseBytes"] = "4096"
                })
                .Build();
            var services = new ServiceCollection();
            services.AddLogging(logging =>
            {
                logging.ClearProviders();
                logging.SetMinimumLevel(LogLevel.Trace);
                logging.AddProvider(new CapturingLoggerProvider(messages));
            });
            services.AddControlPlaneSvixPublisher(configuration);
            services.AddHttpClient(SvixMessagePublisher.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => handler);
            await using ServiceProvider serviceProvider = services.BuildServiceProvider();
            using HttpClient client = serviceProvider
                .GetRequiredService<IHttpClientFactory>()
                .CreateClient(SvixMessagePublisher.HttpClientName);

            using HttpResponseMessage response = await client.GetAsync("/log-canary");

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(handler.Requests).Count().IsEqualTo(1);
            await Assert.That(messages).DoesNotContain(message =>
                message.Contains(providerUrl, StringComparison.Ordinal)
                || message.Contains("log-canary", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Test]
    public async Task Publish_SendsRawCanonicalPayloadWithStableIdentityAndProtectedToken()
    {
        var handler = new RecordingHandler(_ =>
            Task.FromResult(Json(HttpStatusCode.OK, "{\"id\":\"msg_123\"}")));
        using TestPublisher test = Create(handler);
        byte[] payload = Encoding.UTF8.GetBytes("{\"eventId\":\"0198abcdefabcdefabcdefabcdefabcd\",\"value\":1}");
        var request = new SvixPublishRequest(
            "app_partner",
            Guid.CreateVersion7(),
            "client_onboarding.accepted",
            payload,
            "event-key",
            TimeSpan.FromHours(24));

        SvixPublishResult result = await test.Publisher.PublishAsync(request, CancellationToken.None);

        await Assert.That(result.Outcome).IsEqualTo(SvixPublishOutcome.Created);
        await Assert.That(result.MessageReference).IsEqualTo("msg_123");
        await Assert.That(handler.Requests).Count().IsEqualTo(1);
        CapturedRequest sent = handler.Requests.Single();
        await Assert.That(sent.Uri.AbsolutePath).IsEqualTo("/api/v1/app/app_partner/msg");
        await Assert.That(sent.Authorization).IsEqualTo("Bearer svix_test_token_123456");
        await Assert.That(sent.SuppressesTransportTelemetry).IsTrue();
        await Assert.That(sent.IdempotencyKey).IsEqualTo("event-key");
        await Assert.That(sent.Body).Contains("\"eventType\":\"client_onboarding.accepted\"");
        await Assert.That(sent.Body).Contains($"\"eventId\":\"{request.EventId:D}\"");
        await Assert.That(sent.Body).Contains("\"payloadRetentionPeriod\":1");
        await Assert.That(sent.Body).Contains("\"rawPayload\":\"{\\u0022eventId\\u0022");
        byte[] ciphertext = await File.ReadAllBytesAsync(test.CredentialPath);
        await Assert.That(Encoding.UTF8.GetString(ciphertext)).DoesNotContain("svix_test_token_123456");
    }

    [Test]
    public async Task Publish_MapsExplicitAndAmbiguousFailuresWithoutLeakingProviderBodies()
    {
        var responses = new Queue<Func<HttpRequestMessage, Task<HttpResponseMessage>>>(
        [
            _ => Task.FromResult(Json(HttpStatusCode.Conflict, "{\"detail\":\"exists\"}")),
            _ => Task.FromResult(Json(HttpStatusCode.BadRequest, "{\"detail\":\"secret-provider-body\"}")),
            _ => Task.FromResult(Json(HttpStatusCode.ServiceUnavailable, "{}")),
            async _ =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan);
                return Json(HttpStatusCode.OK, "{}");
            },
            _ => Task.FromException<HttpResponseMessage>(
                new HttpRequestException("secret-transport-canary"))
        ]);
        var handler = new RecordingHandler(request => responses.Dequeue()(request));
        using TestPublisher test = Create(handler, TimeSpan.FromMilliseconds(20));
        SvixPublishRequest request = Request();

        SvixPublishResult existing = await test.Publisher.PublishAsync(request, CancellationToken.None);
        SvixPublishResult permanent = await test.Publisher.PublishAsync(request, CancellationToken.None);
        SvixPublishResult providerFailure = await test.Publisher.PublishAsync(request, CancellationToken.None);
        SvixPublishResult ambiguous = await test.Publisher.PublishAsync(request, CancellationToken.None);
        SvixPublishResult transport = await test.Publisher.PublishAsync(request, CancellationToken.None);

        await Assert.That(existing.Outcome).IsEqualTo(SvixPublishOutcome.AlreadyCreated);
        await Assert.That(permanent.Outcome).IsEqualTo(SvixPublishOutcome.PermanentFailure);
        await Assert.That(permanent.FailureCode).IsEqualTo("svix_request_rejected");
        await Assert.That(permanent.ToString()).DoesNotContain("secret-provider-body");
        await Assert.That(providerFailure.Outcome).IsEqualTo(SvixPublishOutcome.Ambiguous);
        await Assert.That(ambiguous.Outcome).IsEqualTo(SvixPublishOutcome.Ambiguous);
        await Assert.That(transport.Outcome).IsEqualTo(SvixPublishOutcome.Ambiguous);
        await Assert.That(transport.ToString()).DoesNotContain("secret-transport-canary");
    }

    [Test]
    public async Task Publish_MapsSuccessfulResponseMatrixAndTransportTruth()
    {
        string oversized = "{\"id\":\"" + new string('x', 4_096) + "\"}";
        var responses = new Queue<Func<HttpResponseMessage>>(
        [
            () => Json(HttpStatusCode.OK, "{}"),
            () => Json(HttpStatusCode.OK, "{\"id\":\"   \"}"),
            () => Json(HttpStatusCode.OK, "{\"id\":\" msg_padded \"}"),
            () => Json(HttpStatusCode.OK, "{\"id\":42}"),
            () => Json(HttpStatusCode.OK, "[]"),
            () => Json(HttpStatusCode.OK, "{\"id\":\"" + new string('x', 201) + "\"}"),
            () => Json(HttpStatusCode.OK, "{not-json"),
            () => ChunkedJson(HttpStatusCode.OK, oversized),
            () => Json(HttpStatusCode.RequestTimeout, "{}"),
            () => Json(HttpStatusCode.InternalServerError, "{}"),
            () => Json(HttpStatusCode.TooManyRequests, "{}"),
            () => Json(HttpStatusCode.UnprocessableEntity, "{}"),
            () => Json(HttpStatusCode.Conflict, "{}")
        ]);
        var handler = new RecordingHandler(_ => Task.FromResult(responses.Dequeue()()));
        using TestPublisher test = Create(handler);

        var outcomes = new List<SvixPublishOutcome>();
        while (responses.Count > 0)
        {
            outcomes.Add((await test.Publisher.PublishAsync(Request(), CancellationToken.None)).Outcome);
        }

        await Assert.That(outcomes.SequenceEqual(new[]
        {
            SvixPublishOutcome.Ambiguous,
            SvixPublishOutcome.Ambiguous,
            SvixPublishOutcome.Ambiguous,
            SvixPublishOutcome.Ambiguous,
            SvixPublishOutcome.Ambiguous,
            SvixPublishOutcome.Ambiguous,
            SvixPublishOutcome.Ambiguous,
            SvixPublishOutcome.Ambiguous,
            SvixPublishOutcome.Ambiguous,
            SvixPublishOutcome.Ambiguous,
            SvixPublishOutcome.Unavailable,
            SvixPublishOutcome.PermanentFailure,
            SvixPublishOutcome.AlreadyCreated
        })).IsTrue();
    }

    [Test]
    public async Task Publish_RejectsControlsAndMalformedUnicodeButPreservesValidUnicode()
    {
        var responses = new Queue<HttpResponseMessage>(
        [
            Json(HttpStatusCode.OK, "{\"id\":\"msg\\u0000poison\"}"),
            Json(HttpStatusCode.OK, "{\"id\":\"msg\\u001fpoison\"}"),
            Json(HttpStatusCode.OK, "{\"id\":\"msg\\ud800poison\"}"),
            Json(HttpStatusCode.OK, "{\"id\":\"msg\\udc00poison\"}"),
            Json(HttpStatusCode.OK, "{\"id\":\"msg_سلام\"}")
        ]);
        var handler = new RecordingHandler(_ => Task.FromResult(responses.Dequeue()));
        using TestPublisher test = Create(handler);

        var outcomes = new List<SvixPublishResult>();
        while (responses.Count > 0)
        {
            outcomes.Add(await test.Publisher.PublishAsync(Request(), CancellationToken.None));
        }

        await Assert.That(outcomes.Take(4).All(result => result.Outcome == SvixPublishOutcome.Ambiguous))
            .IsTrue();
        await Assert.That(outcomes[^1].Outcome).IsEqualTo(SvixPublishOutcome.Created);
        await Assert.That(outcomes[^1].MessageReference).IsEqualTo("msg_سلام");
    }

    [Test]
    public async Task Reconcile_UsesEventIdentityAndMapsFoundAbsentAndUnavailable()
    {
        var responses = new Queue<HttpResponseMessage>(
        [
            Json(HttpStatusCode.OK, "{\"id\":\"msg_found\"}"),
            Json(HttpStatusCode.OK, "{\"id\":42}"),
            Json(HttpStatusCode.NotFound, "{}"),
            Json(HttpStatusCode.TooManyRequests, "{}")
        ]);
        var handler = new RecordingHandler(_ => Task.FromResult(responses.Dequeue()));
        using TestPublisher test = Create(handler);
        var request = new SvixReconcileRequest("app_partner", Guid.CreateVersion7());

        SvixReconciliationResult found = await test.Publisher.ReconcileAsync(request, CancellationToken.None);
        SvixReconciliationResult malformed = await test.Publisher.ReconcileAsync(request, CancellationToken.None);
        SvixReconciliationResult absent = await test.Publisher.ReconcileAsync(request, CancellationToken.None);
        SvixReconciliationResult unavailable = await test.Publisher.ReconcileAsync(request, CancellationToken.None);

        await Assert.That(found.Outcome).IsEqualTo(SvixReconciliationOutcome.Found);
        await Assert.That(found.MessageReference).IsEqualTo("msg_found");
        await Assert.That(malformed.Outcome).IsEqualTo(SvixReconciliationOutcome.Unavailable);
        await Assert.That(absent.Outcome).IsEqualTo(SvixReconciliationOutcome.NotFound);
        await Assert.That(unavailable.Outcome).IsEqualTo(SvixReconciliationOutcome.Unavailable);
        await Assert.That(handler.Requests.All(item => item.Uri.AbsolutePath.EndsWith($"/{request.EventId:D}", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task ApplicationAndPortal_UseStableOwnerMappingAndScopedShortLivedAccess()
    {
        var responses = new Queue<HttpResponseMessage>(
        [
            Json(HttpStatusCode.OK, "{\"id\":\"app_partner\"}"),
            Json(HttpStatusCode.OK, "{\"url\":\"https://app.svix.com/login#token\"}")
        ]);
        var handler = new RecordingHandler(_ => Task.FromResult(responses.Dequeue()));
        using TestPublisher test = Create(handler);
        Guid partnerId = Guid.CreateVersion7();

        SvixApplicationResult application = await test.Publisher.EnsureApplicationAsync(
            new SvixEnsureApplicationRequest(
                partnerId,
                $"partner-{partnerId:N}",
                $"Partner {partnerId:D}",
                partnerId.ToString("D")),
            CancellationToken.None);
        SvixPortalAccessResult portal = await test.Publisher.CreatePortalAccessAsync(
            new SvixPortalAccessRequest(
                application.ApplicationReference!,
                TimeSpan.FromMinutes(15),
                ["ViewBase", "ManageEndpoint", "ManageEndpointSecret"]),
            CancellationToken.None);

        await Assert.That(application.Outcome).IsEqualTo(SvixApplicationOutcome.Ready);
        await Assert.That(portal.Outcome).IsEqualTo(SvixPortalAccessOutcome.Created);
        await Assert.That(handler.Requests[0].Uri.AbsolutePath).IsEqualTo("/api/v1/app/");
        await Assert.That(handler.Requests[0].IdempotencyKey).IsEqualTo(partnerId.ToString("D"));
        await Assert.That(handler.Requests[0].Body).Contains($"\"uid\":\"partner-{partnerId:N}\"");
        await Assert.That(handler.Requests[1].Uri.AbsolutePath)
            .IsEqualTo("/api/v1/auth/app-portal-access/app_partner/");
        await Assert.That(handler.Requests[1].Body).Contains("\"expiry\":900");
        await Assert.That(handler.Requests[1].Body).Contains("\"ManageEndpointSecret\"");
        await Assert.That(handler.Requests.All(request => request.Authorization == "Bearer svix_test_token_123456")).IsTrue();
    }

    [Test]
    public async Task ProtectedToken_ReconcilesDeploymentRotationAndSupportsRollback()
    {
        string root = Path.Combine(Path.GetTempPath(), $"control-plane-svix-rotation-{Guid.CreateVersion7():N}");
        var keyDirectory = Directory.CreateDirectory(Path.Combine(root, "keys"));
        var credentialDirectory = Directory.CreateDirectory(Path.Combine(root, "credentials"));
        IDataProtectionProvider provider = DataProtectionProvider.Create(keyDirectory);
        try
        {
            var original = new ProtectedSvixAuthTokenStore(
                provider,
                credentialDirectory,
                "svix_original_token_123456");
            string originalValue = await original.UseAsync(
                (token, _) => Task.FromResult(token.ToString()),
                CancellationToken.None);

            var replacement = new ProtectedSvixAuthTokenStore(
                provider,
                credentialDirectory,
                "svix_replacement_token_654321");
            string replacementValue = await replacement.UseAsync(
                (token, _) => Task.FromResult(token.ToString()),
                CancellationToken.None);

            var rollback = new ProtectedSvixAuthTokenStore(
                provider,
                credentialDirectory,
                "svix_original_token_123456");
            string rollbackValue = await rollback.UseAsync(
                (token, _) => Task.FromResult(token.ToString()),
                CancellationToken.None);

            await Assert.That(originalValue).IsEqualTo("svix_original_token_123456");
            await Assert.That(replacementValue).IsEqualTo("svix_replacement_token_654321");
            await Assert.That(rollbackValue).IsEqualTo("svix_original_token_123456");
            string ciphertext = Encoding.UTF8.GetString(
                await File.ReadAllBytesAsync(Path.Combine(credentialDirectory.FullName, "svix-auth.credential")));
            await Assert.That(ciphertext).DoesNotContain("svix_original_token_123456");
            await Assert.That(ciphertext).DoesNotContain("svix_replacement_token_654321");

            var invalid = new ProtectedSvixAuthTokenStore(provider, credentialDirectory, "short");
            await Assert.That(async () => await invalid.UseAsync(
                    (token, _) => Task.FromResult(token.Length),
                    CancellationToken.None))
                .Throws<InvalidOperationException>();
            string preservedValue = await rollback.UseAsync(
                (token, _) => Task.FromResult(token.ToString()),
                CancellationToken.None);
            await Assert.That(preservedValue).IsEqualTo("svix_original_token_123456");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task ProtectedToken_CorruptionFailsClosedWithoutReplacingCiphertext()
    {
        string root = Path.Combine(Path.GetTempPath(), $"control-plane-svix-corrupt-{Guid.CreateVersion7():N}");
        var keyDirectory = Directory.CreateDirectory(Path.Combine(root, "keys"));
        var credentialDirectory = Directory.CreateDirectory(Path.Combine(root, "credentials"));
        string credentialPath = Path.Combine(credentialDirectory.FullName, "svix-auth.credential");
        try
        {
            IDataProtectionProvider provider = DataProtectionProvider.Create(keyDirectory);
            var initialized = new ProtectedSvixAuthTokenStore(
                provider,
                credentialDirectory,
                "svix_original_token_123456");
            _ = await initialized.UseAsync((token, _) => Task.FromResult(token.Length), CancellationToken.None);
            byte[] corrupted = Encoding.UTF8.GetBytes("corrupted-protected-credential");
            await File.WriteAllBytesAsync(credentialPath, corrupted);

            var reopened = new ProtectedSvixAuthTokenStore(
                provider,
                credentialDirectory,
                "svix_original_token_123456");
            await Assert.That(async () => await reopened.UseAsync(
                    (token, _) => Task.FromResult(token.Length),
                    CancellationToken.None))
                .Throws<CryptographicException>();
            await Assert.That(await File.ReadAllBytesAsync(credentialPath)).IsEquivalentTo(corrupted);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static TestPublisher Create(
        HttpMessageHandler handler,
        TimeSpan? timeout = null)
    {
        string root = Path.Combine(Path.GetTempPath(), $"control-plane-svix-{Guid.CreateVersion7():N}");
        var keyDirectory = Directory.CreateDirectory(Path.Combine(root, "keys"));
        var credentialDirectory = Directory.CreateDirectory(Path.Combine(root, "credentials"));
        var store = new ProtectedSvixAuthTokenStore(
            DataProtectionProvider.Create(keyDirectory),
            credentialDirectory,
            "svix_test_token_123456");
        var options = new SvixOptions
        {
            Endpoint = "https://api.svix.test",
            RequestTimeout = timeout ?? TimeSpan.FromSeconds(1),
            MaximumResponseBytes = 4_096
        };
        var publisher = new SvixMessagePublisher(
            new HttpClient(handler) { BaseAddress = new Uri(options.Endpoint) },
            store,
            options,
            NullLogger<SvixMessagePublisher>.Instance);
        return new TestPublisher(publisher, root, Path.Combine(credentialDirectory.FullName, "svix-auth.credential"));
    }

    private static SvixPublishRequest Request() => new(
        "app_partner",
        Guid.CreateVersion7(),
        "client_onboarding.accepted",
        "{}"u8.ToArray(),
        Guid.CreateVersion7().ToString("D"),
        TimeSpan.FromHours(24));

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage ChunkedJson(HttpStatusCode status, string body) => new(status)
    {
        Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
        {
            Headers = { ContentType = new("application/json") }
        }
    };

    private sealed record CapturedRequest(
        Uri Uri,
        string? Authorization,
        string? IdempotencyKey,
        string Body,
        bool SuppressesTransportTelemetry);

    private sealed class RecordingHandler(
        Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            string body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new CapturedRequest(
                request.RequestUri!,
                request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("Idempotency-Key", out IEnumerable<string>? values)
                    ? values.Single()
                    : null,
                body,
                request.Options.TryGetValue(
                    new HttpRequestOptionsKey<bool>("Event.ControlPlane.SuppressHttpClientTrace"),
                    out bool suppressesTransportTelemetry)
                    && suppressesTransportTelemetry));
            return await respond(request).WaitAsync(cancellationToken);
        }
    }

    private sealed class CapturingLoggerProvider(ConcurrentQueue<string> messages) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) =>
            new CapturingLogger(categoryName, messages);

        public void Dispose()
        {
        }
    }

    private sealed class CapturingLogger(
        string categoryName,
        ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            messages.Enqueue($"{categoryName}: {formatter(state, exception)}");
    }

    private sealed record TestPublisher(
        SvixMessagePublisher Publisher,
        string Root,
        string CredentialPath) : IDisposable
    {
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}

// ABOUTME: Proves the production Svix adapter against an isolated real self-hosted provider.
// ABOUTME: Covers stable identity, portal access, opaque evidence, outage, and same-process recovery.

using System.Text;
using System.Text.Json;
using System.Net.Http.Headers;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Infrastructure.Webhooks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

internal static class RealSvixAssertions
{
    internal static async Task AssertAsync(RealKeycloakFixture platform)
    {
        string stateRoot = Path.Combine(Path.GetTempPath(), $"cp-svix-{Guid.CreateVersion7():N}");
        try
        {
            var credentialDirectory = new DirectoryInfo(Path.Combine(stateRoot, "credentials"));
            var protector = DataProtectionProvider.Create(new DirectoryInfo(Path.Combine(stateRoot, "keys")));
            var tokenStore = new ProtectedSvixAuthTokenStore(
                protector,
                credentialDirectory,
                platform.SvixAuthToken);
            using var httpClient = new HttpClient
            {
                BaseAddress = platform.SvixBaseUri,
                Timeout = Timeout.InfiniteTimeSpan
            };
            var publisher = new SvixMessagePublisher(
                httpClient,
                tokenStore,
                new SvixOptions
                {
                    Endpoint = platform.SvixBaseUri.AbsoluteUri,
                    RequestTimeout = TimeSpan.FromSeconds(2),
                    MaximumResponseBytes = 4_096
                },
                NullLogger<SvixMessagePublisher>.Instance);
            using (var eventTypeRequest = new HttpRequestMessage(HttpMethod.Post, "api/v1/event-type/"))
            {
                eventTypeRequest.Headers.Authorization = new AuthenticationHeaderValue(
                    "Bearer",
                    platform.SvixAuthToken);
                eventTypeRequest.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new
                {
                    name = "client_onboarding.accepted",
                    description = "Control Plane onboarding acceptance",
                    archived = false,
                    schemas = new Dictionary<string, object>()
                }));
                eventTypeRequest.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                using var eventTypeResponse = await httpClient.SendAsync(eventTypeRequest);
                await Assert.That((int)eventTypeResponse.StatusCode).IsIn(200, 201);
            }

            Guid partnerId = Guid.CreateVersion7();
            var application = await publisher.EnsureApplicationAsync(
                new SvixEnsureApplicationRequest(
                    partnerId,
                    $"partner-{partnerId:N}",
                    $"Partner {partnerId:D}",
                    partnerId.ToString("D")),
                CancellationToken.None);
            await Assert.That(application.Outcome).IsEqualTo(SvixApplicationOutcome.Ready);
            await Assert.That(application.ApplicationReference).IsNotNullOrWhiteSpace();

            var portal = await publisher.CreatePortalAccessAsync(
                new SvixPortalAccessRequest(
                    application.ApplicationReference!,
                    TimeSpan.FromMinutes(15),
                    ["ViewBase", "ManageEndpoint", "ManageEndpointSecret"]),
                CancellationToken.None);
            await Assert.That(portal.Outcome).IsEqualTo(SvixPortalAccessOutcome.Created);
            await Assert.That(portal.Url).IsNotNull();

            await using SignedSvixReceiver receiver = await SignedSvixReceiver.StartAsync();
            EndpointRegistration endpoint = await CreateEndpointAsync(
                httpClient,
                platform.SvixAuthToken,
                application.ApplicationReference!,
                receiver.ProviderUrl);
            receiver.SetSigningSecret(endpoint.SigningSecret);

            Guid eventId = Guid.CreateVersion7();
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                eventId,
                eventType = "client_onboarding.accepted"
            });
            var publishRequest = new SvixPublishRequest(
                application.ApplicationReference!,
                eventId,
                "client_onboarding.accepted",
                payload,
                eventId.ToString("D"),
                TimeSpan.FromDays(30));
            var first = await publisher.PublishAsync(publishRequest, CancellationToken.None);
            await Assert.That(first.Outcome).IsEqualTo(SvixPublishOutcome.Created);
            await Assert.That(first.MessageReference).IsNotNullOrWhiteSpace();
            await ObserveFirstFailedAttemptAsync(
                httpClient,
                platform.SvixAuthToken,
                application.ApplicationReference!,
                first.MessageReference!,
                endpoint,
                receiver.ProviderUrl);
            await receiver.WaitForFirstDeliveryAsync(eventId);
            await Assert.That(receiver.DeliveryAttempts).IsEqualTo(1);
            await Assert.That(receiver.AppliedEventCount).IsEqualTo(1);

            var duplicate = await publisher.PublishAsync(publishRequest, CancellationToken.None);
            await Assert.That(duplicate.Outcome).IsEqualTo(SvixPublishOutcome.Created);
            await Assert.That(duplicate.MessageReference).IsEqualTo(first.MessageReference);
            await Task.Delay(500);
            await Assert.That(receiver.DeliveryAttempts).IsEqualTo(1);
            await receiver.ReplayCapturedDeliveryAsync();
            await Assert.That(receiver.DeliveryAttempts).IsEqualTo(2);
            await Assert.That(receiver.AppliedEventCount).IsEqualTo(1);

            var found = await publisher.ReconcileAsync(
                new SvixReconcileRequest(application.ApplicationReference!, eventId),
                CancellationToken.None);
            await Assert.That(found.Outcome).IsEqualTo(SvixReconciliationOutcome.Found);
            await Assert.That(found.MessageReference).IsEqualTo(first.MessageReference);

            byte[] protectedToken = await File.ReadAllBytesAsync(
                Path.Combine(credentialDirectory.FullName, "svix-auth.credential"));
            await Assert.That(Encoding.UTF8.GetString(protectedToken)).DoesNotContain(platform.SvixAuthToken);
            await Assert.That(Encoding.UTF8.GetString(protectedToken)).DoesNotContain(eventId.ToString("D"));

            Guid outageEventId = Guid.CreateVersion7();
            var outageRequest = publishRequest with
            {
                EventId = outageEventId,
                Payload = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    eventId = outageEventId,
                    eventType = "client_onboarding.accepted"
                }),
                IdempotencyKey = outageEventId.ToString("D")
            };
            await platform.StopSvixAsync();
            var unavailable = await publisher.PublishAsync(outageRequest, CancellationToken.None);
            await Assert.That(unavailable.Outcome).IsEqualTo(SvixPublishOutcome.Ambiguous);
            await platform.StartSvixAsync();

            SvixReconciliationResult recovered = new(SvixReconciliationOutcome.Unavailable, null, null);
            for (int attempt = 0; attempt < 10 && recovered.Outcome == SvixReconciliationOutcome.Unavailable; attempt++)
            {
                await Task.Delay(250);
                recovered = await publisher.ReconcileAsync(
                    new SvixReconcileRequest(application.ApplicationReference!, outageEventId),
                    CancellationToken.None);
            }
            await Assert.That(recovered.Outcome).IsEqualTo(SvixReconciliationOutcome.NotFound);

            SvixPublishResult retried = await publisher.PublishAsync(outageRequest, CancellationToken.None);
            await Assert.That(retried.Outcome).IsEqualTo(SvixPublishOutcome.Created);
            SvixReconciliationResult reconciledRetry = await publisher.ReconcileAsync(
                new SvixReconcileRequest(application.ApplicationReference!, outageEventId),
                CancellationToken.None);
            await Assert.That(reconciledRetry.Outcome).IsEqualTo(SvixReconciliationOutcome.Found);
            await Assert.That(reconciledRetry.MessageReference).IsEqualTo(retried.MessageReference);
        }
        finally
        {
            if (Directory.Exists(stateRoot))
            {
                Directory.Delete(stateRoot, recursive: true);
            }
        }
    }

    private static async Task<EndpointRegistration> CreateEndpointAsync(
        HttpClient httpClient,
        string authToken,
        string applicationReference,
        Uri receiverUrl)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"api/v1/app/{Uri.EscapeDataString(applicationReference)}/endpoint/");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);
        request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new
        {
            url = receiverUrl.AbsoluteUri,
            description = "Control Plane signed delivery contract"
        }));
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using HttpResponseMessage response = await httpClient.SendAsync(request);
        await Assert.That((int)response.StatusCode).IsIn(200, 201);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
        string? endpointReference = document.RootElement.GetProperty("id").GetString();
        await Assert.That(endpointReference).IsNotNullOrWhiteSpace();
        bool urlMatches = document.RootElement.GetProperty("url").GetString() == receiverUrl.AbsoluteUri;
        bool disabled = document.RootElement.GetProperty("disabled").GetBoolean();

        using var secretRequest = new HttpRequestMessage(
            HttpMethod.Get,
            $"api/v1/app/{Uri.EscapeDataString(applicationReference)}/endpoint/{Uri.EscapeDataString(endpointReference!)}/secret/");
        secretRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);
        using HttpResponseMessage secretResponse = await httpClient.SendAsync(secretRequest);
        secretResponse.EnsureSuccessStatusCode();
        using JsonDocument secretDocument = JsonDocument.Parse(
            await secretResponse.Content.ReadAsByteArrayAsync());
        string? secret = secretDocument.RootElement.GetProperty("key").GetString();
        await Assert.That(secret).IsNotNullOrWhiteSpace();
        return new EndpointRegistration(secret!, urlMatches, disabled);
    }

    private static async Task ObserveFirstFailedAttemptAsync(
        HttpClient httpClient,
        string authToken,
        string applicationReference,
        string messageReference,
        EndpointRegistration endpoint,
        Uri receiverUrl)
    {
        for (int poll = 0; poll < 40; poll++)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"api/v1/app/{Uri.EscapeDataString(applicationReference)}/attempt/msg/{Uri.EscapeDataString(messageReference)}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);
            using HttpResponseMessage response = await httpClient.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                using JsonDocument document = JsonDocument.Parse(
                    await response.Content.ReadAsByteArrayAsync());
                JsonElement data = document.RootElement.GetProperty("data");
                if (data.GetArrayLength() > 0)
                {
                    JsonElement attempt = data.EnumerateArray().Last();
                    string providerResponse = attempt.GetProperty("response").GetString() ?? string.Empty;
                    int responseCode = attempt.GetProperty("responseStatusCode").GetInt32();
                    bool urlMatches = endpoint.UrlMatches
                        && attempt.GetProperty("url").GetString() == receiverUrl.AbsoluteUri;
                    Console.WriteLine(
                        $"SVIX_ATTEMPT count={data.GetArrayLength()} category={ClassifyAttempt(providerResponse)} "
                        + $"response_code={responseCode} next_attempt=after_receiver_wait "
                        + $"url_matches={urlMatches} disabled={endpoint.Disabled}");
                    return;
                }
            }

            await Task.Delay(250);
        }

        Console.WriteLine(
            $"SVIX_ATTEMPT count=0 category=none response_code=none next_attempt=unknown "
            + $"url_matches={endpoint.UrlMatches} disabled={endpoint.Disabled}");
    }

    private static string ClassifyAttempt(string providerResponse)
    {
        string value = providerResponse.ToLowerInvariant();
        if (value.Contains("dns", StringComparison.Ordinal)
            || value.Contains("resolve", StringComparison.Ordinal))
        {
            return "dns";
        }

        if (value.Contains("ssrf", StringComparison.Ordinal)
            || value.Contains("blocked", StringComparison.Ordinal)
            || value.Contains("whitelist", StringComparison.Ordinal))
        {
            return "ssrf";
        }

        if (value.Contains("timeout", StringComparison.Ordinal)
            || value.Contains("timed out", StringComparison.Ordinal))
        {
            return "timeout";
        }

        if (value.Contains("connect", StringComparison.Ordinal)
            || value.Contains("tcp", StringComparison.Ordinal))
        {
            return "connect";
        }

        return string.IsNullOrWhiteSpace(value) ? "empty" : "other";
    }

    private sealed record EndpointRegistration(
        string SigningSecret,
        bool UrlMatches,
        bool Disabled);
}

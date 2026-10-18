// ABOUTME: Proves the production Svix adapter against an isolated real self-hosted provider.
// ABOUTME: Covers stable identity, portal access, opaque evidence, outage, and same-process recovery.

using System.Text;
using System.Text.Json;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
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

            string signingSecret = await CreateEndpointAsync(
                httpClient,
                platform.SvixAuthToken,
                application.ApplicationReference!,
                platform.SvixReceiverWebhookUri);
            using var receiverClient = new HttpClient
            {
                BaseAddress = platform.SvixReceiverBaseUri,
                Timeout = TimeSpan.FromSeconds(5)
            };
            using (var signingSecretRequest = new HttpRequestMessage(HttpMethod.Post, "control/signing-secret")
            {
                Content = new ByteArrayContent(Encoding.UTF8.GetBytes(signingSecret))
            })
            {
                using HttpResponseMessage signingSecretResponse = await receiverClient.SendAsync(signingSecretRequest);
                signingSecretResponse.EnsureSuccessStatusCode();
            }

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
            ReceiverSnapshot firstDelivery = await WaitForDeliveryAsync(receiverClient);
            await Assert.That(firstDelivery.DeliveryCount).IsEqualTo(1);
            await Assert.That(firstDelivery.EventId).IsEqualTo(eventId);
            await Assert.That(firstDelivery.BodySha256).IsEqualTo(
                Convert.ToHexString(SHA256.HashData(payload)));

            var duplicate = await publisher.PublishAsync(publishRequest, CancellationToken.None);
            await Assert.That(duplicate.Outcome).IsEqualTo(SvixPublishOutcome.Created);
            await Assert.That(duplicate.MessageReference).IsEqualTo(first.MessageReference);
            await Task.Delay(1_000);
            ReceiverSnapshot afterDuplicate = await ReadReceiverStateAsync(receiverClient);
            await Assert.That(afterDuplicate.DeliveryCount).IsEqualTo(1);
            await Assert.That(afterDuplicate.EventId).IsEqualTo(eventId);
            await Assert.That(afterDuplicate.BodySha256).IsEqualTo(firstDelivery.BodySha256);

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

    private static async Task<string> CreateEndpointAsync(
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
        return secret!;
    }

    private static async Task<ReceiverSnapshot> WaitForDeliveryAsync(HttpClient receiverClient)
    {
        ReceiverSnapshot state = await ReadReceiverStateAsync(receiverClient);
        for (int attempt = 0; attempt < 120 && state.DeliveryCount == 0; attempt++)
        {
            await Task.Delay(250);
            state = await ReadReceiverStateAsync(receiverClient);
        }

        return state;
    }

    private static async Task<ReceiverSnapshot> ReadReceiverStateAsync(HttpClient receiverClient) =>
        await receiverClient.GetFromJsonAsync<ReceiverSnapshot>("control/state")
        ?? throw new InvalidOperationException("The Svix receiver returned no state.");

    private sealed record ReceiverSnapshot(int DeliveryCount, Guid? EventId, string? BodySha256);
}

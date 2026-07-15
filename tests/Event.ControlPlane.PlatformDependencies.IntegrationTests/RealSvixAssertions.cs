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

            var duplicate = await publisher.PublishAsync(publishRequest, CancellationToken.None);
            await Assert.That(duplicate.Outcome).IsEqualTo(SvixPublishOutcome.Created);
            await Assert.That(duplicate.MessageReference).IsEqualTo(first.MessageReference);

            var found = await publisher.ReconcileAsync(
                new SvixReconcileRequest(application.ApplicationReference!, eventId),
                CancellationToken.None);
            await Assert.That(found.Outcome).IsEqualTo(SvixReconciliationOutcome.Found);
            await Assert.That(found.MessageReference).IsEqualTo(first.MessageReference);

            byte[] protectedToken = await File.ReadAllBytesAsync(
                Path.Combine(credentialDirectory.FullName, "svix-auth.credential"));
            await Assert.That(Encoding.UTF8.GetString(protectedToken)).DoesNotContain(platform.SvixAuthToken);
            await Assert.That(Encoding.UTF8.GetString(protectedToken)).DoesNotContain(eventId.ToString("D"));

            await platform.StopSvixAsync();
            var unavailable = await publisher.PublishAsync(
                publishRequest with { EventId = Guid.CreateVersion7(), IdempotencyKey = Guid.CreateVersion7().ToString("D") },
                CancellationToken.None);
            await Assert.That(unavailable.Outcome).IsEqualTo(SvixPublishOutcome.Ambiguous);
            await platform.StartSvixAsync();

            SvixReconciliationResult recovered = new(SvixReconciliationOutcome.Unavailable, null, null);
            for (int attempt = 0; attempt < 10 && recovered.Outcome == SvixReconciliationOutcome.Unavailable; attempt++)
            {
                await Task.Delay(250);
                recovered = await publisher.ReconcileAsync(
                    new SvixReconcileRequest(application.ApplicationReference!, eventId),
                    CancellationToken.None);
            }
            await Assert.That(recovered.Outcome).IsEqualTo(SvixReconciliationOutcome.Found);
        }
        finally
        {
            if (Directory.Exists(stateRoot))
            {
                Directory.Delete(stateRoot, recursive: true);
            }
        }
    }
}

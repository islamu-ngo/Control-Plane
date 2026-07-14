// ABOUTME: Verifies the private Event management transport against the public bounded JSON contract.
// ABOUTME: Proves status and upgrade evidence use the directional key and reject foreign identities.

using System.Net;
using System.Text;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Infrastructure.EventManagement;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class EventManagementClientTests
{
    [Test]
    public async Task GetStatusAsync_ReadsBoundedContractWithDirectionalCredential()
    {
        var now = new DateTimeOffset(2026, 7, 11, 23, 30, 0, TimeSpan.Zero);
        var instanceId = Guid.Parse("01980b25-6400-7000-8000-000000000101");
        var eventInstanceId = Guid.Parse("01980b25-6400-7000-8000-000000000102");
        var instance = RegisteredInstance(instanceId, eventInstanceId, now);
        var handler = new EventContractHandler(instanceId, eventInstanceId, now.UtcDateTime);
        var client = new EventManagementClient(
            new StubHttpClientFactory(new HttpClient(handler)),
            new StubMachineCredentialStore("directional-secret"));

        var result = await client.GetStatusAsync(
            instance,
            Credential(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.EventInstanceId).IsEqualTo(eventInstanceId);
        await Assert.That(result.Value.HealthState).IsEqualTo(InstanceHealthState.Healthy);
        await Assert.That(handler.Paths)
            .IsEquivalentTo([
                "/api/management/instance",
                "/api/management/version",
                "/api/management/health"
            ]);
        await Assert.That(handler.ApiKeys.Distinct()).IsEquivalentTo(["key-id.directional-secret"]);
    }

    [Test]
    public async Task GetUpgradePreflightAsync_PostsBoundedRequestAndMapsEvidence()
    {
        var now = new DateTimeOffset(2026, 7, 12, 0, 30, 0, TimeSpan.Zero);
        var instanceId = Guid.Parse("01980b25-6400-7000-8000-000000000111");
        var eventInstanceId = Guid.Parse("01980b25-6400-7000-8000-000000000112");
        var handler = new EventContractHandler(instanceId, eventInstanceId, now.UtcDateTime);
        var client = new EventManagementClient(
            new StubHttpClientFactory(new HttpClient(handler)),
            new StubMachineCredentialStore("directional-secret"));

        var result = await client.GetUpgradePreflightAsync(
            RegisteredInstance(instanceId, eventInstanceId, now),
            Credential(),
            " 1.3.0 ",
            " 1.0 ",
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.ManagedInstanceId).IsEqualTo(instanceId);
        await Assert.That(result.Value.EventInstanceId).IsEqualTo(eventInstanceId);
        await Assert.That(result.Value.HealthState).IsEqualTo(InstanceHealthState.Healthy);
        await Assert.That(result.Value.Ready).IsTrue();
        await Assert.That(result.Value.Blockers.Count).IsEqualTo(0);
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
        await Assert.That(handler.Requests[0]).IsEqualTo(
            new CapturedRequest(
                "POST",
                "/api/management/upgrade/preflight",
                "key-id.directional-secret",
                "{\"targetEventVersion\":\"1.3.0\",\"targetManagementApiVersion\":\"1.0\"}"));
    }

    [Test]
    public async Task GetUpgradePostflightAsync_PostsBoundedRequestAndMapsBlockers()
    {
        var now = new DateTimeOffset(2026, 7, 12, 0, 45, 0, TimeSpan.Zero);
        var instanceId = Guid.Parse("01980b25-6400-7000-8000-000000000121");
        var eventInstanceId = Guid.Parse("01980b25-6400-7000-8000-000000000122");
        var handler = new EventContractHandler(instanceId, eventInstanceId, now.UtcDateTime);
        var client = new EventManagementClient(
            new StubHttpClientFactory(new HttpClient(handler)),
            new StubMachineCredentialStore("directional-secret"));

        var result = await client.GetUpgradePostflightAsync(
            RegisteredInstance(instanceId, eventInstanceId, now),
            Credential(),
            "1.3.0",
            "1.0",
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Verified).IsFalse();
        await Assert.That(result.Value.Blockers.Single().Code)
            .IsEqualTo("event_version_mismatch");
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
        await Assert.That(handler.Requests[0]).IsEqualTo(
            new CapturedRequest(
                "POST",
                "/api/management/upgrade/postflight",
                "key-id.directional-secret",
                "{\"expectedEventVersion\":\"1.3.0\",\"expectedManagementApiVersion\":\"1.0\"}"));
    }

    [Test]
    public async Task GetUpgradePreflightAsync_RejectsForeignManagedInstanceIdentity()
    {
        var now = new DateTimeOffset(2026, 7, 12, 1, 0, 0, TimeSpan.Zero);
        var instanceId = Guid.Parse("01980b25-6400-7000-8000-000000000131");
        var eventInstanceId = Guid.Parse("01980b25-6400-7000-8000-000000000132");
        var handler = new EventContractHandler(
            Guid.Parse("01980b25-6400-7000-8000-000000000139"),
            eventInstanceId,
            now.UtcDateTime);
        var client = new EventManagementClient(
            new StubHttpClientFactory(new HttpClient(handler)),
            new StubMachineCredentialStore("directional-secret"));

        var result = await client.GetUpgradePreflightAsync(
            RegisteredInstance(instanceId, eventInstanceId, now),
            Credential(),
            "1.3.0",
            "1.0",
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("event_management_identity_mismatch");
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task GetUpgradePreflightAsync_RejectsStaleEchoedTarget()
    {
        var now = new DateTimeOffset(2026, 7, 12, 1, 10, 0, TimeSpan.Zero);
        var instanceId = Guid.Parse("01980b25-6400-7000-8000-000000000151");
        var eventInstanceId = Guid.Parse("01980b25-6400-7000-8000-000000000152");
        var handler = new EventContractHandler(
            instanceId,
            eventInstanceId,
            now.UtcDateTime,
            preflightTargetEventVersion: "1.2.9");
        var client = new EventManagementClient(
            new StubHttpClientFactory(new HttpClient(handler)),
            new StubMachineCredentialStore("directional-secret"));

        var result = await client.GetUpgradePreflightAsync(
            RegisteredInstance(instanceId, eventInstanceId, now),
            Credential(),
            "1.3.0",
            "1.0",
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("event_management_response_invalid");
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task GetUpgradePreflightAsync_RejectsOverlongVersionBeforeTransport()
    {
        var now = new DateTimeOffset(2026, 7, 12, 1, 12, 0, TimeSpan.Zero);
        var instanceId = Guid.Parse("01980b25-6400-7000-8000-000000000161");
        var eventInstanceId = Guid.Parse("01980b25-6400-7000-8000-000000000162");
        var handler = new EventContractHandler(instanceId, eventInstanceId, now.UtcDateTime);
        var client = new EventManagementClient(
            new StubHttpClientFactory(new HttpClient(handler)),
            new StubMachineCredentialStore("directional-secret"));

        await Assert.That(async () => await client.GetUpgradePreflightAsync(
                RegisteredInstance(instanceId, eventInstanceId, now),
                Credential(),
                new string('1', 101),
                "1.0",
                CancellationToken.None))
            .Throws<ArgumentException>();
        await Assert.That(handler.Requests.Count).IsEqualTo(0);
    }

    [Test]
    public async Task GetUpgradePreflightAsync_DoesNotRetryRejectedRequest()
    {
        var now = new DateTimeOffset(2026, 7, 12, 1, 15, 0, TimeSpan.Zero);
        var instanceId = Guid.Parse("01980b25-6400-7000-8000-000000000141");
        var eventInstanceId = Guid.Parse("01980b25-6400-7000-8000-000000000142");
        var handler = new EventContractHandler(
            instanceId,
            eventInstanceId,
            now.UtcDateTime,
            HttpStatusCode.InternalServerError);
        var client = new EventManagementClient(
            new StubHttpClientFactory(new HttpClient(handler)),
            new StubMachineCredentialStore("directional-secret"));

        var result = await client.GetUpgradePreflightAsync(
            RegisteredInstance(instanceId, eventInstanceId, now),
            Credential(),
            "1.3.0",
            "1.0",
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("event_management_request_rejected");
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    private static ManagedEventInstance RegisteredInstance(
        Guid instanceId,
        Guid eventInstanceId,
        DateTimeOffset now)
    {
        var instance = ManagedEventInstance.CreateAdopted(
            instanceId,
            Guid.Parse("01980b25-6400-7000-8000-000000000103"),
            "ISLAMU Event",
            EventDeploymentMode.SingleTenant,
            ManagedEventEnvironment.Production,
            new Uri("https://event.example/"),
            now.AddMinutes(-1));
        instance.Register(
            new Uri("https://event.example/api/management/"),
            eventInstanceId,
            "1.2.3",
            "1.0",
            Guid.Parse("01980b25-6400-7000-8000-000000000104"),
            new string('a', 64),
            now);
        return instance;
    }

    private static EventMachineCredential Credential() =>
        new(
            "key-id",
            new MachineCredentialReference("machine:01980b25640070008000000000000105"));

    private sealed class EventContractHandler(
        Guid managedInstanceId,
        Guid eventInstanceId,
        DateTime observedAt,
        HttpStatusCode responseStatus = HttpStatusCode.OK,
        string preflightTargetEventVersion = "1.3.0") : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public List<string> ApiKeys { get; } = [];
        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            ApiKeys.Add(request.Headers.GetValues("X-Control-Plane-Key").Single());
            Requests.Add(new(
                request.Method.Method,
                request.RequestUri.AbsolutePath,
                request.Headers.GetValues("X-Control-Plane-Key").Single(),
                request.Content is null
                    ? null
                    : await request.Content.ReadAsStringAsync(cancellationToken)));
            var body = request.RequestUri.AbsolutePath switch
            {
                "/api/management/instance" => $$"""
                    {
                      "managedInstanceId": "{{managedInstanceId:D}}",
                      "eventInstanceId": "{{eventInstanceId:D}}",
                      "deploymentMode": "singleTenant",
                      "eventVersion": "1.2.3",
                      "managementApiVersion": "1.0",
                      "registrationState": "Registered",
                      "registeredAt": "{{observedAt:O}}",
                      "eventToControlPlaneCredentialExpiresAt": "{{observedAt.AddDays(90):O}}",
                      "controlPlaneToEventCredentialExpiresAt": "{{observedAt.AddDays(90):O}}"
                    }
                    """,
                "/api/management/version" => """
                    { "eventVersion": "1.2.3", "managementApiVersion": "1.0" }
                    """,
                "/api/management/health" => $$"""
                    { "status": "Healthy", "observedAt": "{{observedAt:O}}" }
                    """,
                "/api/management/upgrade/preflight" => $$"""
                    {
                      "managedInstanceId": "{{managedInstanceId:D}}",
                      "eventInstanceId": "{{eventInstanceId:D}}",
                      "deploymentMode": "singleTenant",
                      "currentEventVersion": "1.2.3",
                      "targetEventVersion": "{{preflightTargetEventVersion}}",
                      "currentManagementApiVersion": "1.0",
                      "targetManagementApiVersion": "1.0",
                      "registrationState": "Registered",
                      "healthStatus": "Healthy",
                      "ready": true,
                      "blockers": [],
                      "observedAt": "{{observedAt:O}}"
                    }
                    """,
                "/api/management/upgrade/postflight" => $$"""
                    {
                      "managedInstanceId": "{{managedInstanceId:D}}",
                      "eventInstanceId": "{{eventInstanceId:D}}",
                      "deploymentMode": "singleTenant",
                      "currentEventVersion": "1.2.3",
                      "expectedEventVersion": "1.3.0",
                      "currentManagementApiVersion": "1.0",
                      "expectedManagementApiVersion": "1.0",
                      "registrationState": "Registered",
                      "healthStatus": "Healthy",
                      "verified": false,
                      "blockers": [
                        {
                          "code": "event_version_mismatch",
                          "message": "The Event runtime version does not match the expected version."
                        }
                      ],
                      "observedAt": "{{observedAt:O}}"
                    }
                    """,
                _ => throw new InvalidOperationException("Unexpected management endpoint.")
            };
            return new HttpResponseMessage(responseStatus)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed record CapturedRequest(
        string Method,
        string Path,
        string ApiKey,
        string? Body);

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubMachineCredentialStore(string secret) : IMachineCredentialStore
    {
        public Task<MachineCredentialReference> StoreAsync(
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TResult> UseAsync<TResult>(
            MachineCredentialReference reference,
            UseCredentialAsync<TResult> useCredential,
            CancellationToken cancellationToken) =>
            useCredential(secret.AsMemory(), cancellationToken);

        public Task<MachineCredentialReference> RotateAsync(
            MachineCredentialReference reference,
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RevokeAsync(
            MachineCredentialReference reference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}

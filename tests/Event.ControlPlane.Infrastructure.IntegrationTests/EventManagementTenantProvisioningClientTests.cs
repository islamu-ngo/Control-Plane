// ABOUTME: Verifies strict private projection of Event-managed tenant capacity and provisioning operations.
// ABOUTME: Proves exact directional-key transport, bounded response parsing, echo checks, and no mutation retry.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Infrastructure.EventManagement;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class EventManagementTenantProvisioningClientTests
{
    private static readonly Guid ManagedInstanceId =
        Guid.Parse("01980b25-6400-7000-8000-000000001001");
    private static readonly Guid EventInstanceId =
        Guid.Parse("01980b25-6400-7000-8000-000000001002");
    private static readonly Guid OperationId =
        Guid.Parse("01980b25-6400-7000-8000-000000001003");
    private static readonly Guid PlanVersionId =
        Guid.Parse("01980b25-6400-7000-8000-000000001004");
    private static readonly DateTimeOffset Now =
        new(2026, 7, 12, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task GetCapabilitiesAsync_MapsAvailableMultiTenantCapacity()
    {
        var handler = new RecordingHandler(_ => (
            HttpStatusCode.OK,
            CapabilitiesBody(
                "multiTenant",
                25,
                8,
                2,
                15,
                true,
                null,
                includeTenantCapabilities: true)));
        var client = Client(handler);

        var result = await client.GetCapabilitiesAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.EventInstanceId).IsEqualTo(EventInstanceId);
        await Assert.That(result.Value.DeploymentMode).IsEqualTo(EventDeploymentMode.MultiTenant);
        await Assert.That(result.Value.TenantProvisioningCapacity!.AvailableSlots).IsEqualTo(15);
        await Assert.That(result.Value.TenantProvisioningCapacity.ProvisioningAvailable).IsTrue();
        await Assert.That(result.Value.Capabilities)
            .Contains(EventManagementCapabilityNames.TenantProvision);
        await AssertExactRequest(handler.Requests.Single(), "GET", "/api/management/capabilities");
    }

    [Test]
    public async Task EvaluateTenantProvisioningPreflightAsync_MapsStrictResolvedEvidence()
    {
        var handler = new RecordingHandler(request => (
            HttpStatusCode.OK,
            PreflightBody(Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(request.Body!))).ToLowerInvariant())));

        var result = await Client(handler).EvaluateTenantProvisioningPreflightAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            ProvisioningRequest(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Ready).IsTrue();
        await Assert.That(result.Value.ManagedInstanceId).IsEqualTo(ManagedInstanceId);
        await Assert.That(result.Value.EventInstanceId).IsEqualTo(EventInstanceId);
        await Assert.That(result.Value.Capacity!.AvailableSlots).IsEqualTo(15);
        await Assert.That(result.Value.ResolvedPlan!.VersionId).IsEqualTo(PlanVersionId);
        await Assert.That(result.Value.AcceptedModules).IsEquivalentTo(["events", "registration"]);
        await Assert.That(result.Value.CorrelationId).IsEqualTo("correlation-001");
        await AssertExactRequest(
            handler.Requests.Single(),
            "POST",
            "/api/management/tenants/preflight");
    }

    [Test]
    public async Task EvaluateTenantProvisioningPreflightAsync_RejectsForeignIdentity()
    {
        var handler = new RecordingHandler(request => (
            HttpStatusCode.OK,
            PreflightBody(
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Body!)))
                    .ToLowerInvariant(),
                managedInstanceId: Guid.CreateVersion7())));

        var result = await Client(handler).EvaluateTenantProvisioningPreflightAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            ProvisioningRequest(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("event_management_response_invalid");
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task GetCapabilitiesAsync_ProjectsSingleTenantBlockerWithoutTenantCapability()
    {
        var handler = new RecordingHandler(_ => (
            HttpStatusCode.OK,
            CapabilitiesBody(
                "singleTenant",
                0,
                1,
                0,
                0,
                false,
                "tenant_provisioning_requires_multi_tenant",
                includeTenantCapabilities: false,
                includeCapacity: false)));
        var client = Client(handler);

        var result = await client.GetCapabilitiesAsync(
            RegisteredInstance(EventDeploymentMode.SingleTenant),
            Credential(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.DeploymentMode).IsEqualTo(EventDeploymentMode.SingleTenant);
        await Assert.That(result.Value.TenantProvisioningCapacity).IsNull();
        await Assert.That(result.Value.Capabilities)
            .DoesNotContain(EventManagementCapabilityNames.TenantProvision);
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    [Test]
    [Arguments(
        "singleTenant",
        1,
        1,
        "tenant_provisioning_requires_multi_tenant",
        EventDeploymentMode.SingleTenant)]
    [Arguments(
        "multiTenant",
        0,
        0,
        "tenant_provisioning_capacity_not_configured",
        EventDeploymentMode.MultiTenant)]
    public async Task GetCapabilitiesAsync_RejectsCapacityOutsideEligibleMultiTenantCeiling(
        string deploymentMode,
        int maximumTenants,
        int activeTenants,
        string blockerCode,
        EventDeploymentMode expectedMode)
    {
        var handler = new RecordingHandler(_ => (
            HttpStatusCode.OK,
            CapabilitiesBody(
                deploymentMode,
                maximumTenants,
                activeTenants,
                0,
                0,
                false,
                blockerCode,
                includeTenantCapabilities: false)));

        var result = await Client(handler).GetCapabilitiesAsync(
            RegisteredInstance(expectedMode),
            Credential(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("event_management_response_invalid");
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ProvisionTenantAsync_PostsCanonicalBoundedRequestAndMapsPendingOperation()
    {
        var handler = new RecordingHandler(request => (
            HttpStatusCode.Accepted,
            PendingOperationBody(OperationId, "correlation-001")));
        var client = Client(handler);

        var result = await client.ProvisionTenantAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            ProvisioningRequest(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.OperationId).IsEqualTo(OperationId);
        await Assert.That(result.Value.ExternalCustomerReference).IsEqualTo("customer-001");
        await Assert.That(result.Value.TenantSlug).IsEqualTo("example-tenant");
        await Assert.That(result.Value.Status).IsEqualTo(EventTenantProvisioningStatus.Pending);
        await Assert.That(result.Value.CorrelationId).IsEqualTo("correlation-001");
        await AssertExactRequest(
            handler.Requests.Single(),
            "POST",
            "/api/management/tenants/provision");
        using JsonDocument body = JsonDocument.Parse(handler.Requests.Single().Body!);
        JsonElement root = body.RootElement;
        await Assert.That(root.GetProperty("schemaVersion").GetInt32()).IsEqualTo(1);
        await Assert.That(root.GetProperty("externalRequestId").GetString()).IsEqualTo("request-001");
        await Assert.That(root.GetProperty("tenantSlug").GetString()).IsEqualTo("example-tenant");
        await Assert.That(root.GetProperty("approvedModules")[0].GetString()).IsEqualTo("events");
        await Assert.That(root.GetProperty("plan").GetProperty("versionId").GetGuid())
            .IsEqualTo(PlanVersionId);
        await Assert.That(root.GetProperty("administrator").GetProperty("invitation")
            .GetProperty("email").GetString()).IsEqualTo("admin@example.com");
        await Assert.That(root.GetProperty("initialSettings")[0].GetProperty("jsonValue").GetString())
            .IsEqualTo("true");
    }

    [Test]
    public async Task GetTenantProvisioningOperationAsync_MapsSafeResultReferences()
    {
        Guid tenantId = Guid.Parse("01980b25-6400-7000-8000-000000001011");
        Guid administratorId = Guid.Parse("01980b25-6400-7000-8000-000000001012");
        var handler = new RecordingHandler(_ => (
            HttpStatusCode.OK,
            SucceededOperationBody(OperationId, tenantId, administratorId)));
        var client = Client(handler);

        var result = await client.GetTenantProvisioningOperationAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            OperationId,
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Status).IsEqualTo(EventTenantProvisioningStatus.Succeeded);
        await Assert.That(result.Value.TenantId).IsEqualTo(tenantId);
        await Assert.That(result.Value.TenantAdministratorUserId).IsEqualTo(administratorId);
        await AssertExactRequest(
            handler.Requests.Single(),
            "GET",
            $"/api/management/tenant-provisioning/{OperationId:D}");
    }

    [Test]
    public async Task CancelTenantProvisioningOperationAsync_PostsWithoutBodyAndMapsCancellation()
    {
        var handler = new RecordingHandler(_ => (
            HttpStatusCode.OK,
            CancelledOperationBody(OperationId)));
        var client = Client(handler);

        var result = await client.CancelTenantProvisioningOperationAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            OperationId,
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Status).IsEqualTo(EventTenantProvisioningStatus.Cancelled);
        await Assert.That(result.Value.CanCancel).IsFalse();
        CapturedRequest request = handler.Requests.Single();
        await AssertExactRequest(
            request,
            "POST",
            $"/api/management/tenant-provisioning/{OperationId:D}/cancel");
        await Assert.That(request.Body).IsNull();
    }

    [Test]
    public async Task ProvisionTenantAsync_RejectsCorrelationEchoMismatch()
    {
        var handler = new RecordingHandler(_ => (
            HttpStatusCode.Accepted,
            PendingOperationBody(OperationId, "foreign-correlation")));
        var client = Client(handler);

        var result = await client.ProvisionTenantAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            ProvisioningRequest(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("event_management_response_invalid");
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task GetTenantProvisioningOperationAsync_RejectsOperationIdMismatch()
    {
        Guid foreignOperationId = Guid.Parse("01980b25-6400-7000-8000-000000001099");
        var handler = new RecordingHandler(_ => (
            HttpStatusCode.OK,
            PendingOperationBody(foreignOperationId, "correlation-001")));
        var client = Client(handler);

        var result = await client.GetTenantProvisioningOperationAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            OperationId,
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("event_management_response_invalid");
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task GetCapabilitiesAsync_RejectsMalformedJson()
    {
        var handler = new RecordingHandler(_ => (HttpStatusCode.OK, "{"));
        var client = Client(handler);

        var result = await client.GetCapabilitiesAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task GetCapabilitiesAsync_RejectsUnknownJsonMember()
    {
        string body = CapabilitiesBody(
            "multiTenant",
            10,
            2,
            1,
            7,
            true,
            null,
            includeTenantCapabilities: true);
        body = body[..^1] + ",\"unexpected\":true}";
        var handler = new RecordingHandler(_ => (HttpStatusCode.OK, body));
        var client = Client(handler);

        var result = await client.GetCapabilitiesAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task GetCapabilitiesAsync_RejectsResponseLargerThan64KiB()
    {
        string body = "{\"padding\":\"" + new string('x', (64 * 1024) + 1) + "\"}";
        var handler = new RecordingHandler(_ => (HttpStatusCode.OK, body));
        var client = Client(handler);

        var result = await client.GetCapabilitiesAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(handler.Requests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Mutations_DoNotRetryRejectedDispatch()
    {
        var provisionHandler = new RecordingHandler(_ => (HttpStatusCode.InternalServerError, "{}"));
        var cancelHandler = new RecordingHandler(_ => (HttpStatusCode.InternalServerError, "{}"));

        var provisionResult = await Client(provisionHandler).ProvisionTenantAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            ProvisioningRequest(),
            CancellationToken.None);
        var cancelResult = await Client(cancelHandler).CancelTenantProvisioningOperationAsync(
            RegisteredInstance(EventDeploymentMode.MultiTenant),
            Credential(),
            OperationId,
            CancellationToken.None);

        await Assert.That(provisionResult.IsSuccess).IsFalse();
        await Assert.That(cancelResult.IsSuccess).IsFalse();
        await Assert.That(provisionHandler.Requests.Count).IsEqualTo(1);
        await Assert.That(cancelHandler.Requests.Count).IsEqualTo(1);
    }

    private static EventManagementClient Client(RecordingHandler handler) =>
        new(
            new StubHttpClientFactory(new HttpClient(handler)),
            new StubMachineCredentialStore("directional-secret"));

    private static ManagedEventInstance RegisteredInstance(EventDeploymentMode mode)
    {
        var instance = ManagedEventInstance.CreateAdopted(
            ManagedInstanceId,
            Guid.Parse("01980b25-6400-7000-8000-000000001020"),
            "ISLAMU Event",
            mode,
            ManagedEventEnvironment.Production,
            new Uri("https://event.example/"),
            Now.AddMinutes(-1));
        instance.Register(
            new Uri("https://event.example/api/management/"),
            EventInstanceId,
            "1.2.3",
            "1.0",
            Guid.Parse("01980b25-6400-7000-8000-000000001021"),
            new string('a', 64),
            Now);
        return instance;
    }

    private static EventMachineCredential Credential() =>
        new(
            "key-id",
            new MachineCredentialReference("machine:01980b25640070008000000000001022"));

    private static EventTenantProvisioningRequest ProvisioningRequest() =>
        new(
            " request-001 ",
            " customer-001 ",
            " Example Tenant ",
            "example-tenant",
            new EventTenantAdministrator(
                null,
                new EventTenantAdministratorInvitation(
                    "ADMIN@example.com",
                    "Ada",
                    "Lovelace",
                    "Tenant Admin")),
            new EventTenantPlan(
                "standard",
                PlanVersionId,
                [new("users", 50), new("events", 10)]),
            ["registration", "events"],
            new EventTenantDomainIntent("example-tenant", null),
            new EventTenantBrandingIntent("Example Tenant", null, null, null),
            [new("registration.enabled", " true ")],
            new EventTenantProvisioningCallback("correlation-001", "callback-001"));

    private static async Task AssertExactRequest(
        CapturedRequest request,
        string method,
        string path)
    {
        await Assert.That(request.Method).IsEqualTo(method);
        await Assert.That(request.Path).IsEqualTo(path);
        await Assert.That(request.ApiKey).IsEqualTo("key-id.directional-secret");
    }

    private static string CapabilitiesBody(
        string deploymentMode,
        int maximumTenants,
        int activeTenants,
        int reservedOperations,
        int availableSlots,
        bool provisioningAvailable,
        string? blockerCode,
        bool includeTenantCapabilities,
        bool includeCapacity = true)
    {
        string[] capabilities = includeTenantCapabilities
            ?
            [
                "instance.registration",
                "instance.read",
                "instance.health.read",
                "instance.version.read",
                "instance.upgrade.preflight",
                "instance.upgrade.postflight",
                "credentials.directional",
                "tenant.provision",
                "tenant.provision.status",
                "tenant.provision.cancel"
            ]
            :
            [
                "instance.registration",
                "instance.read",
                "instance.health.read",
                "instance.version.read",
                "instance.upgrade.preflight",
                "instance.upgrade.postflight",
                "credentials.directional"
            ];
        object? capacity = includeCapacity
            ? new
            {
                maximumTenants,
                activeTenants,
                reservedOperations,
                availableSlots,
                provisioningAvailable,
                blockerCode
            }
            : null;
        return JsonSerializer.Serialize(new
        {
            managedModeEnabled = true,
            managementApiVersion = "1.0",
            eventVersion = "1.2.3",
            deploymentMode,
            eventInstanceId = EventInstanceId,
            registrationState = "Registered",
            capabilities,
            tenantProvisioningCapacity = capacity
        });
    }

    private static string PendingOperationBody(Guid operationId, string? correlationId) =>
        OperationBody(
            operationId,
            "Pending",
            null,
            null,
            null,
            correlationId,
            true,
            null,
            null,
            null,
            null);

    private static string PreflightBody(string normalizedRequestHash, Guid? managedInstanceId = null) =>
        JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            managementApiVersion = "1.0",
            eventVersion = "1.2.3",
            managedInstanceId = managedInstanceId ?? ManagedInstanceId,
            eventInstanceId = EventInstanceId,
            registrationState = "Registered",
            deploymentMode = "multiTenant",
            normalizedRequestHash,
            tenantSlug = "example-tenant",
            ready = true,
            requiresSchedulingRevalidation = true,
            blockers = Array.Empty<object>(),
            capacity = new
            {
                maximumTenants = 25,
                activeTenants = 8,
                reservedOperations = 2,
                availableSlots = 15,
                provisioningAvailable = true,
                blockerCode = (string?)null
            },
            resolvedPlan = new
            {
                key = "standard",
                versionId = PlanVersionId,
                quotas = new[]
                {
                    new { key = "events", limit = 10L },
                    new { key = "users", limit = 50L }
                }
            },
            acceptedModules = new[] { "events", "registration" },
            acceptedDomain = new { subdomain = "example-tenant", customDomain = (string?)null },
            acceptedBranding = new
            {
                displayName = "Example Tenant",
                logoUrl = (string?)null,
                faviconUrl = (string?)null,
                customCssUrl = (string?)null
            },
            acceptedSettings = new[]
            {
                new { key = "registration.enabled", jsonValue = "true", isLocked = false }
            },
            correlationId = "correlation-001",
            assessedAt = Now
        });

    private static string SucceededOperationBody(
        Guid operationId,
        Guid tenantId,
        Guid administratorId) =>
        OperationBody(
            operationId,
            "Succeeded",
            tenantId,
            administratorId,
            null,
            "correlation-001",
            false,
            Now.AddSeconds(1),
            Now.AddSeconds(2),
            null,
            null);

    private static string CancelledOperationBody(Guid operationId) =>
        OperationBody(
            operationId,
            "Cancelled",
            null,
            null,
            null,
            "correlation-001",
            false,
            null,
            null,
            null,
            Now.AddSeconds(1));

    private static string OperationBody(
        Guid operationId,
        string status,
        Guid? tenantId,
        Guid? administratorId,
        string? failureCode,
        string? correlationId,
        bool canCancel,
        DateTimeOffset? startedAt,
        DateTimeOffset? completedAt,
        DateTimeOffset? failedAt,
        DateTimeOffset? cancelledAt) =>
        $$"""
        {
          "operationId": "{{operationId:D}}",
          "externalRequestId": "request-001",
          "externalCustomerReference": "customer-001",
          "tenantSlug": "example-tenant",
          "status": "{{status}}",
          "tenantId": {{Json(tenantId)}},
          "tenantAdministratorUserId": {{Json(administratorId)}},
          "failureCode": {{Json(failureCode)}},
          "correlationId": {{Json(correlationId)}},
          "canCancel": {{canCancel.ToString().ToLowerInvariant()}},
          "createdAt": "{{Now:O}}",
          "startedAt": {{Json(startedAt)}},
          "completedAt": {{Json(completedAt)}},
          "failedAt": {{Json(failedAt)}},
          "cancelledAt": {{Json(cancelledAt)}}
        }
        """;

    private static string Json(Guid? value) =>
        value is null ? "null" : $"\"{value:D}\"";

    private static string Json(DateTimeOffset? value) =>
        value is null ? "null" : $"\"{value:O}\"";

    private static string Json(string? value) =>
        value is null ? "null" : $"\"{value}\"";

    private sealed record CapturedRequest(
        string Method,
        string Path,
        string ApiKey,
        string? Body);

    private sealed class RecordingHandler(
        Func<CapturedRequest, (HttpStatusCode Status, string Body)> responder)
        : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var captured = new CapturedRequest(
                request.Method.Method,
                request.RequestUri!.AbsolutePath,
                request.Headers.GetValues("X-Control-Plane-Key").Single(),
                request.Content is null
                    ? null
                    : await request.Content.ReadAsStringAsync(cancellationToken));
            Requests.Add(captured);
            var response = responder(captured);
            return new HttpResponseMessage(response.Status)
            {
                Content = new StringContent(response.Body, Encoding.UTF8, "application/json")
            };
        }
    }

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

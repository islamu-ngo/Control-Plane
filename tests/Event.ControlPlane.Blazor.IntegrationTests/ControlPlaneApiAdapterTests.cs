// ABOUTME: Exercises the private generated client through the fleet adapter's real HTTP boundary.
// ABOUTME: Locks strict string enums, safe failure mapping, and caller-cancellation behavior.

using System.Net;
using System.Reflection;
using System.Text;
using Event.ControlPlane.Blazor.Api;
using Event.ControlPlane.Blazor.Services;
using Event.ControlPlane.Client.Contracts;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.Blazor.IntegrationTests;

public sealed class ControlPlaneApiAdapterTests
{
    [Arguments(HttpStatusCode.BadRequest, ControlPlaneResultKind.ValidationFailed)]
    [Arguments(HttpStatusCode.Unauthorized, ControlPlaneResultKind.Unauthenticated)]
    [Arguments(HttpStatusCode.Forbidden, ControlPlaneResultKind.Forbidden)]
    [Arguments(HttpStatusCode.NotFound, ControlPlaneResultKind.NotFound)]
    [Arguments(HttpStatusCode.Conflict, ControlPlaneResultKind.Conflict)]
    [Arguments(HttpStatusCode.TooManyRequests, ControlPlaneResultKind.RateLimited)]
    [Arguments(HttpStatusCode.ServiceUnavailable, ControlPlaneResultKind.Unavailable)]
    [Test]
    public async Task GetContextAsync_MapsHttpStatusToSafeResult(
        HttpStatusCode status,
        ControlPlaneResultKind expectedKind)
    {
        var adapter = CreateAdapter(new ResponseHandler(status));

        var result = await adapter.GetContextAsync();

        await Assert.That(result.Kind).IsEqualTo(expectedKind);
        await Assert.That(result.Problem?.StatusCode).IsEqualTo((int)status);
    }

    [Test]
    public async Task GetContextAsync_DeserializesStrictStringEnumAndHal()
    {
        var adapter = CreateAdapter(new PartnerContextHandler());

        var result = await adapter.GetContextAsync();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Partner!.Status).IsEqualTo(ControlPlaneAccountStatus.Active);
        await Assert.That(ControlPlaneHal.HasLink(
            result.Value.Links,
            ControlPlaneLinkRelations.Current,
            "GET",
            "/api/partners/current")).IsTrue();
    }

    [Test]
    public async Task GetContextAsync_PreservesDuplicateCaseRelationsForFailClosedValidation()
    {
        var adapter = CreateAdapter(new DuplicateRelationPartnerContextHandler());

        var result = await adapter.GetContextAsync();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(ControlPlaneHal.HasLink(
            result.Value!.Links,
            ControlPlaneLinkRelations.Current,
            "GET",
            "/api/partners/current")).IsFalse();
    }

    [Test]
    public async Task GetContextAsync_RejectsExactDuplicateJsonRelationKey()
    {
        var adapter = CreateAdapter(new ExactDuplicateRelationPartnerContextHandler());

        var result = await adapter.GetContextAsync();

        await Assert.That(result.Kind).IsEqualTo(ControlPlaneResultKind.Failed);
        await Assert.That(result.Value).IsNull();
    }

    [Test]
    public async Task GetContextAsync_PreservesTemplatedHalFlagThroughAdapter()
    {
        var adapter = CreateAdapter(new TemplatedRelationPartnerContextHandler());

        var result = await adapter.GetContextAsync();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(ControlPlaneHal.HasLink(
            result.Value!.Links,
            ControlPlaneLinkRelations.ProjectEnvironments,
            "GET",
            "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/projects/{projectUuid}/environments",
            templated: true)).IsTrue();
    }

    [Arguments("null")]
    [Arguments("{ \"href\": \"\", \"method\": \"POST\" }")]
    [Arguments("{ \"href\": \"   \", \"method\": \"POST\" }")]
    [Test]
    public async Task GetContextAsync_InvalidCaseVariantDuplicateFailsTheWholeLinkSetClosed(
        string invalidLinkJson)
    {
        var adapter = CreateAdapter(new InvalidDuplicateRelationPartnerContextHandler(invalidLinkJson));

        var result = await adapter.GetContextAsync();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Links).IsEmpty();
        await Assert.That(ControlPlaneHal.HasLink(
            result.Value.Links,
            ControlPlaneLinkRelations.Archive,
            "POST",
            "/api/customers/01980b25-6400-7000-8000-000000000502/archive")).IsFalse();
    }

    [Test]
    public async Task GetContextAsync_CallerCancellationPropagates()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(25));
        var adapter = CreateAdapter(new BlockingHandler(), TimeSpan.FromSeconds(5));
        OperationCanceledException? failure = null;

        try
        {
            await adapter.GetContextAsync(cancellation.Token);
        }
        catch (OperationCanceledException exception)
        {
            failure = exception;
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(cancellation.IsCancellationRequested).IsTrue();
    }

    [Test]
    public async Task GetContextAsync_HttpClientTimeoutReturnsUnavailable()
    {
        var adapter = CreateAdapter(new BlockingHandler(), TimeSpan.FromMilliseconds(25));

        var result = await adapter.GetContextAsync(CancellationToken.None);

        await Assert.That(result.Kind).IsEqualTo(ControlPlaneResultKind.Unavailable);
        await Assert.That(result.Problem?.Code).IsEqualTo("control_plane_api_unavailable");
    }

    [Test]
    public async Task GetContextAsync_HttpRequestFailureReturnsUnavailable()
    {
        var adapter = CreateAdapter(new ThrowingHandler());

        var result = await adapter.GetContextAsync();

        await Assert.That(result.Kind).IsEqualTo(ControlPlaneResultKind.Unavailable);
        await Assert.That(result.Problem?.Message).DoesNotContain("private-provider-detail");
    }

    [Test]
    public async Task GetLatestOperationAsync_UsesGeneratedRouteAndMapsTerminalOperation()
    {
        var deploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000611");
        var operationId = Guid.Parse("01980b25-6400-7000-8000-000000000612");
        var handler = new LatestDeploymentOperationHandler(deploymentId, operationId);
        var adapter = CreateAdapter(handler);

        var result = await adapter.GetLatestOperationAsync(deploymentId);

        await Assert.That(handler.RequestedPath)
            .IsEqualTo($"/api/event-deployments/{deploymentId:D}/operations/latest");
        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Id).IsEqualTo(operationId);
        await Assert.That(result.Value.DeploymentId).IsEqualTo(deploymentId);
        await Assert.That(result.Value.ManagedEventInstanceId).IsNull();
        await Assert.That(result.Value.Kind)
            .IsEqualTo(ControlPlaneProvisioningOperationKind.Provision);
        await Assert.That(result.Value.Status)
            .IsEqualTo(ControlPlaneProvisioningOperationStatus.Cancelled);
        await Assert.That(ControlPlaneHal.HasLink(
            result.Value.Links,
            ControlPlaneLinkRelations.Self,
            "GET",
            $"/api/operations/{operationId:D}")).IsTrue();
    }

    [Test]
    public async Task WebhookPublicationAsync_MapsSafeEvidenceAndExactHalTargets()
    {
        var publicationId = Guid.Parse("01980b25-6400-7000-8000-000000000621");
        var handler = new WebhookPublicationHandler(publicationId);
        var service = (Event.ControlPlane.Client.Services.IControlPlaneWebhookPublicationService)
            CreateAdapter(handler);

        var result = await service.GetAsync(publicationId);

        await Assert.That(handler.RequestedPath)
            .IsEqualTo($"/api/webhooks/publications/{publicationId:D}");
        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Status)
            .IsEqualTo(ControlPlaneWebhookPublicationStatus.DeadLettered);
        await Assert.That(result.Value.PayloadHash)
            .IsEqualTo("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef");
        await Assert.That(ControlPlaneHal.HasLink(
            result.Value,
            ControlPlanePageHalTargets.WebhookPublication(
                publicationId,
                ControlPlaneLinkRelations.Retry)!)).IsTrue();
        await Assert.That(ControlPlaneHal.HasLink(
            result.Value,
            ControlPlanePageHalTargets.WebhookPublication(
                publicationId,
                ControlPlaneLinkRelations.Resolve)!)).IsTrue();
        string[] publicProperties = typeof(ControlPlaneWebhookPublication)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();
        await Assert.That(publicProperties).DoesNotContain("CanonicalPayload");
        await Assert.That(publicProperties).DoesNotContain("ProviderApplicationReference");
        await Assert.That(publicProperties).DoesNotContain("ProviderEndpoint");
    }

    [Test]
    public async Task DeploymentSpecification_RetainedAuthorityMapsExactGeneratedRequestContract()
    {
        const string authorityReference = "secret://retained-authority/adapter-canary";
        var specification = RetainedSpecification(authorityReference);
        MethodInfo mapper = typeof(FleetControlPlaneApiAdapter).GetMethod(
            "MapSpecification",
            BindingFlags.NonPublic | BindingFlags.Static,
            null,
            [typeof(ControlPlaneDeploymentSpecification)],
            null)!;

        var request = (EventDeploymentSpecificationRequest)mapper.Invoke(null, [specification])!;

        await Assert.That(request.LocationPrivacyErasureDurabilityMode)
            .IsEqualTo(LocationPrivacyErasureDurabilityMode.RetainedAuthority);
        await Assert.That(request.Secrets!.LocationPrivacyAuthority).IsEqualTo(authorityReference);
    }

    [Test]
    public async Task DeploymentSpecification_ResponseMapsRetainedModeWithoutAuthorityValue()
    {
        var response = new EventDeploymentSpecification
        {
            SchemaVersion = 3,
            EventDeploymentMode = EventDeploymentMode.SingleTenant,
            InfrastructurePlacement = InfrastructurePlacement.DedicatedServer,
            ReleaseChannel = EventReleaseChannel.Stable,
            EventVersion = "1.0.0",
            Domains = new EventDomainSettings
            {
                PublicBaseUri = new Uri("https://event.invalid"),
                TenantHostname = "event.invalid"
            },
            TargetServerUuid = "server-uuid",
            ResourceProfile = EventResourceProfile.Standard,
            Identity = new EventIdentitySettings { Mode = EventKeycloakMode.Managed },
            Storage = new EventStorageSettings { Mode = EventStorageMode.LocalPersistent },
            Email = new EventEmailSettings { Mode = EventEmailMode.Disabled },
            BackupProfile = EventBackupProfile.Standard7Days,
            Secrets = new EventSecretReferences
            {
                DatabaseCredentials = "configured",
                SetupToken = "configured",
                KeycloakClientSecret = "configured"
            },
            LocationPrivacyErasureDurabilityMode =
                LocationPrivacyErasureDurabilityMode.RetainedAuthority
        };
        MethodInfo mapper = typeof(FleetControlPlaneApiAdapter).GetMethod(
            "MapSpecification",
            BindingFlags.NonPublic | BindingFlags.Static,
            null,
            [typeof(EventDeploymentSpecification)],
            null)!;

        var specification = (ControlPlaneDeploymentSpecification)mapper.Invoke(null, [response])!;

        await Assert.That(specification.LocationPrivacyErasureDurabilityMode)
            .IsEqualTo(ControlPlaneLocationPrivacyErasureDurabilityMode.RetainedAuthority);
        await Assert.That(specification.Secrets.LocationPrivacyAuthority).IsNull();
        await Assert.That(typeof(EventSecretReferences).GetProperty("LocationPrivacyAuthority")).IsNull();
    }

    private static ControlPlaneDeploymentSpecification RetainedSpecification(
        string authorityReference) =>
        new(
            3,
            ControlPlaneEventDeploymentMode.SingleTenant,
            ControlPlaneInfrastructurePlacement.DedicatedServer,
            ControlPlaneReleaseChannel.Stable,
            "1.0.0",
            new Uri("https://event.invalid"),
            "event.invalid",
            null,
            "server-uuid",
            null,
            ControlPlaneResourceProfile.Standard,
            ControlPlaneKeycloakMode.Managed,
            null,
            null,
            ControlPlaneStorageMode.LocalPersistent,
            null,
            ControlPlaneEmailMode.Disabled,
            null,
            null,
            ControlPlaneBackupProfile.Standard7Days,
            new ControlPlaneSecretReferences(
                "secret://deployment/database",
                "secret://deployment/setup",
                "secret://deployment/client",
                "secret://deployment/keycloak-admin",
                "secret://deployment/keycloak-database",
                null,
                null,
                null,
                authorityReference),
            ControlPlaneLocationPrivacyErasureDurabilityMode.RetainedAuthority);

    private static FleetControlPlaneApiAdapter CreateAdapter(
        HttpMessageHandler handler,
        TimeSpan? timeout = null)
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.test/"),
            Timeout = timeout ?? TimeSpan.FromSeconds(5)
        };
        return new FleetControlPlaneApiAdapter(
            new ControlPlaneApiClient(httpClient),
            NullLogger<FleetControlPlaneApiAdapter>.Instance);
    }

    private sealed class ResponseHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(
                    """{"title":"safe failure","detail":"safe failure"}""",
                    Encoding.UTF8,
                    "application/problem+json")
            });
    }

    private sealed class PartnerContextHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "partner": {
                        "id": "01980ae1-0800-7000-8000-000000000001",
                        "displayName": "Official Hosting Partner",
                        "status": "active",
                        "revision": 1,
                        "capacityPolicy": {
                          "maximumActiveCustomers": 100,
                          "maximumManagedInstancesPerCustomer": 20,
                          "maximumActiveOperations": 50,
                          "maximumActiveOnboardingPerCustomer": 20,
                          "maximumProviderProfilesPerCustomer": 20,
                          "maximumActiveOperationsPerDeployment": 1
                        },
                        "createdAt": "2026-07-11T20:00:00Z",
                        "updatedAt": "2026-07-11T20:00:00Z"
                      },
                      "_links": {
                        "self": { "href": "/api/partners", "method": "GET" },
                        "current": { "href": "/api/partners/current", "method": "GET" }
                      }
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            });
    }

    private sealed class BlockingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class DuplicateRelationPartnerContextHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "partner": null,
                      "_links": {
                        "current": { "href": "/api/partners/current", "method": "GET" },
                        "CURRENT": { "href": "/api/partners/current", "method": "GET" }
                      }
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            });
    }

    private sealed class InvalidDuplicateRelationPartnerContextHandler(
        string invalidLinkJson) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""
                    {
                      "partner": null,
                      "_links": {
                        "archive": { "href": "/api/customers/01980b25-6400-7000-8000-000000000502/archive", "method": "POST" },
                        "ARCHIVE": {{invalidLinkJson}}
                      }
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            });
    }

    private sealed class ExactDuplicateRelationPartnerContextHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "partner": null,
                      "_links": {
                        "current": { "href": "/api/partners/current", "method": "GET" },
                        "current": { "href": "/api/partners/current", "method": "POST" }
                      }
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            });
    }

    private sealed class TemplatedRelationPartnerContextHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "partner": null,
                      "_links": {
                        "project-environments": {
                          "href": "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/projects/{projectUuid}/environments",
                          "method": "GET",
                          "templated": true
                        }
                      }
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            });
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            throw new HttpRequestException("private-provider-detail");
    }

    private sealed class LatestDeploymentOperationHandler(Guid deploymentId, Guid operationId)
        : HttpMessageHandler
    {
        public string? RequestedPath { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestedPath = request.RequestUri?.AbsolutePath;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""
                    {
                      "id": "{{operationId:D}}",
                      "deploymentId": "{{deploymentId:D}}",
                      "managedEventInstanceId": null,
                      "clientOnboardingOrderId": null,
                      "kind": "provision",
                      "status": "cancelled",
                      "desiredStateVersion": 7,
                      "approvedRevision": 7,
                      "specificationHash": "specification-hash",
                      "desiredStateHash": "desired-state-hash",
                      "observedStateHash": null,
                      "currentStep": "cancelled",
                      "reconciliationStatus": "notStarted",
                      "nextAttemptAt": null,
                      "cancellationRequestedAt": "2026-07-19T12:00:00Z",
                      "terminalErrorCode": null,
                      "createdAt": "2026-07-19T11:00:00Z",
                      "updatedAt": "2026-07-19T12:00:00Z",
                      "completedAt": "2026-07-19T12:00:00Z",
                      "attempts": [],
                      "_links": {
                        "self": {
                          "href": "/api/operations/{{operationId:D}}",
                          "method": "GET"
                        }
                      }
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            });
        }
    }

    private sealed class WebhookPublicationHandler(Guid publicationId) : HttpMessageHandler
    {
        public string? RequestedPath { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestedPath = request.RequestUri?.AbsolutePath;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""
                    {
                      "id": "{{publicationId:D}}",
                      "partnerAccountId": "01980b25-6400-7000-8000-000000000622",
                      "customerAccountId": "01980b25-6400-7000-8000-000000000623",
                      "ownerType": "customer",
                      "ownerId": "01980b25-6400-7000-8000-000000000623",
                      "eventType": "deployment.failed",
                      "schemaVersion": 1,
                      "payloadHash": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
                      "payloadLength": 128,
                      "status": "deadLettered",
                      "attemptCount": 8,
                      "occurredAt": "2026-07-18T10:00:00Z",
                      "createdAt": "2026-07-18T10:00:00Z",
                      "lastAttemptAt": "2026-07-19T10:00:00Z",
                      "nextAttemptAt": null,
                      "failureCode": "provider-unavailable",
                      "publishedAt": null,
                      "deadLetteredAt": "2026-07-19T10:00:00Z",
                      "resolvedByOperatorAccountId": null,
                      "resolutionReason": null,
                      "resolvedAt": null,
                      "payloadPurgedAt": null,
                      "canonicalPayload": "private-bytes",
                      "providerApplicationReference": "private-provider-ref",
                      "providerEndpoint": "https://provider.invalid/private",
                      "_links": {
                        "retry": {
                          "href": "/api/webhooks/publications/{{publicationId:D}}/retry",
                          "method": "POST"
                        },
                        "resolve": {
                          "href": "/api/webhooks/publications/{{publicationId:D}}/resolve",
                          "method": "POST"
                        }
                      }
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            });
        }
    }
}

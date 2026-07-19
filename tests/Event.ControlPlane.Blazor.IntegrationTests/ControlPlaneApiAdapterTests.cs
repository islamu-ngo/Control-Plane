// ABOUTME: Exercises the private generated client through the fleet adapter's real HTTP boundary.
// ABOUTME: Locks strict string enums, safe failure mapping, and caller-cancellation behavior.

using System.Net;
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
}

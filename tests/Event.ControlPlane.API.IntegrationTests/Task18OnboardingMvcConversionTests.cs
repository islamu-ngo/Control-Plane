// ABOUTME: Verifies Task 18 MVC route, policy, idempotency, failure, and hosted-worker parity.
// ABOUTME: Proves fourteen actions replace four mapping calls without weakening replay or Svix failures.

using System.Reflection;
using System.Security.Cryptography;
using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Onboarding;
using Event.ControlPlane.API.Operations;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.API.Support;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Webhooks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class Task18OnboardingMvcConversionTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Test]
    public async Task Controllers_ExposeTheExactFourteenActionContract()
    {
        var expected = new Dictionary<string, (string Method, string Name, string Policy)>(StringComparer.Ordinal)
        {
            ["/api/operations/{operationId:guid}"] = ("GET", "GetProvisioningOperation", ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy),
            ["/api/operations/{operationId:guid}/cancel"] = ("POST", "CancelProvisioningOperation", ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy),
            ["/api/client-onboarding/preview"] = ("POST", "PreviewClientOnboarding", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy),
            ["/api/client-onboarding"] = ("POST", "CreateClientOnboarding", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy),
            ["/api/client-onboarding/{onboardingOrderId:guid}"] = ("GET", "GetClientOnboarding", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy),
            ["/api/client-onboarding/{onboardingOrderId:guid}/events"] = ("GET", "GetClientOnboardingEvents", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy),
            ["/api/client-onboarding/{onboardingOrderId:guid}/operation"] = ("GET", "GetClientOnboardingOperation", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy),
            ["/api/client-onboarding/{onboardingOrderId:guid}/approve"] = ("POST", "ApproveClientOnboarding", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy),
            ["/api/client-onboarding/{onboardingOrderId:guid}/execute"] = ("POST", "ExecuteClientOnboarding", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy),
            ["/api/client-onboarding/{onboardingOrderId:guid}/cancel"] = ("POST", "CancelClientOnboarding", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCancelPolicy),
            ["/api/client-onboarding/{onboardingOrderId:guid}/retry"] = ("POST", "RetryClientOnboarding", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy),
            ["/api/managed-tenant-bindings/{bindingId:guid}"] = ("GET", "GetManagedTenantBinding", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy),
            ["/api/partner-customers"] = ("POST", "CreatePartnerCustomerAccount", ControlPlaneJwtAuthenticationExtensions.PartnerCustomersCreatePolicy),
            ["/api/webhooks/portal-access"] = ("POST", "CreateWebhookPortalAccess", ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)
        };
        var actions = ControllerTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Select(method => (Controller: type, Action: method, Http: method.GetCustomAttribute<HttpMethodAttribute>()))
                .Where(item => item.Http is not null))
            .ToArray();
        var actual = actions
            .ToDictionary(
                item => FullRoute(item.Controller, item.Http!.Template),
                item => (
                    Method: item.Http!.HttpMethods.Single(),
                    Name: item.Http.Name!,
                    Policy: EffectivePolicy(item.Controller, item.Action)),
                StringComparer.Ordinal);

        await Assert.That(actual.Count).IsEqualTo(14);
        await Assert.That(actual).IsEquivalentTo(expected);
        var expectedTags = new Dictionary<Type, string>
        {
            [typeof(ProvisioningOperationController)] = "Provisioning Operations",
            [typeof(ClientOnboardingController)] = "Client Onboarding",
            [typeof(ManagedTenantBindingController)] = "Managed Tenant Bindings",
            [typeof(PartnerCustomerController)] = "Partner Customers",
            [typeof(WebhookPortalController)] = "Outbound Webhooks"
        };
        foreach (Type controller in ControllerTypes())
        {
            await Assert.That(controller.GetCustomAttribute<ApiControllerAttribute>()).IsNotNull();
            await Assert.That(controller.GetCustomAttribute<ApiVersionNeutralAttribute>()).IsNotNull();
            await Assert.That(controller.GetCustomAttributes().OfType<ITagsMetadata>().Single().Tags)
                .IsEquivalentTo([expectedTags[controller]]);
        }

        foreach (var action in actions)
        {
            string path = FullRoute(action.Controller, action.Http!.Template);
            await Assert.That(action.Action.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName)
                .IsEqualTo(action.Http.HttpMethods.Single() == HttpMethods.Get
                    ? ControlPlaneApiPlatformExtensions.ReadRatePolicy
                    : ControlPlaneApiPlatformExtensions.WriteRatePolicy);
            await Assert.That(action.Action.GetCustomAttribute<RequestTimeoutAttribute>()?.PolicyName)
                .IsEqualTo(action.Controller == typeof(WebhookPortalController)
                    ? ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy
                    : action.Http.HttpMethods.Single() == HttpMethods.Get
                        ? ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy
                        : ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
            await Assert.That(action.Action.GetCustomAttribute<EndpointSummaryAttribute>()).IsNotNull();
            await Assert.That(action.Action.GetCustomAttribute<EndpointDescriptionAttribute>()?.Description)
                .IsEmpty();

            ProducesResponseTypeAttribute[] responses =
                action.Action.GetCustomAttributes<ProducesResponseTypeAttribute>().ToArray();
            await Assert.That(responses.Select(response => response.StatusCode).Order())
                .IsEquivalentTo(ExpectedStatuses(path).Order());
            foreach (ProducesResponseTypeAttribute response in responses)
            {
                var contentTypes = new MediaTypeCollection();
                ((IApiResponseMetadataProvider)response).SetContentTypes(contentTypes);
                string[] expectedContentTypes = response.StatusCode is >= 200 and < 300
                    ? ["application/json"]
                    : ["application/problem+json"];
                await Assert.That(contentTypes.ToArray()).IsEquivalentTo(expectedContentTypes);
            }
        }
    }

    [Test]
    public async Task WriteActions_PreserveMutationMetadataAndRequiredIdempotencyHeaders()
    {
        MethodInfo[] writes = ControllerTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public))
            .Where(method => method.GetCustomAttribute<HttpPostAttribute>() is not null)
            .ToArray();
        string[] idempotentWrites =
        [
            "PreviewClientOnboarding",
            "CreateClientOnboarding",
            "ApproveClientOnboarding",
            "ExecuteClientOnboarding",
            "CancelClientOnboarding",
            "RetryClientOnboarding",
            "CreatePartnerCustomerAccount"
        ];

        await Assert.That(writes.Length).IsEqualTo(9);
        foreach (MethodInfo write in writes)
        {
            await Assert.That(write.GetCustomAttribute<ControlPlaneMutationRelationMetadata>())
                .IsNotNull();
            string routeName = write.GetCustomAttribute<HttpPostAttribute>()!.Name!;
            bool hasIdempotencyHeader = write.GetParameters().Any(parameter =>
                parameter.GetCustomAttribute<FromHeaderAttribute>()?.Name == "Idempotency-Key"
                && parameter.GetCustomAttribute<BindRequiredAttribute>() is not null
                && parameter.ParameterType == typeof(string));
            await Assert.That(hasIdempotencyHeader).IsEqualTo(idempotentWrites.Contains(routeName));
        }
    }

    [Test]
    public async Task ReplayConflictAndSvixDependencyFailure_RemainRfc7807AndSecretSafe()
    {
        var sender = DispatchProxy.Create<ISender, Task18FailureSenderProxy>();
        var onboarding = new ClientOnboardingController(sender);
        var portal = new WebhookPortalController(sender)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        ActionResult replay = await onboarding.Approve(
            Guid.Parse("01981d00-0000-7000-8000-000000000001"),
            "replayed-key",
            CancellationToken.None);
        ActionResult dependency = await portal.CreatePortalAccess(CancellationToken.None);
        MvcProblemDetails replayProblem = Problem(replay);
        MvcProblemDetails dependencyProblem = Problem(dependency);

        await Assert.That(replayProblem.Status).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(replayProblem.Extensions["code"]?.ToString())
            .IsEqualTo("idempotency_key_conflict");
        await Assert.That(dependencyProblem.Status).IsEqualTo(StatusCodes.Status503ServiceUnavailable);
        await Assert.That(dependencyProblem.Extensions["code"]?.ToString())
            .IsEqualTo("svix_unavailable");
        await Assert.That(dependencyProblem.Detail).DoesNotContain("token");
        await Assert.That(dependencyProblem.Detail).DoesNotContain("secret");
        ResponseCacheAttribute cachePolicy = typeof(WebhookPortalController)
            .GetMethod(nameof(WebhookPortalController.CreatePortalAccess))!
            .GetCustomAttribute<ResponseCacheAttribute>()!;
        await Assert.That(cachePolicy.NoStore).IsTrue();
        await Assert.That(cachePolicy.Location).IsEqualTo(ResponseCacheLocation.None);
    }

    [Test]
    public async Task ExtensionModulesAreAbsent_AndHostedWorkersMatchCharacterizedHashes()
    {
        foreach (string relativePath in new[]
                 {
                     "src/Event.ControlPlane.API/Operations/ProvisioningOperationEndpointExtensions.cs",
                     "src/Event.ControlPlane.API/Onboarding/ClientOnboardingEndpointExtensions.cs",
                     "src/Event.ControlPlane.API/Onboarding/WebhookPortalEndpointExtensions.cs"
                 })
        {
            await Assert.That(File.Exists(Path.Combine(RepositoryRoot, relativePath))).IsFalse();
        }

        await Assert.That(Hash("src/Event.ControlPlane.API/Operations/ProvisioningOperationRunner.cs"))
            .IsEqualTo("57177a653e802e0f13e53cd7e8ee8c28ec2ccde4687f0cea7db43dbb4b9a31b8");
        await Assert.That(Hash("src/Event.ControlPlane.API/Webhooks/OutboundWebhookPublicationWorker.cs"))
            .IsEqualTo("32e3c1afc9d45370f17a636973151c045eb70094084351b162874d54e3ca1030");
        ParameterInfo supportHeader = typeof(ProvisioningOperationController)
            .GetMethod(nameof(ProvisioningOperationController.Get))!
            .GetParameters()
            .Single(parameter => parameter.GetCustomAttribute<FromHeaderAttribute>() is not null);
        await Assert.That(supportHeader.GetCustomAttribute<FromHeaderAttribute>()!.Name)
            .IsEqualTo(SupportGrantHeaders.HeaderName);
    }

    private static Type[] ControllerTypes() =>
    [
        typeof(ProvisioningOperationController),
        typeof(ClientOnboardingController),
        typeof(ManagedTenantBindingController),
        typeof(PartnerCustomerController),
        typeof(WebhookPortalController)
    ];

    private static int[] ExpectedStatuses(string path) => path switch
    {
        "/api/operations/{operationId:guid}" => [200, 404, 429],
        "/api/operations/{operationId:guid}/cancel" => [202, 404, 409, 429],
        "/api/client-onboarding/preview" => [200, 400, 401, 403, 404, 409, 429],
        "/api/client-onboarding" => [202, 400, 401, 403, 404, 409, 429],
        "/api/client-onboarding/{onboardingOrderId:guid}" => [200, 400, 401, 403, 404, 429],
        "/api/client-onboarding/{onboardingOrderId:guid}/events" => [200, 400, 401, 403, 404, 429],
        "/api/client-onboarding/{onboardingOrderId:guid}/operation" => [200, 400, 401, 403, 404, 429],
        "/api/client-onboarding/{onboardingOrderId:guid}/approve" => [202, 400, 401, 403, 404, 409, 429],
        "/api/client-onboarding/{onboardingOrderId:guid}/execute" => [202, 400, 401, 403, 404, 409, 429],
        "/api/client-onboarding/{onboardingOrderId:guid}/cancel" => [202, 400, 401, 403, 404, 409, 429],
        "/api/client-onboarding/{onboardingOrderId:guid}/retry" => [202, 400, 401, 403, 404, 409, 429],
        "/api/managed-tenant-bindings/{bindingId:guid}" => [200, 400, 401, 403, 404, 429],
        "/api/partner-customers" => [201, 400, 401, 403, 404, 409, 429],
        "/api/webhooks/portal-access" => [200, 400, 401, 403, 404, 429, 503],
        _ => throw new ArgumentOutOfRangeException(nameof(path), path, null)
    };

    private static string FullRoute(Type controller, string? actionTemplate)
    {
        string prefix = controller.GetCustomAttribute<RouteAttribute>()!.Template.Trim('/');
        string suffix = actionTemplate?.Trim('/') ?? string.Empty;
        return "/" + (suffix.Length == 0 ? prefix : $"{prefix}/{suffix}");
    }

    private static string EffectivePolicy(Type controller, MethodInfo action) =>
        action.GetCustomAttributes<AuthorizeAttribute>()
            .Concat(controller.GetCustomAttributes<AuthorizeAttribute>())
            .Select(attribute => attribute.Policy)
            .First(policy => !string.IsNullOrWhiteSpace(policy))!;

    private static MvcProblemDetails Problem(ActionResult action)
    {
        var wrapper = (ControlPlaneHttpActionResult)action;
        return ((ProblemHttpResult)wrapper.Result).ProblemDetails;
    }

    private static string Hash(string relativePath) =>
        Convert.ToHexStringLower(SHA256.HashData(
            File.ReadAllBytes(Path.Combine(RepositoryRoot, relativePath))));

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }

    public class Task18FailureSenderProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            args?[0] switch
            {
                ApproveClientOnboardingCommand => Task.FromResult(
                    CommandResult<ClientOnboardingOrderView>.Failed(new ApplicationError(
                        "idempotency_key_conflict",
                        ApplicationErrorCategory.Conflict,
                        "The idempotency key was already used for different input."))),
                CreateWebhookPortalAccessCommand => Task.FromResult(
                    CommandResult<WebhookPortalAccessView>.Failed(new ApplicationError(
                        "svix_unavailable",
                        ApplicationErrorCategory.Dependency,
                        "Webhook portal access is temporarily unavailable."))),
                _ => throw new NotSupportedException(targetMethod?.Name)
            };
    }
}

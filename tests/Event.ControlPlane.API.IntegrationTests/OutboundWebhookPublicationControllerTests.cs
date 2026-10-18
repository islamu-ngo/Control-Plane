// ABOUTME: Verifies the human-only webhook operations API and its secret-free bounded resources.
// ABOUTME: Locks exact routes, workload policies, HAL commands, and excluded provider transport fields.

using System.Reflection;
using System.Text.Json;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Webhooks;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Webhooks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class OutboundWebhookPublicationControllerTests
{
    private static readonly Guid PublicationId =
        Guid.Parse("01980b25-6400-7000-8000-000000000651");

    [Test]
    public async Task Controller_IsHumanOnlyBoundedAndRegistersExactMutationRelations()
    {
        Type controller = typeof(OutboundWebhookPublicationController);
        await Assert.That(controller.GetCustomAttribute<AuthorizeAttribute>()!.Policy)
            .IsEqualTo(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy);

        var methods = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.GetCustomAttribute<HttpMethodAttribute>() is not null)
            .ToDictionary(method => method.Name, StringComparer.Ordinal);
        await Assert.That(methods.Keys).IsEquivalentTo(["List", "Get", "Retry", "Resolve"]);
        await AssertEndpointAsync(methods["List"], "", "GET",
            ControlPlaneApiPlatformExtensions.ReadRatePolicy,
            ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy,
            relation: null);
        await AssertEndpointAsync(methods["Get"], "{publicationId:guid}", "GET",
            ControlPlaneApiPlatformExtensions.ReadRatePolicy,
            ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy,
            relation: null);
        await AssertEndpointAsync(methods["Retry"], "{publicationId:guid}/retry", "POST",
            ControlPlaneApiPlatformExtensions.WriteRatePolicy,
            ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy,
            ControlPlaneMutationRelations.Retry);
        await AssertEndpointAsync(methods["Resolve"], "{publicationId:guid}/resolve", "POST",
            ControlPlaneApiPlatformExtensions.WriteRatePolicy,
            ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy,
            ControlPlaneMutationRelations.Resolve);
    }

    [Test]
    public async Task Resource_ExposesSafeEvidenceAndOnlyServerApprovedExactCommands()
    {
        OutboundWebhookPublicationResource resource = OutboundWebhookPublicationResource.From(View(
            canRetry: true,
            canResolve: true));

        await Assert.That(resource.Links.Keys)
            .IsEquivalentTo(["self", "collection", "retry", "resolve"]);
        await Assert.That(resource.Links["retry"].Href)
            .IsEqualTo($"/api/webhooks/publications/{PublicationId:D}/retry");
        await Assert.That(resource.Links["retry"].Method).IsEqualTo("POST");
        await Assert.That(resource.Links["resolve"].Href)
            .IsEqualTo($"/api/webhooks/publications/{PublicationId:D}/resolve");

        string json = JsonSerializer.Serialize(
            resource,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        foreach (string forbidden in new[]
                 {
                     "canonicalPayload",
                     "providerApplicationReference",
                     "providerMessageReference",
                     "providerEndpoint",
                     "secret",
                     "token",
                     "url"
                 })
        {
            await Assert.That(json.Contains(forbidden, StringComparison.OrdinalIgnoreCase)).IsFalse();
        }

        await Assert.That(typeof(OutboundWebhookPublicationResource)
                .GetProperties()
                .Select(property => property.Name))
            .DoesNotContain("CanonicalPayload");

        OutboundWebhookPublicationResource terminal = OutboundWebhookPublicationResource.From(View(
            canRetry: false,
            canResolve: false));
        await Assert.That(terminal.Links.Keys).IsEquivalentTo(["self", "collection"]);
    }

    private static async Task AssertEndpointAsync(
        MethodInfo method,
        string template,
        string httpMethod,
        string ratePolicy,
        string timeoutPolicy,
        string? relation)
    {
        HttpMethodAttribute route = method.GetCustomAttribute<HttpMethodAttribute>()!;
        await Assert.That(route.Template).IsEqualTo(template);
        await Assert.That(route.HttpMethods).IsEquivalentTo([httpMethod]);
        await Assert.That(method.GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName)
            .IsEqualTo(ratePolicy);
        await Assert.That(method.GetCustomAttribute<RequestTimeoutAttribute>()!.PolicyName)
            .IsEqualTo(timeoutPolicy);
        ControlPlaneMutationRelationMetadata? metadata =
            method.GetCustomAttribute<ControlPlaneMutationRelationMetadata>();
        if (relation is null)
        {
            await Assert.That(metadata).IsNull();
        }
        else
        {
            await Assert.That(metadata!.Relation).IsEqualTo(relation);
            await Assert.That(metadata.Method).IsEqualTo("POST");
        }
    }

    private static OutboundWebhookPublicationView View(bool canRetry, bool canResolve) => new(
        PublicationId,
        Guid.Parse("01980b25-6400-7000-8000-000000000652"),
        Guid.Parse("01980b25-6400-7000-8000-000000000653"),
        "customer",
        Guid.Parse("01980b25-6400-7000-8000-000000000653"),
        "deployment.failed",
        1,
        "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
        128,
        OutboundWebhookPublicationStatus.DeadLettered,
        8,
        DateTimeOffset.UnixEpoch,
        DateTimeOffset.UnixEpoch,
        DateTimeOffset.UnixEpoch,
        null,
        "svix_rejected",
        null,
        DateTimeOffset.UnixEpoch,
        null,
        null,
        null,
        null,
        canRetry,
        canResolve);
}

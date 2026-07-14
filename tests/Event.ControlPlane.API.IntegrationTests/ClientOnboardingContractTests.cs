// ABOUTME: Verifies the machine onboarding JSON, OpenAPI, asynchronous response, and HAL contract.
// ABOUTME: Proves state affordances fail closed and every machine write requires idempotency metadata.

using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Onboarding;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Domain.Onboarding;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class ClientOnboardingContractTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private static readonly Guid OrderId =
        Guid.Parse("01981111-0000-7000-8000-000000000001");

    [Test]
    public async Task RequestJson_RejectsUnknownFieldsAndMissingExplicitAxes()
    {
        const string unknownJson =
            """
            {
              "customerAccountId": "01981111-0000-7000-8000-000000000002",
              "externalSource": "erp",
              "externalReference": "order-001",
              "profileRevision": 1,
              "expectedProfileHash": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
              "fulfillmentMode": "tenantInExistingInstance",
              "eventDeploymentMode": "multiTenant",
              "infrastructurePlacement": null,
              "targetManagedInstanceId": "01981111-0000-7000-8000-000000000003",
              "providerResources": []
            }
            """;
        const string missingAxesJson =
            """
            {
              "customerAccountId": "01981111-0000-7000-8000-000000000002",
              "externalSource": "erp",
              "externalReference": "order-001",
              "profileRevision": 1,
              "expectedProfileHash": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
              "fulfillmentMode": "tenantInExistingInstance",
              "eventDeploymentMode": "multiTenant"
            }
            """;
        var options = JsonOptions();

        await Assert.That(() => JsonSerializer.Deserialize<ClientOnboardingRequest>(
                unknownJson,
                options))
            .Throws<JsonException>();
        await Assert.That(() => JsonSerializer.Deserialize<ClientOnboardingRequest>(
                missingAxesJson,
                options))
            .Throws<JsonException>();
    }

    [Test]
    public async Task DedicatedRequest_DefaultsMissingDeploymentModeToSingleTenant()
    {
        const string json =
            """
            {
              "customerAccountId": "01981111-0000-7000-8000-000000000002",
              "externalSource": "erp",
              "externalReference": "order-dedicated",
              "profileRevision": 1,
              "expectedProfileHash": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
              "fulfillmentMode": "dedicatedInstance",
              "infrastructurePlacement": "dedicatedServer",
              "targetManagedInstanceId": null,
              "dedicatedDeploymentId": "01981111-0000-7000-8000-000000000004"
            }
            """;

        var request = JsonSerializer.Deserialize<ClientOnboardingRequest>(json, JsonOptions());

        await Assert.That(request).IsNotNull();
        await Assert.That(request!.ToInput().EventDeploymentMode)
            .IsEqualTo(Domain.Deployments.EventDeploymentMode.SingleTenant);
    }

    [Test]
    public async Task PreviewEndpoint_ExplicitNullAdministrator_ReturnsValidationProblem()
    {
        await using var app = await StartEndpointAppAsync();
        using var client = new HttpClient
        {
            BaseAddress = new Uri(app.Urls.Single())
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/client-onboarding/preview")
        {
            Content = new StringContent(
                """
                {
                  "customerAccountId": "01981111-0000-7000-8000-000000000002",
                  "externalSource": "erp",
                  "externalReference": "order-null-administrator",
                  "profileRevision": 1,
                  "expectedProfileHash": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                  "fulfillmentMode": "tenantInExistingInstance",
                  "eventDeploymentMode": "multiTenant",
                  "infrastructurePlacement": null,
                  "targetManagedInstanceId": "01981111-0000-7000-8000-000000000003",
                  "tenant": {
                    "tenantName": "Customer Community",
                    "tenantSlug": "customer-community",
                    "administrator": null
                  }
                }
                """,
                System.Text.Encoding.UTF8,
                "application/json")
        };
        request.Headers.Add("Idempotency-Key", "preview-null-administrator");

        using var response = await client.SendAsync(request);
        var responseBody = await response.Content.ReadAsStringAsync();
        using var problem = JsonDocument.Parse(responseBody);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(response.Content.Headers.ContentType!.MediaType)
            .IsEqualTo("application/problem+json");
        await Assert.That(problem.RootElement.GetProperty("type").GetString())
            .IsEqualTo("urn:event-control-plane:problem:validation");
        await Assert.That(problem.RootElement.GetProperty("errors")
                .TryGetProperty("Administrator", out _))
            .IsTrue();
    }

    [Test]
    public async Task OrderHal_RequiresStateAndExactMachineScopeForEveryAffordance()
    {
        var awaiting = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.AwaitingApproval));
        var approved = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.Approved));
        var executing = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.Executing,
            Guid.Parse("01981111-0000-7000-8000-000000000004")));
        var failed = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.Failed,
            Guid.Parse("01981111-0000-7000-8000-000000000004")));
        var completed = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.Completed,
            Guid.Parse("01981111-0000-7000-8000-000000000004")));

        await Assert.That(awaiting.Links.Keys).Contains("approve");
        await Assert.That(awaiting.Links.Keys).Contains("cancel");
        await Assert.That(approved.Links.Keys).Contains("execute");
        await Assert.That(approved.Links.Keys).DoesNotContain("approve");
        await Assert.That(executing.SafeNextActions).Contains("cancel");
        await Assert.That(executing.Links.Keys).Contains("cancel");
        await Assert.That(executing.OperationStatusUrl)
            .IsEqualTo($"/api/client-onboarding/{OrderId}/operation");
        await Assert.That(executing.Links["operation-status"].Href)
            .IsEqualTo(executing.OperationStatusUrl);
        await Assert.That(failed.Links.Keys).Contains("retry");
        await Assert.That(completed.SafeNextActions).IsEmpty();
        await Assert.That(completed.Links.Keys).DoesNotContain("retry");

        var readOnly = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.AwaitingApproval,
            canCreate: false,
            canCancel: false));
        await Assert.That(readOnly.Links.Keys).Contains("self");
        await Assert.That(readOnly.Links.Keys).Contains("events");
        await Assert.That(readOnly.Links.Keys).DoesNotContain("approve");
        await Assert.That(readOnly.Links.Keys).DoesNotContain("cancel");

        var createOnly = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.AwaitingApproval,
            canRead: false,
            canCancel: false));
        await Assert.That(createOnly.Links.Keys).Contains("approve");
        await Assert.That(createOnly.Links.Keys).DoesNotContain("self");
        await Assert.That(createOnly.Links.Keys).DoesNotContain("events");

        var ambiguous = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.Failed,
            Guid.Parse("01981111-0000-7000-8000-000000000004"),
            manualReconciliationRequired: true));
        await Assert.That(ambiguous.Links.Keys).DoesNotContain("retry");
        await Assert.That(ambiguous.SafeNextActions).IsEmpty();
    }

    [Test]
    public async Task OpenApi_ExposesExactMachineSurfaceWithRequiredIdempotency()
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/schemas/openapi.json")));
        var paths = document.RootElement.GetProperty("paths");
        var expectedPaths = new[]
        {
            "/api/client-onboarding/preview",
            "/api/client-onboarding",
            "/api/client-onboarding/{onboardingOrderId}",
            "/api/client-onboarding/{onboardingOrderId}/events",
            "/api/client-onboarding/{onboardingOrderId}/operation",
            "/api/client-onboarding/{onboardingOrderId}/approve",
            "/api/client-onboarding/{onboardingOrderId}/execute",
            "/api/client-onboarding/{onboardingOrderId}/cancel",
            "/api/client-onboarding/{onboardingOrderId}/retry",
            "/api/managed-tenant-bindings/{bindingId}",
            "/api/partner-customers"
        };
        foreach (var path in expectedPaths)
        {
            await Assert.That(paths.TryGetProperty(path, out _)).IsTrue();
        }

        var writes = new[]
        {
            "/api/client-onboarding/preview",
            "/api/client-onboarding",
            "/api/client-onboarding/{onboardingOrderId}/approve",
            "/api/client-onboarding/{onboardingOrderId}/execute",
            "/api/client-onboarding/{onboardingOrderId}/cancel",
            "/api/client-onboarding/{onboardingOrderId}/retry",
            "/api/partner-customers"
        };
        foreach (var path in writes)
        {
            var operation = paths.GetProperty(path).GetProperty("post");
            var idempotencyHeader = operation.GetProperty("parameters")
                .EnumerateArray()
                .Single(parameter => parameter.GetProperty("name").GetString() == "Idempotency-Key");
            await Assert.That(idempotencyHeader.GetProperty("required").GetBoolean()).IsTrue();
            await Assert.That(operation.GetProperty("security")[0]
                    .TryGetProperty("partnerMachineBearer", out _))
                .IsTrue();
        }

        await Assert.That(paths.GetProperty("/api/client-onboarding")
                .GetProperty("post")
                .GetProperty("responses")
                .TryGetProperty("202", out _))
            .IsTrue();
        await Assert.That(paths.GetProperty("/api/client-onboarding/{onboardingOrderId}/execute")
                .GetProperty("post")
                .GetProperty("responses")
                .TryGetProperty("202", out _))
            .IsTrue();
        await Assert.That(paths.GetProperty("/api/client-onboarding/{onboardingOrderId}/operation")
                .GetProperty("get")
                .GetProperty("security")[0]
                .TryGetProperty("partnerMachineBearer", out _))
            .IsTrue();
    }

    [Test]
    public async Task CallbackContract_IsStrictSecretSafeAndHalDriven()
    {
        const string unknownJson =
            """
            {
              "customerAccountId": "01981111-0000-7000-8000-000000000002",
              "endpoint": "https://hooks.example.test/onboarding",
              "secret": "caller-supplied"
            }
            """;
        await Assert.That(() => JsonSerializer.Deserialize<CreateCallbackSubscriptionRequest>(
                unknownJson,
                JsonOptions()))
            .Throws<JsonException>();

        var subscriptionId = Guid.Parse("01981111-0000-7000-8000-000000000006");
        var active = CallbackSubscriptionResource.From(new CallbackSubscriptionView(
            subscriptionId,
            Guid.Parse("01981111-0000-7000-8000-000000000002"),
            new Uri("https://hooks.example.test/onboarding"),
            CallbackSubscriptionStatus.Active,
            Guid.Parse("01981111-0000-7000-8000-000000000007"),
            1,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            null,
            null));
        var revoked = active with
        {
            Status = CallbackSubscriptionStatus.Revoked,
            Links = CallbackSubscriptionResource.From(new CallbackSubscriptionView(
                subscriptionId,
                active.CustomerAccountId,
                active.Endpoint,
                CallbackSubscriptionStatus.Revoked,
                active.SigningKeyId,
                2,
                active.CreatedAt,
                active.UpdatedAt,
                active.UpdatedAt,
                active.UpdatedAt)).Links
        };

        await Assert.That(active.Links.Keys).Contains("rotate");
        await Assert.That(active.Links.Keys).Contains("revoke");
        await Assert.That(revoked.Links.Keys).DoesNotContain("rotate");
        await Assert.That(revoked.Links.Keys).DoesNotContain("revoke");

        var plainReadJson = JsonSerializer.Serialize(active, JsonOptions());
        await Assert.That(plainReadJson).DoesNotContain("signingSecret");
        await Assert.That(plainReadJson).DoesNotContain("signingSecretReference");
        var oneTimeJson = JsonSerializer.Serialize(
            new CallbackSubscriptionWriteResource(active, "one-time-secret", true),
            JsonOptions());
        await Assert.That(oneTimeJson).Contains("one-time-secret");
        var replayJson = JsonSerializer.Serialize(
            new CallbackSubscriptionWriteResource(active, null, false),
            JsonOptions());
        await Assert.That(replayJson).Contains("\"signingSecret\":null");
        await Assert.That(replayJson).Contains("\"secretReturned\":false");

        var withoutCallback = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.AwaitingApproval));
        var withCallback = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.AwaitingApproval,
            callbackSubscriptionId: subscriptionId));
        var deadLetter = ClientOnboardingOrderResource.From(View(
            ClientOnboardingOrderState.Failed,
            Guid.Parse("01981111-0000-7000-8000-000000000004"),
            subscriptionId,
            hasDeadLetter: true));

        await Assert.That(withoutCallback.Links.Keys).DoesNotContain("callback-deliveries");
        await Assert.That(withCallback.Links.Keys).Contains("callback-deliveries");
        await Assert.That(withCallback.Links.Keys).DoesNotContain("dead-letters");
        await Assert.That(deadLetter.Links.Keys).Contains("dead-letters");
    }

    [Test]
    public async Task OpenApi_ExposesProtectedCallbackLifecycleAndDeliveryStatus()
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/schemas/openapi.json")));
        var paths = document.RootElement.GetProperty("paths");
        var expected = new[]
        {
            "/api/callback-subscriptions",
            "/api/callback-subscriptions/{subscriptionId}",
            "/api/callback-subscriptions/{subscriptionId}/rotate",
            "/api/callback-subscriptions/{subscriptionId}/revoke",
            "/api/client-onboarding/{onboardingOrderId}/callback-deliveries",
            "/api/callback-deliveries/{deliveryId}"
        };
        foreach (var path in expected)
        {
            await Assert.That(paths.TryGetProperty(path, out _)).IsTrue();
        }

        foreach (var path in new[]
                 {
                     "/api/callback-subscriptions",
                     "/api/callback-subscriptions/{subscriptionId}/rotate",
                     "/api/callback-subscriptions/{subscriptionId}/revoke"
                 })
        {
            var operation = paths.GetProperty(path).GetProperty("post");
            await Assert.That(operation.GetProperty("parameters")
                    .EnumerateArray()
                    .Any(parameter => parameter.GetProperty("name").GetString() == "Idempotency-Key"
                        && parameter.GetProperty("required").GetBoolean()))
                .IsTrue();
            await Assert.That(operation.GetProperty("security")[0]
                    .TryGetProperty("partnerMachineBearer", out _))
                .IsTrue();
        }

        var schemaJson = document.RootElement.GetProperty("components")
            .GetProperty("schemas")
            .GetRawText();
        await Assert.That(schemaJson).DoesNotContain("signingSecretReference");
    }

    [Test]
    public async Task PartnerBinding_IsReconciledBeforeApiStartup()
    {
        using var realm = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.AppHost/Keycloak/event-control-plane-realm.json")));
        var claimValue = realm.RootElement.GetProperty("clients")
            .EnumerateArray()
            .Single(client => client.GetProperty("clientId").GetString()
                == "event-control-plane-partner-automation")
            .GetProperty("protocolMappers")
            .EnumerateArray()
            .Single(mapper => mapper.GetProperty("name").GetString() == "partner-account-id")
            .GetProperty("config")
            .GetProperty("claim.value")
            .GetString();
        var appHost = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.AppHost/Program.cs"));
        var migrationWorker = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.MigrationService/DatabaseMigrationWorker.cs"));

        await Assert.That(Guid.TryParse(claimValue, out var partnerId)).IsTrue();
        await Assert.That(partnerId.Version).IsEqualTo(7);
        await Assert.That(appHost).Contains("ReadPartnerAccountId");
        await Assert.That(appHost).Contains("PartnerBootstrap__PartnerAccountId");
        await Assert.That(migrationWorker).Contains("PartnerBootstrap:PartnerAccountId");
        await Assert.That(migrationWorker).Contains("PartnerAccount.Create");
    }

    [Test]
    public async Task CallbackMigrationDowngradeRecoversEveryGenericProcessingOutboxClaim()
    {
        var migration = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Persistence/Migrations/20260712164748_AddSignedOnboardingCallbacks.cs"));
        var down = migration[migration.IndexOf(
            "protected override void Down",
            StringComparison.Ordinal)..];

        await Assert.That(down).Contains("UPDATE outbox_messages");
        await Assert.That(down).Contains("WHERE status = 'Processing'");
        await Assert.That(down).Contains("claim_owner = NULL");
        await Assert.That(down).Contains("claim_expires_at = NULL");
        await Assert.That(down).Contains("next_retry_at = NOW()");
    }

    private static ClientOnboardingOrderView View(
        ClientOnboardingOrderState state,
        Guid? operationId = null,
        Guid? callbackSubscriptionId = null,
        bool hasDeadLetter = false,
        bool canRead = true,
        bool canCreate = true,
        bool canCancel = true,
        bool manualReconciliationRequired = false) =>
        new(
            OrderId,
            Guid.Parse("01981111-0000-7000-8000-000000000002"),
            "erp",
            "order-001",
            Guid.Parse("01981111-0000-7000-8000-000000000003"),
            1,
            new string('a', 64),
            Guid.Parse("01981111-0000-7000-8000-000000000006"),
            new string('b', 64),
            new string('c', 64),
            state is ClientOnboardingOrderState.Executing
                or ClientOnboardingOrderState.Completed
                ? new string('d', 64)
                : null,
            ClientFulfillmentMode.TenantInExistingInstance,
            Guid.Parse("01981111-0000-7000-8000-000000000005"),
            callbackSubscriptionId,
            hasDeadLetter,
            state,
            operationId,
            null,
            state == ClientOnboardingOrderState.Completed
                ? Guid.Parse("01981111-0000-7000-8000-000000000007")
                : null,
            operationId,
            state == ClientOnboardingOrderState.Completed
                ? new Uri("https://event.example.test/")
                : null,
            new string('e', 64),
            new DateTimeOffset(2026, 7, 12, 14, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 7, 12, 14, 1, 0, TimeSpan.Zero),
            state is ClientOnboardingOrderState.Approved
                or ClientOnboardingOrderState.Executing
                or ClientOnboardingOrderState.Failed
                or ClientOnboardingOrderState.Completed
                    ? new DateTimeOffset(2026, 7, 12, 14, 0, 30, TimeSpan.Zero)
                    : null,
            state == ClientOnboardingOrderState.Completed
                ? new DateTimeOffset(2026, 7, 12, 14, 1, 0, TimeSpan.Zero)
                : null,
            state == ClientOnboardingOrderState.Failed
                ? new DateTimeOffset(2026, 7, 12, 14, 1, 0, TimeSpan.Zero)
                : null,
            null,
            canRead,
            canCreate && state == ClientOnboardingOrderState.AwaitingApproval,
            canCreate && state == ClientOnboardingOrderState.Approved,
            canCancel && state is ClientOnboardingOrderState.Draft
                or ClientOnboardingOrderState.Previewed
                or ClientOnboardingOrderState.AwaitingApproval
                or ClientOnboardingOrderState.Approved
                or ClientOnboardingOrderState.Executing
                or ClientOnboardingOrderState.WaitingForTenantProvisioning,
            canCreate
                && state == ClientOnboardingOrderState.Failed
                && !manualReconciliationRequired,
            "correlation-001");

    private static JsonSerializerOptions JsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(
            JsonNamingPolicy.CamelCase,
            allowIntegerValues: false));
        return options;
    }

    private static async Task<WebApplication> StartEndpointAppAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseSerilog((_, _, configuration) => configuration.WriteTo.Console());
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        var policies = builder.Services.AddAuthorizationBuilder();
        foreach (var policyName in new[]
                 {
                     ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy,
                     ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy,
                     ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCancelPolicy,
                     ControlPlaneJwtAuthenticationExtensions.PartnerCustomersCreatePolicy
                 })
        {
            policies.AddPolicy(policyName, policy => policy.RequireAssertion(_ => true));
        }

        var sender = DispatchProxy.Create<ISender, NullAdministratorSenderProxy>();
        builder.Services.AddSingleton(sender);
        var app = builder.Build();
        app.UseControlPlaneApiPlatform();
        app.MapClientOnboardingEndpoints();
        await app.StartAsync();
        return app;
    }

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

    public class NullAdministratorSenderProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(ISender.Send)
                && args is [{ } request, ..]
                && request is PreviewClientOnboardingCommand command
                && command.Request?.Tenant?.Administrator is null)
            {
                throw new ValidationException(
                [
                    new ValidationFailure(
                        "Administrator",
                        "Exactly one tenant administrator bootstrap is required.")
                ]);
            }

            throw new NotSupportedException(targetMethod?.Name);
        }
    }
}

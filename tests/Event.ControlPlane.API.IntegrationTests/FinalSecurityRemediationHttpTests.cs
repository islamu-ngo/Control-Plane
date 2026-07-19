// ABOUTME: Exercises final registration, initialization, HAL, and RFC7807 security fixes over real HTTP.
// ABOUTME: Proves persisted challenge identity, fail-closed Cerbos decisions, and shared problem customization.

using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.ManagedInstances;
using Event.ControlPlane.API.Partners;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Behaviors;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Registration;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class FinalSecurityRemediationHttpTests
{
    private static readonly DateTimeOffset Now =
        DateTimeOffset.Parse("2026-07-16T12:00:00Z");
    internal static readonly Guid ChallengeId =
        Guid.Parse("01983000-0000-7000-8000-000000000011");
    private static readonly Guid ManagedInstanceId =
        Guid.Parse("01983000-0000-7000-8000-000000000012");
    private const string ChallengeToken = "registration-challenge-token";

    [Test]
    [Arguments(CerbosDecisionOutcome.Deny, HttpStatusCode.Forbidden, "authorization_denied")]
    [Arguments(CerbosDecisionOutcome.Unavailable, HttpStatusCode.ServiceUnavailable, "authorization_service_unavailable")]
    public async Task InitializationNonAllow_UsesOneDecisionAndZeroHandlersOverHttp(
        CerbosDecisionOutcome outcome,
        HttpStatusCode status,
        string code)
    {
        await using SecurityFixture fixture = await StartInitializationAppAsync(outcome);
        HttpRequestMessage[] requests =
        [
            new(HttpMethod.Get, "/api/initialization"),
            JsonRequest(HttpMethod.Post, "/api/initialization/proof", """
                { "deploymentSecret": "deployment-secret" }
                """),
            JsonRequest(HttpMethod.Post, "/api/initialization/owner", """
                { "proof": "bootstrap-proof" }
                """),
            JsonRequest(HttpMethod.Post, "/api/initialization/secret", """
                { "currentSecret": "deployment-secret", "replacementSecret": "replacement-secret" }
                """)
        ];

        foreach (HttpRequestMessage request in requests)
        {
            using (request)
            {
                using HttpResponseMessage response = await fixture.Client.SendAsync(request);
                await AssertProblemAsync(response, status, code);
            }
        }

        await Assert.That(fixture.Decisions.SingleChecks.Count).IsEqualTo(4);
        await Assert.That(fixture.Decisions.BatchCalls).IsEqualTo(0);
        await Assert.That(fixture.Sender.HandlerCalls).IsEqualTo(0);
        await Assert.That(fixture.Decisions.SingleChecks.Select(check => check.Action.Value))
            .IsEquivalentTo(["read", "issue_proof", "claim_first_owner", "rotate_secret"]);
        await Assert.That(fixture.Decisions.SingleChecks.All(check =>
                check.Resource.Kind == "control_plane_initialization"
                && check.Resource.Attributes.Strings["status"] == "open"))
            .IsTrue();
    }

    [Test]
    public async Task OpenInitializationHal_UsesOneThreeActionBatchWithOpenStatus()
    {
        var decisions = new RecordingDecisionClient(CerbosDecisionOutcome.Allow);
        var filter = new ControlPlaneHalAuthorizationFilter(new BootstrapActor(), decisions);
        var resource = Event.ControlPlane.API.Initialization.ControlPlaneInitializationResource.From(true);

        object? result = await filter.AuthorizeResultAsync(TypedResults.Ok(resource), CancellationToken.None);

        await Assert.That(result).IsTypeOf<Ok<Event.ControlPlane.API.Initialization.ControlPlaneInitializationResource>>();
        await Assert.That(decisions.BatchCalls).IsEqualTo(1);
        await Assert.That(decisions.LastBatch!.Items.Count).IsEqualTo(3);
        await Assert.That(decisions.LastBatch.Items.Select(item => item.Action.Value))
            .IsEquivalentTo(["issue_proof", "claim_first_owner", "rotate_secret"]);
        await Assert.That(decisions.LastBatch.Items.All(item =>
                item.Resource.Attributes.Strings["status"] == "open"))
            .IsTrue();
    }

    [Test]
    public async Task OpenInitializationHttp_UsesOneReadDecisionAndOneThreeActionHalBatch()
    {
        await using SecurityFixture fixture = await StartInitializationAppAsync(
            CerbosDecisionOutcome.Allow);

        using HttpResponseMessage response = await fixture.Client.GetAsync("/api/initialization");
        string body = await response.Content.ReadAsStringAsync();

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(body).Contains("issue-bootstrap-proof");
        await Assert.That(body).Contains("claim-first-owner");
        await Assert.That(body).Contains("rotate-bootstrap-secret");
        await Assert.That(fixture.Sender.HandlerCalls).IsEqualTo(1);
        await Assert.That(fixture.Decisions.SingleChecks).HasSingleItem();
        await Assert.That(fixture.Decisions.SingleChecks[0].Action.Value).IsEqualTo("read");
        await Assert.That(fixture.Decisions.BatchCalls).IsEqualTo(1);
        await Assert.That(fixture.Decisions.LastBatch!.Items.Count).IsEqualTo(3);
        await Assert.That(fixture.Decisions.LastBatch.Items.All(item =>
                item.Resource.Attributes.Strings["status"] == "open"))
            .IsTrue();
    }

    [Test]
    public async Task BootstrapProofSuccess_IsNotCacheableOverHttp()
    {
        await using SecurityFixture fixture = await StartInitializationAppAsync(
            CerbosDecisionOutcome.Allow);
        using HttpRequestMessage request = JsonRequest(
            HttpMethod.Post,
            "/api/initialization/proof",
            """{ "deploymentSecret": "deployment-secret" }""");

        using HttpResponseMessage response = await fixture.Client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
        await Assert.That(response.Headers.CacheControl?.NoCache).IsTrue();
        await Assert.That(response.Headers.Pragma.Select(value => value.Name))
            .Contains("no-cache");
    }

    [Test]
    public async Task RegistrationChallenge_AuthenticatesPersistedActorAndConsumesOnlyInHandler()
    {
        RegistrationChallenge challenge = Challenge();
        await using SecurityFixture fixture = await StartRegistrationAppAsync(
            challenge,
            CerbosDecisionOutcome.Allow);

        using HttpResponseMessage first = await fixture.Client.SendAsync(
            RegistrationRequest(ManagedInstanceId, ManagedInstanceId, ChallengeToken));
        using HttpResponseMessage replay = await fixture.Client.SendAsync(
            RegistrationRequest(ManagedInstanceId, ManagedInstanceId, ChallengeToken));

        string firstBody = await first.Content.ReadAsStringAsync();
        string replayBody = await replay.Content.ReadAsStringAsync();
        await Assert.That(first.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(replay.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(firstBody).Contains("\"replay\":false");
        await Assert.That(replayBody).Contains("\"replay\":true");
        await Assert.That(challenge.AttemptCount).IsEqualTo(1);
        await Assert.That(fixture.Sender.HandlerCalls).IsEqualTo(2);
        await Assert.That(fixture.Decisions.SingleChecks.Count).IsEqualTo(2);

        CerbosCheck check = fixture.Decisions.SingleChecks[0];
        await Assert.That(check.Principal.Id)
            .IsEqualTo($"registration-challenge:{ChallengeId:D}");
        await Assert.That(check.Principal.Roles).IsEquivalentTo(["RegistrationChallenge"]);
        await Assert.That(check.Resource.Kind).IsEqualTo("managed_instance_registration");
        await Assert.That(check.Resource.Id).IsEqualTo(ManagedInstanceId.ToString("D"));
        await Assert.That(check.Action.Value).IsEqualTo("complete_registration");
    }

    [Test]
    public async Task RegistrationChallenge_InvalidExpiredAndExhaustedStopBeforeCerbosAndHandler()
    {
        RegistrationChallenge invalid = Challenge();
        await AssertRegistrationRejectedAsync(invalid, "wrong-token");

        RegistrationChallenge expired = Challenge(Now.AddMinutes(-16), Now.AddMinutes(-1));
        await AssertRegistrationRejectedAsync(expired, ChallengeToken);

        RegistrationChallenge exhausted = Challenge(maximumAttempts: 1);
        exhausted.TryConsume(SHA256.HashData("wrong-token"u8), Now.AddSeconds(-1));
        await AssertRegistrationRejectedAsync(exhausted, ChallengeToken);
    }

    [Test]
    public async Task MalformedChallengeHeaders_ReturnStableUnauthorizedBeforeBodyBinding()
    {
        RegistrationChallenge challenge = Challenge();
        await using SecurityFixture fixture = await StartRegistrationAppAsync(
            challenge,
            CerbosDecisionOutcome.Allow);
        Action<HttpRequestMessage>[] headerCases =
        [
            _ => { },
            request => request.Headers.TryAddWithoutValidation(
                ManagedInstanceRegistrationHeaders.Challenge,
                string.Empty),
            request => request.Headers.TryAddWithoutValidation(
                ManagedInstanceRegistrationHeaders.Challenge,
                "   "),
            request => request.Headers.TryAddWithoutValidation(
                ManagedInstanceRegistrationHeaders.Challenge,
                [ChallengeToken, ChallengeToken]),
            request => request.Headers.TryAddWithoutValidation(
                ManagedInstanceRegistrationHeaders.Challenge,
                new string('x', 257))
        ];

        foreach (Action<HttpRequestMessage> addHeader in headerCases)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"/api/managed-event-instances/{ManagedInstanceId:D}/registration")
            {
                Content = new StringContent("{", Encoding.UTF8, "application/json")
            };
            addHeader(request);

            using HttpResponseMessage response = await fixture.Client.SendAsync(request);

            await AssertProblemAsync(
                response,
                HttpStatusCode.Unauthorized,
                "registration_challenge_invalid");
        }

        await Assert.That(fixture.Decisions.SingleChecks).IsEmpty();
        await Assert.That(fixture.Sender.HandlerCalls).IsEqualTo(0);
        await Assert.That(challenge.AttemptCount).IsEqualTo(0);
    }

    [Test]
    public async Task ConsumedChallenge_ExactSemanticRequestReplaysAfterSharedClockExpiry()
    {
        RegistrationChallenge challenge = Challenge();
        await using SecurityFixture fixture = await StartRegistrationAppAsync(
            challenge,
            CerbosDecisionOutcome.Allow);

        using HttpResponseMessage original = await fixture.Client.SendAsync(
            RegistrationRequest(ManagedInstanceId, ManagedInstanceId, ChallengeToken));
        string originalBody = await original.Content.ReadAsStringAsync();
        await Assert.That(original.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(originalBody).Contains("\"replay\":false");
        await Assert.That(originalBody).DoesNotContain(ChallengeToken);
        await Assert.That(originalBody).DoesNotContain("machine-secret");
        await Assert.That(challenge.Status).IsEqualTo(RegistrationChallengeStatus.Consumed);

        fixture.Clock.AdvanceTo(challenge.ExpiresAt.AddTicks(1));
        await Assert.That(fixture.App.Services.GetRequiredService<IClock>())
            .IsSameReferenceAs(fixture.Clock);

        using HttpResponseMessage exactReplay = await fixture.Client.SendAsync(
            RegistrationRequest(ManagedInstanceId, ManagedInstanceId, ChallengeToken));
        string exactReplayBody = await exactReplay.Content.ReadAsStringAsync();
        await Assert.That(exactReplay.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(exactReplayBody).Contains("\"replay\":true");
        await Assert.That(exactReplayBody).DoesNotContain(ChallengeToken);
        await Assert.That(exactReplayBody).DoesNotContain("machine-secret");

        const string alteredToken = "altered-registration-token";
        const string alteredSecret = "altered-machine-secret";
        const string alteredHash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        Guid alteredAttempt = Guid.Parse("01983000-0000-7000-8000-000000000015");
        (HttpRequestMessage Request, int ExpectedHandlerCalls)[] alteredRequests =
        [
            (RegistrationRequest(ManagedInstanceId, ManagedInstanceId, alteredToken), 2),
            (RegistrationRequest(
                ManagedInstanceId,
                ManagedInstanceId,
                ChallengeToken,
                alteredSecret), 3),
            (RegistrationRequest(
                ManagedInstanceId,
                ManagedInstanceId,
                ChallengeToken,
                requestHash: alteredHash), 4),
            (RegistrationRequest(
                ManagedInstanceId,
                ManagedInstanceId,
                ChallengeToken,
                registrationAttemptId: alteredAttempt), 5)
        ];

        foreach ((HttpRequestMessage alteredRequest, int expectedHandlerCalls) in alteredRequests)
        {
            using (alteredRequest)
            using (HttpResponseMessage response = await fixture.Client.SendAsync(alteredRequest))
            {
                await AssertProblemAsync(
                    response,
                    HttpStatusCode.Unauthorized,
                    "registration_challenge_invalid",
                    ChallengeToken,
                    alteredToken,
                    "machine-secret",
                    alteredSecret,
                    alteredHash,
                    alteredAttempt.ToString("D"));
                await Assert.That(fixture.Sender.HandlerCalls).IsEqualTo(expectedHandlerCalls);
            }
        }

        await Assert.That(challenge.AttemptCount).IsEqualTo(1);
        await Assert.That(fixture.Sender.RegistrationMutations).IsEqualTo(1);
        await Assert.That(fixture.Sender.HandlerCalls).IsEqualTo(5);
        await Assert.That(fixture.Decisions.SingleChecks.Count).IsEqualTo(5);
    }

    [Test]
    [Arguments(CerbosDecisionOutcome.Deny, HttpStatusCode.Forbidden, "authorization_denied")]
    [Arguments(CerbosDecisionOutcome.Unavailable, HttpStatusCode.ServiceUnavailable, "authorization_service_unavailable")]
    public async Task RegistrationChallenge_NonAllowStopsBeforeConsumption(
        CerbosDecisionOutcome outcome,
        HttpStatusCode status,
        string code)
    {
        RegistrationChallenge challenge = Challenge();
        await using SecurityFixture fixture = await StartRegistrationAppAsync(challenge, outcome);

        using HttpResponseMessage response = await fixture.Client.SendAsync(
            RegistrationRequest(ManagedInstanceId, ManagedInstanceId, ChallengeToken));

        await AssertProblemAsync(response, status, code);
        await Assert.That(fixture.Decisions.SingleChecks).HasSingleItem();
        await Assert.That(fixture.Sender.HandlerCalls).IsEqualTo(0);
        await Assert.That(challenge.AttemptCount).IsEqualTo(0);
    }

    [Test]
    public async Task RegistrationMismatch_UsesFullSharedRfc7807EnvelopeWithoutDispatch()
    {
        const string canary = "registration-secret-canary";
        RegistrationChallenge challenge = Challenge();
        await using SecurityFixture fixture = await StartRegistrationAppAsync(
            challenge,
            CerbosDecisionOutcome.Allow);
        Guid suppliedId = Guid.Parse("01983000-0000-7000-8000-000000000099");
        using HttpRequestMessage request = RegistrationRequest(
            ManagedInstanceId,
            suppliedId,
            ChallengeToken,
            canary);
        request.Headers.Add(ControlPlaneApiPlatformExtensions.CorrelationHeader, "security-remediation-correlation");

        using HttpResponseMessage response = await fixture.Client.SendAsync(request);
        string body = await response.Content.ReadAsStringAsync();
        using JsonDocument problem = JsonDocument.Parse(body);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        await Assert.That(problem.RootElement.GetProperty("type").GetString())
            .IsEqualTo("urn:event-control-plane:problem:managed_instance_id_mismatch");
        await Assert.That(problem.RootElement.GetProperty("title").GetString())
            .IsEqualTo("Managed instance identifier mismatch");
        await Assert.That(problem.RootElement.GetProperty("detail").GetString())
            .IsEqualTo("The route and request managed instance identifiers must match.");
        await Assert.That(problem.RootElement.GetProperty("code").GetString())
            .IsEqualTo("managed_instance_id_mismatch");
        await Assert.That(problem.RootElement.GetProperty("instance").GetString())
            .IsEqualTo($"/api/managed-event-instances/{ManagedInstanceId:D}/registration");
        await Assert.That(problem.RootElement.GetProperty("traceId").GetString()).IsNotEmpty();
        await Assert.That(problem.RootElement.GetProperty("timestamp").GetDateTimeOffset())
            .IsGreaterThan(DateTimeOffset.UnixEpoch);
        await Assert.That(problem.RootElement.GetProperty("correlationId").GetString())
            .IsEqualTo("security-remediation-correlation");
        await Assert.That(body).DoesNotContain(canary);
        await Assert.That(fixture.Sender.HandlerCalls).IsEqualTo(0);
        await Assert.That(fixture.Decisions.SingleChecks).IsEmpty();
        await Assert.That(challenge.AttemptCount).IsEqualTo(0);
    }

    private static async Task AssertRegistrationRejectedAsync(
        RegistrationChallenge challenge,
        string token)
    {
        int attempts = challenge.AttemptCount;
        await using SecurityFixture fixture = await StartRegistrationAppAsync(
            challenge,
            CerbosDecisionOutcome.Allow);

        using HttpResponseMessage response = await fixture.Client.SendAsync(
            RegistrationRequest(ManagedInstanceId, ManagedInstanceId, token));

        await AssertProblemAsync(
            response,
            HttpStatusCode.Unauthorized,
            "registration_challenge_invalid");
        await Assert.That(fixture.Decisions.SingleChecks).IsEmpty();
        await Assert.That(fixture.Sender.HandlerCalls).IsEqualTo(0);
        await Assert.That(challenge.AttemptCount).IsEqualTo(attempts);
    }

    private static RegistrationChallenge Challenge(
        DateTimeOffset? createdAt = null,
        DateTimeOffset? expiresAt = null,
        int maximumAttempts = RegistrationChallenge.MaximumAttempts) =>
        RegistrationChallenge.CreateSha256(
            ChallengeId,
            null,
            ManagedInstanceId,
            SHA256.HashData(Encoding.UTF8.GetBytes(ChallengeToken)),
            maximumAttempts,
            createdAt ?? Now.AddMinutes(-1),
            expiresAt ?? Now.AddMinutes(14));

    private static HttpRequestMessage RegistrationRequest(
        Guid routeId,
        Guid bodyId,
        string token,
        string secret = "machine-secret",
        Guid? registrationAttemptId = null,
        string? requestHash = null)
    {
        Guid attemptId = registrationAttemptId
            ?? Guid.Parse("01983000-0000-7000-8000-000000000013");
        var request = JsonRequest(
            HttpMethod.Post,
            $"/api/managed-event-instances/{routeId:D}/registration",
            $$"""
              {
                "registrationAttemptId": "{{attemptId:D}}",
                "managedInstanceId": "{{bodyId:D}}",
                "eventInstanceId": "01983000-0000-7000-8000-000000000014",
                "requestHash": "{{requestHash ?? "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}}",
                "managementApiVersion": "1.0",
                "eventVersion": "1.2.3",
                "deploymentMode": "singleTenant",
                "eventToControlPlaneCredential": {
                  "keyId": "event-to-control-plane",
                  "secret": "{{secret}}",
                  "scopes": ["status:write"],
                  "expiresAt": "2026-10-16T12:00:00Z"
                },
                "controlPlaneToEventCredential": {
                  "keyId": "control-plane-to-event",
                  "secret": "{{secret}}",
                  "scopes": ["management:read", "management:write"],
                  "expiresAt": "2026-10-16T12:00:00Z"
                }
              }
              """);
        request.Headers.Add("X-Registration-Challenge", token);
        return request;
    }

    private static HttpRequestMessage JsonRequest(HttpMethod method, string path, string json) =>
        new(method, path)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code,
        params string[] excludedValues)
    {
        string body = await response.Content.ReadAsStringAsync();
        using JsonDocument problem = JsonDocument.Parse(body);
        await Assert.That(response.StatusCode).IsEqualTo(status);
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        await Assert.That(problem.RootElement.GetProperty("code").GetString()).IsEqualTo(code);
        await Assert.That(problem.RootElement.GetProperty("traceId").GetString()).IsNotEmpty();
        await Assert.That(problem.RootElement.GetProperty("timestamp").GetDateTimeOffset())
            .IsGreaterThan(DateTimeOffset.UnixEpoch);
        foreach (string excludedValue in excludedValues)
        {
            await Assert.That(body).DoesNotContain(excludedValue);
        }
    }

    private static async Task<SecurityFixture> StartInitializationAppAsync(
        CerbosDecisionOutcome outcome) =>
        await StartAppAsync(
            new BootstrapActor(),
            new HttpContextAccessor(),
            new InMemoryChallengeRepository(null),
            outcome);

    private static async Task<SecurityFixture> StartRegistrationAppAsync(
        RegistrationChallenge challenge,
        CerbosDecisionOutcome outcome)
    {
        var accessor = new HttpContextAccessor();
        return await StartAppAsync(
            new HttpRegistrationActor(accessor),
            accessor,
            new InMemoryChallengeRepository(challenge),
            outcome);
    }

    private static async Task<SecurityFixture> StartAppAsync(
        ICurrentActor actor,
        IHttpContextAccessor accessor,
        InMemoryChallengeRepository challenges,
        CerbosDecisionOutcome outcome)
    {
        var decisions = new RecordingDecisionClient(outcome);
        var clock = new MutableClock(Now);
        ISender sender = DispatchProxy.Create<ISender, SecuritySenderProxy>();
        var senderProxy = (SecuritySenderProxy)sender;
        senderProxy.Configure(actor, decisions, challenges, clock);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseSerilog((_, _, configuration) => configuration
            .MinimumLevel.Fatal()
            .WriteTo.Console());
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddPartnerBootstrapVisibility(true);
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(
                ControlPlaneJwtAuthenticationExtensions.HumanBootstrapPolicy,
                policy => policy.RequireAssertion(_ => true));
        builder.Services.AddSingleton(accessor);
        builder.Services.AddSingleton<IHttpContextAccessor>(accessor);
        builder.Services.AddSingleton(actor);
        builder.Services.AddSingleton<ICurrentActor>(actor);
        builder.Services.AddSingleton<ICerbosDecisionClient>(decisions);
        builder.Services.AddSingleton<IRegistrationChallengeRepository>(challenges);
        builder.Services.AddSingleton<IClock>(clock);
        builder.Services.AddSingleton(sender);
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(ControlPlaneApiPlatformExtensions).Assembly);

        WebApplication app = builder.Build();
        app.UseControlPlaneApiPlatform();
        app.MapControllers();
        await app.StartAsync();
        return new SecurityFixture(
            app,
            new HttpClient { BaseAddress = new Uri(app.Urls.Single()) },
            decisions,
            senderProxy,
            clock);
    }

    private sealed record SecurityFixture(
        WebApplication App,
        HttpClient Client,
        RecordingDecisionClient Decisions,
        SecuritySenderProxy Sender,
        MutableClock Clock) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.DisposeAsync();
        }
    }

    internal sealed class RecordingDecisionClient(CerbosDecisionOutcome outcome) : ICerbosDecisionClient
    {
        public List<CerbosCheck> SingleChecks { get; } = [];
        public int BatchCalls { get; private set; }
        public CerbosBatchCheck? LastBatch { get; private set; }

        public Task<CerbosDecisionResult> CheckAsync(
            CerbosCheck check,
            CancellationToken cancellationToken)
        {
            SingleChecks.Add(check);
            return Task.FromResult(new CerbosDecisionResult(outcome));
        }

        public Task<CerbosBatchDecisionResult> CheckBatchAsync(
            CerbosBatchCheck check,
            CancellationToken cancellationToken)
        {
            BatchCalls++;
            LastBatch = check;
            return Task.FromResult(new CerbosBatchDecisionResult(
                check.Items.Select(item => new CerbosBatchDecision(
                    item.CorrelationId,
                    outcome)).ToArray()));
        }
    }

    private sealed class InMemoryChallengeRepository(RegistrationChallenge? challenge)
        : IRegistrationChallengeRepository
    {
        public RegistrationChallenge? Challenge { get; } = challenge;

        public Task<RegistrationChallenge?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(Challenge?.Id == id ? Challenge : null);

        public Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                Challenge?.ManagedEventInstanceId == managedEventInstanceId
                    ? Challenge
                    : null);

        public Task AddAsync(RegistrationChallenge value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    internal sealed class RegistrationFactsContributor(
        ICurrentActor actor,
        IRegistrationChallengeRepository challenges)
        : IAuthorizationResourceFactsContributor<CompleteManagedInstanceRegistrationCommand>
    {
        public async Task<CerbosResourceFacts?> LoadAsync(
            CompleteManagedInstanceRegistrationCommand request,
            CancellationToken cancellationToken)
        {
            if (actor.Kind != CurrentActorKind.RegistrationChallenge
                || actor.RegistrationChallengeId is not { } challengeId)
            {
                return null;
            }

            RegistrationChallenge? challenge = await challenges.GetByIdAsync(
                challengeId,
                cancellationToken);
            return challenge?.ManagedEventInstanceId == request.ManagedEventInstanceId
                ? new CerbosResourceFacts(request.ManagedEventInstanceId)
                : null;
        }
    }

    internal sealed class OpenStatusContributor<TRequest>
        : IAuthorizationResourceFactsContributor<TRequest>
    {
        public Task<CerbosResourceFacts?> LoadAsync(
            TRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult<CerbosResourceFacts?>(new(Status: "open"));
    }

    private sealed class BootstrapActor : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string Subject => "bootstrap-subject";
        public Guid? PartnerAccountId => null;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>(StringComparer.Ordinal);
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>(["control-plane.operator"], StringComparer.Ordinal);
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId { get; } = Guid.Parse("01983000-0000-7000-8000-000000000001");
        public OperatorAccountStatus? OperatorStatus => OperatorAccountStatus.Pending;
    }

    private sealed class HttpRegistrationActor : ICurrentActor
    {
        private readonly IHttpContextAccessor _accessor;

        public HttpRegistrationActor(IHttpContextAccessor accessor) => _accessor = accessor;

        public bool IsAuthenticated => Principal.Identity?.IsAuthenticated == true;
        public CurrentActorKind Kind => Enum.TryParse(
            Context?.Items[RequestContextKeys.CurrentActorKind]?.ToString(),
            out CurrentActorKind kind)
                ? kind
                : CurrentActorKind.Unknown;
        public string? Subject => Principal.FindFirstValue("sub")
            ?? Principal.FindFirstValue(ClaimTypes.NameIdentifier);
        public Guid? PartnerAccountId => null;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>(StringComparer.Ordinal);
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>(StringComparer.Ordinal);
        public Guid? SupportGrantId => null;
        public Guid? RegistrationChallengeId => Kind == CurrentActorKind.RegistrationChallenge
            && Principal.FindFirstValue("registration_challenge_id") is { } value
            && Guid.TryParse(value, out Guid id)
                ? id
                : null;
        private HttpContext? Context => _accessor.HttpContext;
        private ClaimsPrincipal Principal => Context?.User ?? new ClaimsPrincipal();
    }

    private sealed class MutableClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; private set; } = utcNow;

        public void AdvanceTo(DateTimeOffset value) => UtcNow = value;
    }
}

public class SecuritySenderProxy : DispatchProxy
{
    private ICurrentActor _actor = null!;
    private FinalSecurityRemediationHttpTests.RecordingDecisionClient _decisions = null!;
    private IRegistrationChallengeRepository _challenges = null!;
    private IClock _clock = null!;
    private CompleteManagedInstanceRegistrationCommand? _registeredRequest;

    public int HandlerCalls { get; private set; }
    public int RegistrationMutations { get; private set; }

    internal void Configure(
        ICurrentActor actor,
        FinalSecurityRemediationHttpTests.RecordingDecisionClient decisions,
        IRegistrationChallengeRepository challenges,
        IClock clock)
    {
        _actor = actor;
        _decisions = decisions;
        _challenges = challenges;
        _clock = clock;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        object request = args?[0] ?? throw new NotSupportedException(targetMethod?.Name);
        CancellationToken cancellationToken = args?.OfType<CancellationToken>().SingleOrDefault()
            ?? CancellationToken.None;
        return request switch
        {
            GetControlPlaneInitializationQuery value => AuthorizeAsync(value, true, cancellationToken),
            IssueBootstrapProofCommand value => AuthorizeAsync(
                value,
                new BootstrapProofIssueResult(
                    BootstrapProofIssueStatus.Issued,
                    "bootstrap-proof",
                    DateTimeOffset.UtcNow.AddMinutes(5)),
                cancellationToken),
            ClaimFirstOwnerCommand value => AuthorizeAsync(
                value,
                new BootstrapClaimResult(BootstrapClaimStatus.Claimed),
                cancellationToken),
            RotateBootstrapSecretCommand value => AuthorizeAsync(
                value,
                BootstrapSecretRotationStatus.Rotated,
                cancellationToken),
            CompleteManagedInstanceRegistrationCommand value => AuthorizeRegistrationAsync(
                value,
                cancellationToken),
            _ => throw new NotSupportedException(request.GetType().FullName)
        };
    }

    private Task<TResponse> AuthorizeAsync<TRequest, TResponse>(
        TRequest request,
        TResponse response,
        CancellationToken cancellationToken)
        where TRequest : notnull
    {
        var behavior = new AuthorizationBehavior<TRequest, TResponse>(
            _actor,
            _decisions,
            [new FinalSecurityRemediationHttpTests.OpenStatusContributor<TRequest>()]);
        return behavior.Handle(
            request,
            _ =>
            {
                HandlerCalls++;
                return Task.FromResult(response);
            },
            cancellationToken);
    }

    private Task<CommandResult<ManagedInstanceRegistrationAcknowledgement>> AuthorizeRegistrationAsync(
        CompleteManagedInstanceRegistrationCommand request,
        CancellationToken cancellationToken)
    {
        var behavior = new AuthorizationBehavior<
            CompleteManagedInstanceRegistrationCommand,
            CommandResult<ManagedInstanceRegistrationAcknowledgement>>(
                _actor,
                _decisions,
                [new FinalSecurityRemediationHttpTests.RegistrationFactsContributor(
                    _actor,
                    _challenges)]);
        return behavior.Handle(
            request,
            _ =>
            {
                HandlerCalls++;
                RegistrationChallenge challenge = _challenges.GetByIdAsync(
                        FinalSecurityRemediationHttpTests.ChallengeId,
                        cancellationToken)
                    .GetAwaiter()
                    .GetResult()!;
                bool replay = _registeredRequest is not null
                    || challenge.Status == RegistrationChallengeStatus.Consumed;
                if (replay
                    && _registeredRequest is not null
                    && !SameSemanticRequest(_registeredRequest, request))
                {
                    return Task.FromResult(
                        CommandResult<ManagedInstanceRegistrationAcknowledgement>.Failed(
                            new ApplicationError(
                                "registration_challenge_invalid",
                                ApplicationErrorCategory.Authentication,
                                "The registration challenge is invalid or no longer active.")));
                }

                if (!replay)
                {
                    RegistrationMutations++;
                    challenge.TryConsume(
                        SHA256.HashData(Encoding.UTF8.GetBytes(request.RegistrationToken)),
                        _clock.UtcNow);
                }

                _registeredRequest ??= request;

                return Task.FromResult(CommandResult<ManagedInstanceRegistrationAcknowledgement>.Succeeded(
                    new(
                        request.ManagedEventInstanceId,
                        request.RegistrationAttemptId,
                        "Registered",
                        new Uri("https://event.example/api/management/"),
                        replay)));
            },
            cancellationToken);
    }

    private static bool SameSemanticRequest(
        CompleteManagedInstanceRegistrationCommand left,
        CompleteManagedInstanceRegistrationCommand right) =>
        left.ManagedEventInstanceId == right.ManagedEventInstanceId
        && left.RegistrationAttemptId == right.RegistrationAttemptId
        && left.EventInstanceId == right.EventInstanceId
        && string.Equals(left.RequestHash, right.RequestHash, StringComparison.Ordinal)
        && string.Equals(left.ManagementApiVersion, right.ManagementApiVersion, StringComparison.Ordinal)
        && string.Equals(left.EventVersion, right.EventVersion, StringComparison.Ordinal)
        && left.DeploymentMode == right.DeploymentMode
        && SameCredential(left.EventToControlPlaneCredential, right.EventToControlPlaneCredential)
        && SameCredential(left.ControlPlaneToEventCredential, right.ControlPlaneToEventCredential);

    private static bool SameCredential(
        ManagedInstanceCredentialInput left,
        ManagedInstanceCredentialInput right) =>
        string.Equals(left.KeyId, right.KeyId, StringComparison.Ordinal)
        && string.Equals(left.Secret, right.Secret, StringComparison.Ordinal)
        && left.Scopes.SequenceEqual(right.Scopes, StringComparer.Ordinal)
        && left.ExpiresAt == right.ExpiresAt;
}

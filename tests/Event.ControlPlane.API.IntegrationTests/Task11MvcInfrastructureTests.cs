// ABOUTME: Exercises MVC-compatible Application results, global HAL authorization, and NDJSON execution before controller conversion.
// ABOUTME: Proves HTTP parity, current-surface batching, fail-closed decisions, streaming, cancellation, and registration.

using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Event.ControlPlane.API.Evidence;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Evidence;
using Event.ControlPlane.Domain.Accounts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class Task11MvcInfrastructureTests
{
    [Test]
    public async Task MvcResultAndHalAdapters_AreAvailableAndRegisteredBeforeControllerConversion()
    {
        Assembly api = typeof(ApplicationResultHttpExtensions).Assembly;
        Type? actionResult = api.GetType(
            "Event.ControlPlane.API.Results.ControlPlaneHttpActionResult");
        Type? halFilter = api.GetType(
            "Event.ControlPlane.API.Infrastructure.ControlPlaneHalAuthorizationMvcFilter");
        MethodInfo? mapper = typeof(ApplicationResultHttpExtensions)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .SingleOrDefault(method => method.Name == "ToActionResult");
        var services = new ServiceCollection();
        services.AddControlPlaneApiPlatform(new ConfigurationBuilder().Build());
        using ServiceProvider provider = services.BuildServiceProvider();
        MvcOptions mvc = provider.GetRequiredService<IOptions<MvcOptions>>().Value;

        await Assert.That(actionResult).IsNotNull();
        await Assert.That(actionResult!.IsAssignableTo(typeof(ActionResult))).IsTrue();
        await Assert.That(halFilter).IsNotNull();
        await Assert.That(mapper).IsNotNull();
        await Assert.That(mvc.Filters
                .OfType<TypeFilterAttribute>()
                .Any(filter => filter.ImplementationType == halFilter))
            .IsTrue();
        await Assert.That(typeof(ControlPlaneMutationRelationMetadata).IsAssignableTo(typeof(Attribute)))
            .IsTrue();
    }

    [Test]
    public async Task MvcApplicationResults_PreserveSuccessAndFailureHttpContracts()
    {
        var fixture = await StartAppAsync(Task11DecisionMode.Allow);
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;

        using HttpResponseMessage success = await client.GetAsync("/task11/success");
        using JsonDocument successBody = JsonDocument.Parse(await success.Content.ReadAsStringAsync());
        await Assert.That(success.StatusCode).IsEqualTo(HttpStatusCode.Created);
        await Assert.That(success.Headers.Location?.OriginalString).IsEqualTo("/task11/created");
        await Assert.That(success.Headers.GetValues("X-Task11-Result").Single()).IsEqualTo("preserved");
        await Assert.That(success.Content.Headers.ContentType?.MediaType).IsEqualTo("application/json");
        await Assert.That(successBody.RootElement.GetProperty("value").GetString()).IsEqualTo("created");

        foreach ((string category, HttpStatusCode status) in FailureCases())
        {
            using HttpResponseMessage minimal = await SendWithCorrelationAsync(
                client,
                $"/task11/minimal/failure/{category}");
            using HttpResponseMessage mvc = await SendWithCorrelationAsync(
                client,
                $"/task11/failure/{category}");
            string minimalText = await minimal.Content.ReadAsStringAsync();
            string mvcText = await mvc.Content.ReadAsStringAsync();
            using JsonDocument minimalProblem = JsonDocument.Parse(minimalText);
            using JsonDocument mvcProblem = JsonDocument.Parse(mvcText);

            await Assert.That(minimal.StatusCode).IsEqualTo(status);
            await Assert.That(mvc.StatusCode).IsEqualTo(status);
            await Assert.That(minimal.Content.Headers.ContentType?.MediaType)
                .IsEqualTo("application/problem+json");
            await Assert.That(mvc.Content.Headers.ContentType?.MediaType)
                .IsEqualTo("application/problem+json");
            foreach (string property in new[] { "title", "type", "detail", "code" })
            {
                await Assert.That(mvcProblem.RootElement.GetProperty(property).GetString())
                    .IsEqualTo(minimalProblem.RootElement.GetProperty(property).GetString());
            }

            foreach (JsonDocument problem in new[] { minimalProblem, mvcProblem })
            {
                await Assert.That(problem.RootElement.GetProperty("traceId").GetString()).IsNotEmpty();
                await Assert.That(problem.RootElement.GetProperty("timestamp").GetDateTimeOffset())
                    .IsGreaterThan(DateTimeOffset.UnixEpoch);
                await Assert.That(problem.RootElement.GetProperty("correlationId").GetString())
                    .IsEqualTo("task11-correlation");
            }
        }
    }

    [Test]
    public async Task MvcObjectResult_UsesOneBatchAndRemovesOnlyDeniedMutationLinks()
    {
        var fixture = await StartAppAsync(Task11DecisionMode.Mixed);
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;

        using HttpResponseMessage response = await client.GetAsync("/task11/hal/object");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(fixture.ClientRecorder.BatchCalls).IsEqualTo(1);
        await Assert.That(fixture.ClientRecorder.LastBatch!.Items.Count).IsEqualTo(2);
        await AssertAuthorizedLinkShapeAsync(fixture.State.LastResource!);
    }

    [Test]
    public async Task MvcWrappedResult_FailsClosedForUnavailableAndIndeterminateDecisions()
    {
        foreach (Task11DecisionMode mode in new[]
                 {
                     Task11DecisionMode.Unavailable,
                     Task11DecisionMode.Indeterminate
                 })
        {
            var fixture = await StartAppAsync(mode);
            await using WebApplication app = fixture.App;
            using HttpClient client = fixture.Client;

            using HttpResponseMessage response = await client.GetAsync("/task11/hal/wrapped");
            string problemText = await response.Content.ReadAsStringAsync();
            await Assert.That(problemText).IsNotEmpty();
            using JsonDocument problem = JsonDocument.Parse(problemText);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
            await Assert.That(response.Content.Headers.ContentType?.MediaType)
                .IsEqualTo("application/problem+json");
            await Assert.That(problem.RootElement.GetProperty("code").GetString())
                .IsEqualTo("authorization_service_unavailable");
            await Assert.That(problem.RootElement.GetProperty("type").GetString())
                .IsEqualTo("urn:event-control-plane:problem:authorization_service_unavailable");
            await Assert.That(problem.RootElement.GetProperty("detail").GetString())
                .IsEqualTo("The authorization service could not determine the available actions.");
            await Assert.That(problem.RootElement.GetProperty("instance").GetString())
                .IsEqualTo("/task11/hal/wrapped");
            await Assert.That(problem.RootElement.GetProperty("traceId").GetString()).IsNotEmpty();
            await Assert.That(problem.RootElement.GetProperty("timestamp").GetDateTimeOffset())
                .IsGreaterThan(DateTimeOffset.UnixEpoch);
            await Assert.That(problem.RootElement.GetProperty("correlationId").GetString()).IsNotEmpty();
            await Assert.That(fixture.ClientRecorder.BatchCalls).IsEqualTo(1);
            await AssertFailClosedLinkShapeAsync(fixture.State.LastResource!);
        }
    }

    [Test]
    public async Task MvcNdjsonResult_PreservesStreamingDownloadAndCancellationContracts()
    {
        var fixture = await StartAppAsync(Task11DecisionMode.Allow);
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;

        using HttpResponseMessage response = await client.GetAsync(
            "/task11/ndjson",
            HttpCompletionOption.ResponseHeadersRead);
        string body = await response.Content.ReadAsStringAsync();
        int expectedBytes = Encoding.UTF8.GetByteCount(Task11MvcFixtureState.NdjsonBody);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/x-ndjson");
        await Assert.That(response.Content.Headers.ContentLength).IsEqualTo(expectedBytes);
        await Assert.That(response.Content.Headers.ContentDisposition?.ToString())
            .IsEqualTo("attachment; filename=\"task11-evidence.ndjson\"");
        await Assert.That(response.Headers.GetValues("X-Evidence-Record-Count").Single()).IsEqualTo("2");
        await Assert.That(response.Headers.GetValues("X-Evidence-Byte-Count").Single())
            .IsEqualTo(expectedBytes.ToString(CultureInfo.InvariantCulture));
        await Assert.That(response.Headers.GetValues("X-Evidence-Truncated").Single()).IsEqualTo("true");
        await Assert.That(response.Headers.GetValues("X-Evidence-Max-Records").Single()).IsEqualTo("1000");
        await Assert.That(response.Headers.GetValues("X-Evidence-Max-Bytes").Single()).IsEqualTo("1048576");
        await Assert.That(body).IsEqualTo(Task11MvcFixtureState.NdjsonBody);

        var recording = new RecordingWriteStream();
        var directContext = new DefaultHttpContext();
        using var active = new CancellationTokenSource();
        directContext.RequestAborted = active.Token;
        directContext.Response.Body = recording;
        await fixture.State.NdjsonResult.ExecuteAsync(directContext);
        await Assert.That(recording.WriteCount).IsEqualTo(2);
        await Assert.That(recording.Tokens.All(token => token == active.Token)).IsTrue();

        using var aborted = new CancellationTokenSource();
        aborted.Cancel();
        var cancelledContext = new DefaultHttpContext { RequestAborted = aborted.Token };
        cancelledContext.Response.Body = new MemoryStream();
        await Assert.That(async () => await fixture.State.NdjsonResult.ExecuteAsync(cancelledContext))
            .Throws<OperationCanceledException>();
    }

    private static async Task<(WebApplication App, HttpClient Client,
        Task11RecordingDecisionClient ClientRecorder, Task11MvcFixtureState State)> StartAppAsync(
        Task11DecisionMode mode)
    {
        var state = new Task11MvcFixtureState();
        var decisionClient = new Task11RecordingDecisionClient(mode);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseSerilog((_, _, configuration) => configuration
            .MinimumLevel.Fatal()
            .WriteTo.Console());
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddSingleton<ICurrentActor, Task11CurrentActor>();
        builder.Services.AddSingleton<ICerbosDecisionClient>(decisionClient);
        builder.Services.AddSingleton(state);
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(Task11MvcFixtureController).Assembly);
        WebApplication app = builder.Build();
        app.UseControlPlaneApiPlatform();
        app.MapControllers();
        app.MapGet("/task11/minimal/failure/{category}", (string category) =>
            Task11MvcFixtureState.Failure(category).ToHttpResult(TypedResults.Ok));
        app.ValidateMutationRelations();
        await app.StartAsync();
        return (
            app,
            new HttpClient { BaseAddress = new Uri(app.Urls.Single()) },
            decisionClient,
            state);
    }

    private static async Task<HttpResponseMessage> SendWithCorrelationAsync(
        HttpClient client,
        string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(ControlPlaneApiPlatformExtensions.CorrelationHeader, "task11-correlation");
        return await client.SendAsync(request);
    }

    private static IReadOnlyList<(string Category, HttpStatusCode Status)> FailureCases() =>
    [
        ("validation", HttpStatusCode.BadRequest),
        ("authentication", HttpStatusCode.Unauthorized),
        ("authorization", HttpStatusCode.Forbidden),
        ("not-found", HttpStatusCode.NotFound),
        ("conflict", HttpStatusCode.Conflict),
        ("dependency", HttpStatusCode.ServiceUnavailable),
        ("unexpected", HttpStatusCode.InternalServerError),
        ("rate-limited", HttpStatusCode.TooManyRequests)
    ];

    private static async Task AssertAuthorizedLinkShapeAsync(Task11HalResource resource)
    {
        await Assert.That(resource.Links).ContainsKey("self");
        await Assert.That(resource.Links).ContainsKey(ControlPlaneMutationRelations.Update);
        await Assert.That(resource.Links).DoesNotContainKey(ControlPlaneMutationRelations.Archive);
        await Assert.That(resource.Items[0].Links).ContainsKey("self");
        await Assert.That(resource.Items[0].Links).ContainsKey(ControlPlaneMutationRelations.Update);
    }

    private static async Task AssertFailClosedLinkShapeAsync(Task11HalResource resource)
    {
        await Assert.That(resource.Links).ContainsKey("self");
        await Assert.That(resource.Links).DoesNotContainKey(ControlPlaneMutationRelations.Update);
        await Assert.That(resource.Links).DoesNotContainKey(ControlPlaneMutationRelations.Archive);
        await Assert.That(resource.Items[0].Links).ContainsKey("self");
        await Assert.That(resource.Items[0].Links).DoesNotContainKey(ControlPlaneMutationRelations.Update);
    }

    private sealed class RecordingWriteStream : MemoryStream
    {
        public int WriteCount { get; private set; }
        public List<CancellationToken> Tokens { get; } = [];

        public override ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            WriteCount++;
            Tokens.Add(cancellationToken);
            return base.WriteAsync(buffer, cancellationToken);
        }
    }
}

[ApiController]
public sealed class Task11MvcFixtureController(Task11MvcFixtureState state) : ControllerBase
{
    [HttpGet("task11/success")]
    public ActionResult Success()
    {
        Response.Headers["X-Task11-Result"] = "preserved";
        return CommandResult<Task11Payload>
            .Succeeded(new Task11Payload("created"))
            .ToActionResult(value => TypedResults.Created("/task11/created", value));
    }

    [HttpGet("task11/failure/{category}")]
    public ActionResult Failure(string category) =>
        Task11MvcFixtureState.Failure(category).ToActionResult(TypedResults.Ok);

    [HttpGet("task11/hal/object")]
    public IActionResult HalObject() => Ok(state.CreateResource());

    [HttpGet("task11/hal/wrapped")]
    public ActionResult HalWrapped() =>
        CommandResult<Task11HalResource>
            .Succeeded(state.CreateResource())
            .ToActionResult(TypedResults.Ok);

    [HttpGet("task11/ndjson")]
    public ActionResult Ndjson() =>
        CommandResult<OperationalEvidenceExportView>
            .Succeeded(state.Export)
            .ToActionResult(_ => state.NdjsonResult);

    [HttpPut("task11/mutation")]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.Update, "PUT")]
    public IActionResult Mutation() => NoContent();
}

public sealed class Task11MvcFixtureState
{
    private static readonly Guid PartnerId =
        Guid.Parse("01981f71-0000-7000-8000-000000000001");
    private static readonly Guid CustomerId =
        Guid.Parse("01981f71-0000-7000-8000-000000000002");
    private static readonly byte[][] Lines =
    [
        Encoding.UTF8.GetBytes("{\"recordType\":\"audit\"}\n"),
        Encoding.UTF8.GetBytes("{\"recordType\":\"commercial-attribution\"}\n")
    ];

    public const string NdjsonBody =
        "{\"recordType\":\"audit\"}\n{\"recordType\":\"commercial-attribution\"}\n";

    public OperationalEvidenceExportView Export { get; } = new(
        Lines,
        Lines.Length,
        Lines.Sum(line => line.Length),
        true);

    internal OperationalEvidenceNdjsonResult NdjsonResult =>
        new(Export, "task11-evidence.ndjson");

    public Task11HalResource? LastResource { get; private set; }

    public Task11HalResource CreateResource()
    {
        var rootLinks = new Dictionary<string, ControlPlaneHalLink>
        {
            ["self"] = new("/api/customers/1", HttpMethods.Get)
        };
        var itemLinks = new Dictionary<string, ControlPlaneHalLink>
        {
            ["self"] = new("/api/customers/1", HttpMethods.Get)
        };
        CerbosResourceFacts facts = new(CustomerId, PartnerId, CustomerId, "active");
        ControlPlaneMutationRelations.Add(
            rootLinks,
            ControlPlaneMutationRelations.Update,
            "/api/customers/1",
            HttpMethods.Put,
            "customer_account",
            resourceFacts: facts);
        ControlPlaneMutationRelations.Add(
            rootLinks,
            ControlPlaneMutationRelations.Archive,
            "/api/customers/1/archive",
            HttpMethods.Post,
            "customer_account",
            resourceFacts: facts);
        ControlPlaneMutationRelations.Add(
            itemLinks,
            ControlPlaneMutationRelations.Update,
            "/api/customers/1",
            HttpMethods.Put,
            "customer_account",
            resourceFacts: facts);
        return LastResource = new Task11HalResource(
            [new Task11HalItem(itemLinks)],
            rootLinks);
    }

    public static CommandResult<Task11Payload> Failure(string category)
    {
        (string code, ApplicationErrorCategory errorCategory) = category switch
        {
            "validation" => ("task11_validation", ApplicationErrorCategory.Validation),
            "authentication" => ("task11_authentication", ApplicationErrorCategory.Authentication),
            "authorization" => ("task11_authorization", ApplicationErrorCategory.Authorization),
            "not-found" => ("task11_not_found", ApplicationErrorCategory.NotFound),
            "conflict" => ("task11_conflict", ApplicationErrorCategory.Conflict),
            "dependency" => ("task11_dependency", ApplicationErrorCategory.Dependency),
            "unexpected" => ("task11_unexpected", ApplicationErrorCategory.Unexpected),
            "rate-limited" => ("coolify_rate_limited", ApplicationErrorCategory.Dependency),
            _ => throw new ArgumentOutOfRangeException(nameof(category))
        };
        return CommandResult<Task11Payload>.Failed(new ApplicationError(
            code,
            errorCategory,
            "The Task 11 failure is redacted."));
    }
}

public sealed record Task11Payload(string Value);

public sealed record Task11HalResource(
    IReadOnlyList<Task11HalItem> Items,
    [property: JsonPropertyName("_links")]
    IDictionary<string, ControlPlaneHalLink> Links);

public sealed record Task11HalItem(
    [property: JsonPropertyName("_links")]
    IDictionary<string, ControlPlaneHalLink> Links);

public enum Task11DecisionMode
{
    Allow,
    Mixed,
    Unavailable,
    Indeterminate
}

public sealed class Task11RecordingDecisionClient(Task11DecisionMode mode) : ICerbosDecisionClient
{
    public int BatchCalls { get; private set; }
    public CerbosBatchCheck? LastBatch { get; private set; }

    public Task<CerbosDecisionResult> CheckAsync(
        CerbosCheck check,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<CerbosBatchDecisionResult> CheckBatchAsync(
        CerbosBatchCheck check,
        CancellationToken cancellationToken)
    {
        BatchCalls++;
        LastBatch = check;
        CerbosBatchDecision[] decisions = mode == Task11DecisionMode.Indeterminate
            ? [new CerbosBatchDecision(check.Items[0].CorrelationId, CerbosDecisionOutcome.Allow)]
            : check.Items.Select(item => new CerbosBatchDecision(
                item.CorrelationId,
                mode switch
                {
                    Task11DecisionMode.Unavailable => CerbosDecisionOutcome.Unavailable,
                    Task11DecisionMode.Mixed when item.Action.Value == "archive" =>
                        CerbosDecisionOutcome.Deny,
                    _ => CerbosDecisionOutcome.Allow
                })).ToArray();
        return Task.FromResult(new CerbosBatchDecisionResult(decisions));
    }
}

public sealed class Task11CurrentActor : ICurrentActor
{
    public bool IsAuthenticated => true;
    public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
    public string Subject => "operator-subject";
    public Guid? PartnerAccountId => Guid.Parse("01981f71-0000-7000-8000-000000000001");
    public IReadOnlySet<string> Roles { get; } = new HashSet<string> { OperatorRole.Owner.ToString() };
    public IReadOnlySet<string> Scopes { get; } = new HashSet<string> { "control-plane.operator" };
    public Guid? SupportGrantId => null;
    public Guid? OperatorAccountId => Guid.Parse("01981f71-0000-7000-8000-000000000003");
    public OperatorAccountStatus? OperatorStatus => OperatorAccountStatus.Active;
}

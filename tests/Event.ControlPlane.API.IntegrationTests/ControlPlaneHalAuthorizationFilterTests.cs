// ABOUTME: Verifies nested HAL mutation links are filtered through one bounded Cerbos batch.
// ABOUTME: Proves malformed, denied, and unavailable actions fail closed while GET navigation remains visible.

using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Domain.Accounts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using System.Collections.ObjectModel;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class ControlPlaneHalAuthorizationFilterTests
{
    private static readonly Guid PartnerId = Guid.Parse("01981f71-0000-7000-8000-000000000001");
    private static readonly Guid CustomerId = Guid.Parse("01981f71-0000-7000-8000-000000000002");

    [Test]
    public async Task NestedCandidates_UseOneBatchAndRemoveOnlyDeniedMutations()
    {
        var client = new RecordingDecisionClient(item =>
            item.Action.Value == "archive" ? CerbosDecisionOutcome.Deny : CerbosDecisionOutcome.Allow);
        var filter = new ControlPlaneHalAuthorizationFilter(new TestActor(), client);
        NestedResource resource = BuildNestedResource();

        object? result = await filter.AuthorizeResultAsync(TypedResults.Ok(resource), CancellationToken.None);

        await Assert.That(result).IsTypeOf<Ok<NestedResource>>();
        await Assert.That(client.BatchCalls).IsEqualTo(1);
        await Assert.That(client.LastBatch!.Items.Count).IsEqualTo(2);
        await Assert.That(resource.Links).ContainsKey("self");
        await Assert.That(resource.Links).ContainsKey(ControlPlaneMutationRelations.Update);
        await Assert.That(resource.Links).DoesNotContainKey(ControlPlaneMutationRelations.Archive);
        await Assert.That(resource.Items[0].Links).ContainsKey("self");
        await Assert.That(resource.Items[0].Links).ContainsKey(ControlPlaneMutationRelations.Update);
    }

    [Test]
    public async Task UnavailableBatch_Returns503AndRemovesEveryMutationLink()
    {
        var client = new RecordingDecisionClient(_ => CerbosDecisionOutcome.Unavailable);
        var filter = new ControlPlaneHalAuthorizationFilter(new TestActor(), client);
        NestedResource resource = BuildNestedResource();

        object? result = await filter.AuthorizeResultAsync(TypedResults.Ok(resource), CancellationToken.None);

        await Assert.That(result).IsAssignableTo<IStatusCodeHttpResult>();
        await Assert.That(((IStatusCodeHttpResult)result!).StatusCode)
            .IsEqualTo(StatusCodes.Status503ServiceUnavailable);
        await Assert.That(client.BatchCalls).IsEqualTo(1);
        await Assert.That(resource.Links).ContainsKey("self");
        await Assert.That(resource.Links).DoesNotContainKey(ControlPlaneMutationRelations.Update);
        await Assert.That(resource.Links).DoesNotContainKey(ControlPlaneMutationRelations.Archive);
        await Assert.That(resource.Items[0].Links).ContainsKey("self");
        await Assert.That(resource.Items[0].Links).DoesNotContainKey(ControlPlaneMutationRelations.Update);
    }

    [Arguments(ControlPlaneMutationRelations.Update, "PUT")]
    [Arguments("unregistered-mutation", "POST")]
    [Arguments(ControlPlaneMutationRelations.Update, "POST")]
    [Arguments(ControlPlaneMutationRelations.Update, "GET")]
    [Test]
    public async Task RawOrMethodMismatchedMutationLink_RejectsTheEntireResponse(
        string relation,
        string method)
    {
        var client = new RecordingDecisionClient(_ => CerbosDecisionOutcome.Allow);
        var filter = new ControlPlaneHalAuthorizationFilter(new TestActor(), client);
        var resource = new NestedResource(
            [],
            new Dictionary<string, ControlPlaneHalLink>
            {
                ["self"] = new("/api/customers/1", HttpMethods.Get),
                [relation] = new("/api/customers/1", method)
            });

        object? result = await filter.AuthorizeResultAsync(
            TypedResults.Ok(resource),
            CancellationToken.None);

        await Assert.That(result).IsAssignableTo<IStatusCodeHttpResult>();
        await Assert.That(((IStatusCodeHttpResult)result!).StatusCode)
            .IsEqualTo(StatusCodes.Status500InternalServerError);
        await Assert.That(client.BatchCalls).IsEqualTo(0);
    }

    [Test]
    public async Task CandidateRegisteredForAnotherRelation_RejectsTheEntireResponse()
    {
        var client = new RecordingDecisionClient(_ => CerbosDecisionOutcome.Allow);
        var filter = new ControlPlaneHalAuthorizationFilter(new TestActor(), client);
        NestedResource resource = BuildNestedResource();
        ControlPlaneHalLink update = resource.Links[ControlPlaneMutationRelations.Update];
        resource.Links.Remove(ControlPlaneMutationRelations.Update);
        resource.Links[ControlPlaneMutationRelations.Archive] = update;

        object? result = await filter.AuthorizeResultAsync(
            TypedResults.Ok(resource),
            CancellationToken.None);

        await Assert.That(result).IsAssignableTo<IStatusCodeHttpResult>();
        await Assert.That(((IStatusCodeHttpResult)result!).StatusCode)
            .IsEqualTo(StatusCodes.Status500InternalServerError);
        await Assert.That(client.BatchCalls).IsEqualTo(0);
    }

    [Test]
    public async Task ForgedCandidateOutsideAuthorizationCatalog_RejectsTheEntireResponse()
    {
        var client = new RecordingDecisionClient(_ => CerbosDecisionOutcome.Allow);
        var filter = new ControlPlaneHalAuthorizationFilter(new TestActor(), client);
        ControlPlaneAuthorizationCatalogEntry registered = ControlPlaneAuthorizationCatalog.Entries.Single(
            entry => entry.MutationRelation == ControlPlaneMutationRelations.Update
                && entry.ResourceKind == "customer_account");
        var resource = new NestedResource(
            [],
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneMutationRelations.Update] = new(
                    "/api/customers/1",
                    HttpMethods.Put)
                {
                    AuthorizationCandidate = new CerbosHalAuthorizationCandidate(
                        registered with { Operation = "forged-operation" },
                        new CerbosResourceFacts(CustomerId, PartnerId, CustomerId, "active"))
                }
            });

        object? result = await filter.AuthorizeResultAsync(
            TypedResults.Ok(resource),
            CancellationToken.None);

        await Assert.That(result).IsAssignableTo<IStatusCodeHttpResult>();
        await Assert.That(((IStatusCodeHttpResult)result!).StatusCode)
            .IsEqualTo(StatusCodes.Status500InternalServerError);
        await Assert.That(client.BatchCalls).IsEqualTo(0);
    }

    [Test]
    public async Task UnregisteredGetNavigation_RemainsVisibleWithoutAuthorizationCall()
    {
        var client = new RecordingDecisionClient(_ => CerbosDecisionOutcome.Allow);
        var filter = new ControlPlaneHalAuthorizationFilter(new TestActor(), client);
        var resource = new NestedResource(
            [],
            new Dictionary<string, ControlPlaneHalLink>
            {
                ["self"] = new("/api/customers/1", HttpMethods.Get),
                ["summary"] = new("/api/customers/1/summary", HttpMethods.Get)
            });

        object? result = await filter.AuthorizeResultAsync(
            TypedResults.Ok(resource),
            CancellationToken.None);

        await Assert.That(result).IsTypeOf<Ok<NestedResource>>();
        await Assert.That(resource.Links).ContainsKey("summary");
        await Assert.That(client.BatchCalls).IsEqualTo(0);
    }

    [Test]
    public async Task ReadOnlyMutationGraph_RejectsInsteadOfBypassingDeniedLinkRemoval()
    {
        var client = new RecordingDecisionClient(_ => CerbosDecisionOutcome.Allow);
        var filter = new ControlPlaneHalAuthorizationFilter(new TestActor(), client);
        NestedResource mutable = BuildNestedResource();
        var resource = new ReadOnlyNestedResource(
            new ReadOnlyDictionary<string, ControlPlaneHalLink>(
                new Dictionary<string, ControlPlaneHalLink>(mutable.Links)));

        object? result = await filter.AuthorizeResultAsync(
            TypedResults.Ok(resource),
            CancellationToken.None);

        await Assert.That(result).IsAssignableTo<IStatusCodeHttpResult>();
        await Assert.That(((IStatusCodeHttpResult)result!).StatusCode)
            .IsEqualTo(StatusCodes.Status500InternalServerError);
        await Assert.That(client.BatchCalls).IsEqualTo(0);
    }

    private static NestedResource BuildNestedResource()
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
        return new NestedResource([new NestedItem(itemLinks)], rootLinks);
    }

    private sealed record NestedResource(
        IReadOnlyList<NestedItem> Items,
        IDictionary<string, ControlPlaneHalLink> Links);

    private sealed record NestedItem(IDictionary<string, ControlPlaneHalLink> Links);

    private sealed record ReadOnlyNestedResource(
        IReadOnlyDictionary<string, ControlPlaneHalLink> Links);

    private sealed class RecordingDecisionClient(
        Func<CerbosBatchCheckItem, CerbosDecisionOutcome> decide) : ICerbosDecisionClient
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
            return Task.FromResult(new CerbosBatchDecisionResult(
                check.Items.Select(item => new CerbosBatchDecision(item.CorrelationId, decide(item))).ToArray()));
        }
    }

    private sealed class TestActor : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string Subject => "operator-subject";
        public Guid? PartnerAccountId => PartnerId;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string> { OperatorRole.Owner.ToString() };
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string> { "control-plane.operator" };
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId => Guid.Parse("01981f71-0000-7000-8000-000000000003");
        public OperatorAccountStatus? OperatorStatus => OperatorAccountStatus.Active;
    }
}

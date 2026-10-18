// ABOUTME: Characterizes the secret-free webhook publication page and its HAL-gated resolution action.
// ABOUTME: Proves stale links hide operator commands and valid snapshots dispatch exact service arguments.

using Bunit;
using Event.ControlPlane.Client.Contracts;
using Event.ControlPlane.Client.Services;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed partial class ControlPlanePageRenderingCharacterizationTests
{
    [Test]
    public async Task WebhookPage_ValidResolveHalDispatchesReasonWithoutRenderingTransportSecrets()
    {
        await using var context = CreateContext();
        var publication = WebhookPublication(
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Retry] = new(
                    "/api/webhooks/publications/01980b25-6400-7000-8000-000000000631/retry",
                    "POST"),
                [ControlPlaneLinkRelations.Resolve] = new(
                    "/api/webhooks/publications/01980b25-6400-7000-8000-000000000631/resolve",
                    "POST")
            });
        var resolved = publication with
        {
            ResolvedAt = new DateTimeOffset(2026, 7, 19, 16, 0, 0, TimeSpan.Zero),
            ResolutionReason = "Manual recovery completed.",
            Links = ControlPlaneHal.EmptyLinks
        };
        var service = Fake<IControlPlaneWebhookPublicationService>(
            (nameof(IControlPlaneWebhookPublicationService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneWebhookPublication>(
                    [publication], 1, 25, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneWebhookPublicationService.GetAsync), ControlPlaneResult.Success(publication)),
            (nameof(IControlPlaneWebhookPublicationService.ResolveAsync), ControlPlaneResult.Success(resolved)));
        context.Services.AddSingleton(service);
        context.Render<MudPopoverProvider>();
        var proxy = (FocusedServiceProxy<IControlPlaneWebhookPublicationService>)(object)service;

        var page = context.Render(Page("ControlPlaneWebhookPublicationsPage"));
        page.Find("button.control-plane-webhooks__select").Click();

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Webhooks");
        await Assert.That(page.Markup).Contains("deployment.failed");
        await Assert.That(page.Markup).DoesNotContain("private-provider-token");
        await Assert.That(page.Markup).DoesNotContain("canonicalPayload");
        page.Find("input").Change("Manual recovery completed.");
        page.FindAll("button").Single(button => button.TextContent.Trim() == "Resolve dead letter").Click();

        await Assert.That(proxy.Calls[nameof(IControlPlaneWebhookPublicationService.ResolveAsync)])
            .IsEqualTo(1);
        await Assert.That(proxy.LastArguments[nameof(IControlPlaneWebhookPublicationService.ResolveAsync)][0])
            .IsEqualTo(publication.Id);
        await Assert.That(proxy.LastArguments[nameof(IControlPlaneWebhookPublicationService.ResolveAsync)][1])
            .IsEqualTo("Manual recovery completed.");
        await Assert.That(page.Markup).Contains("Dead-letter publication resolved.");
    }

    [Test]
    public async Task WebhookPage_StaleMutationLinksNeverRenderActions()
    {
        await using var context = CreateContext();
        var publication = WebhookPublication(
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Retry] = new(
                    "/api/webhooks/publications/01980b25-6400-7000-8000-000000000999/retry",
                    "POST"),
                [ControlPlaneLinkRelations.Resolve] = new(
                    "/api/webhooks/publications/01980b25-6400-7000-8000-000000000631/resolve",
                    "PUT")
            });
        context.Services.AddSingleton(Fake<IControlPlaneWebhookPublicationService>(
            (nameof(IControlPlaneWebhookPublicationService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneWebhookPublication>(
                    [publication], 1, 25, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneWebhookPublicationService.GetAsync), ControlPlaneResult.Success(publication))));

        var page = context.Render(Page("ControlPlaneWebhookPublicationsPage"));
        page.Find("button.control-plane-webhooks__select").Click();

        await Assert.That(page.FindAll("button").Count(button =>
            button.TextContent.Trim() is "Retry delivery" or "Resolve dead letter")).IsEqualTo(0);
    }

    [Test]
    public async Task WebhookPage_ChangedSelectionDuringConfirmationBlocksRetryDispatch()
    {
        await using var context = CreateContext();
        Guid firstId = Guid.Parse("01980b25-6400-7000-8000-000000000631");
        Guid secondId = Guid.Parse("01980b25-6400-7000-8000-000000000632");
        var first = WebhookPublication(RetryLinks(firstId));
        var second = first with { Id = secondId, EventType = "deployment.provisioned", Links = RetryLinks(secondId) };
        var service = new WebhookSelectionService(first, second);
        context.Services.AddSingleton<IControlPlaneWebhookPublicationService>(service);
        var dialog = DeferredDialogService.Create();
        context.Services.AddSingleton<IDialogService>(dialog.Service);
        context.Render<MudPopoverProvider>();
        var page = context.Render(Page("ControlPlaneWebhookPublicationsPage"));
        page.FindAll("button.control-plane-webhooks__select")[0].Click();

        Task retry = page.FindAll("button")
            .Single(button => button.TextContent.Trim() == "Retry delivery")
            .ClickAsync(new());
        await page.WaitForStateAsync(() => dialog.ShowCount == 1);
        page.FindAll("button.control-plane-webhooks__select")[1].Click();
        await page.WaitForStateAsync(() => page.Markup.Contains("deployment.provisioned", StringComparison.Ordinal));
        dialog.Complete(accepted: true);
        await retry;

        await Assert.That(service.RetryIds).IsEmpty();
    }

    private static ControlPlaneWebhookPublication WebhookPublication(
        IReadOnlyDictionary<string, ControlPlaneHalLink> links) =>
        new(
            Guid.Parse("01980b25-6400-7000-8000-000000000631"),
            Guid.Parse("01980b25-6400-7000-8000-000000000632"),
            Guid.Parse("01980b25-6400-7000-8000-000000000633"),
            "customer",
            Guid.Parse("01980b25-6400-7000-8000-000000000633"),
            "deployment.failed",
            1,
            "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
            128,
            ControlPlaneWebhookPublicationStatus.DeadLettered,
            8,
            new DateTimeOffset(2026, 7, 18, 10, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 7, 18, 10, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 7, 19, 10, 0, 0, TimeSpan.Zero),
            null,
            "provider-unavailable",
            null,
            new DateTimeOffset(2026, 7, 19, 10, 0, 0, TimeSpan.Zero),
            null,
            null,
            null,
            null,
            links);

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> RetryLinks(Guid publicationId) =>
        new Dictionary<string, ControlPlaneHalLink>
        {
            [ControlPlaneLinkRelations.Retry] = new(
                $"/api/webhooks/publications/{publicationId:D}/retry",
                "POST")
        };

    private sealed class WebhookSelectionService(params ControlPlaneWebhookPublication[] publications)
        : IControlPlaneWebhookPublicationService
    {
        private readonly IReadOnlyDictionary<Guid, ControlPlaneWebhookPublication> _publications =
            publications.ToDictionary(publication => publication.Id);

        public List<Guid> RetryIds { get; } = [];

        public Task<ControlPlaneResult<ControlPlanePage<ControlPlaneWebhookPublication>>> ListAsync(
            int pageNumber = 1,
            int pageSize = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneWebhookPublication>(
                    publications,
                    pageNumber,
                    pageSize,
                    publications.Length,
                    1,
                    ControlPlaneHal.EmptyLinks)));

        public Task<ControlPlaneResult<ControlPlaneWebhookPublication>> GetAsync(
            Guid publicationId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(ControlPlaneResult.Success(_publications[publicationId]));

        public Task<ControlPlaneResult<ControlPlaneWebhookPublication>> RetryAsync(
            Guid publicationId,
            CancellationToken cancellationToken = default)
        {
            RetryIds.Add(publicationId);
            return Task.FromResult(ControlPlaneResult.Success(_publications[publicationId]));
        }

        public Task<ControlPlaneResult<ControlPlaneWebhookPublication>> ResolveAsync(
            Guid publicationId,
            string reason,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}

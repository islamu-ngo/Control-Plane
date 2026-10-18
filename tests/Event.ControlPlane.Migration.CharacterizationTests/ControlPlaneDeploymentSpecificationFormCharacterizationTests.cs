// ABOUTME: Pins deployment form submission and desired-state secret redaction before schema extensions.
// ABOUTME: Exercises the real MudBlazor form and deployment page without provider or browser dependencies.

using Bunit;
using Event.ControlPlane.Client.Contracts;
using Event.ControlPlane.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions;

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed partial class ControlPlanePageRenderingCharacterizationTests
{
    [Test]
    public async Task DeploymentSpecificationForm_BaselineSubmitsLoadedSpecificationOnce()
    {
        await using var context = CreateContext();
        context.Render<MudPopoverProvider>();
        var expected = DeploymentSpecification();
        ControlPlaneDeploymentSpecification? submitted = null;
        EventCallback<ControlPlaneDeploymentSpecification> callback = EventCallback.Factory.Create(
            this,
            (ControlPlaneDeploymentSpecification specification) => submitted = specification);

        var form = context.Render(Page(
            "ControlPlaneDeploymentSpecificationForm",
            ("Specification", expected),
            ("OnSubmit", callback)));
        form.Find("button[aria-label='Create preview']").Click();

        form.WaitForAssertion(() =>
        {
            if (submitted is null)
            {
                throw new InvalidOperationException("The loaded deployment form did not submit.");
            }
        });
        await Assert.That(submitted).IsEqualTo(expected);
    }

    [Test]
    public async Task DeploymentsDesiredState_BaselineShowsOnlySecretConfigurationState()
    {
        await using var context = CreateContext();
        var deploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000701");
        var specification = DeploymentSpecification(
            ControlPlaneLocationPrivacyErasureDurabilityMode.RetainedAuthority,
            SecretReferenceCanaries[8]);
        var deployment = new ControlPlaneDeployment(
            deploymentId,
            Guid.Parse("01980b25-6400-7000-8000-000000000702"),
            Guid.Parse("01980b25-6400-7000-8000-000000000703"),
            "Redacted deployment",
            ControlPlaneDeploymentStatus.Draft,
            1,
            specification,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.LatestRevision] = new(
                    $"/api/event-deployments/{deploymentId}/revisions/latest",
                    "GET")
            });
        context.Services.AddSingleton(Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneDeployment>(
                    [deployment], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneDeploymentService.GetAsync), ControlPlaneResult.Success(deployment)),
            (nameof(IControlPlaneDeploymentService.GetLatestRevisionAsync), ControlPlaneResult.Success(
                Revision(deploymentId, ControlPlaneHal.EmptyLinks)))));
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        context.Render<MudPopoverProvider>();

        var page = context.Render(Page("ControlPlaneDeploymentsPage"));
        page.Find("button[aria-label='Review Redacted deployment']").Click();

        await Assert.That(page.Markup).Contains("Desired state");
        await Assert.That(page.Markup).Contains("Retained authority");
        await Assert.That(page.Markup).Contains("Configured");
        var details = page.FindAll("section.control-plane-panel").Single(element =>
            element.QuerySelector("h2")?.TextContent == "Redacted deployment");
        await Assert.That(details.ClassList)
            .Contains("control-plane-panel--single-compact-action");
        var header = details.QuerySelector(":scope > .control-plane-panel__header")!;
        await Assert.That(header.Children.Length).IsEqualTo(2);
        await Assert.That(header.Children[1].QuerySelector(
            "button[aria-label='Close deployment details']")).IsNotNull();
        foreach (string secretReference in SecretReferenceCanaries)
        {
            await Assert.That(page.Markup).DoesNotContain(secretReference);
        }
    }

    [Test]
    public async Task DeploymentSpecificationForm_DefaultExplainsApplicationDatabaseAndOffersExactlyTwoModes()
    {
        await using var context = CreateContext();
        context.Render<MudPopoverProvider>();

        var form = context.Render(Page("ControlPlaneDeploymentSpecificationForm"));
        var mode = form.FindComponents<MudSelect<ControlPlaneLocationPrivacyErasureDurabilityMode>>()
            .Single(component => component.Instance.Label == "Erasure durability");

        await Assert.That(mode.Instance.GetState(component => component.Value))
            .IsEqualTo(ControlPlaneLocationPrivacyErasureDurabilityMode.ApplicationDatabase);
        await Assert.That(Enum.GetValues<ControlPlaneLocationPrivacyErasureDurabilityMode>())
            .IsEquivalentTo(
            [
                ControlPlaneLocationPrivacyErasureDurabilityMode.ApplicationDatabase,
                ControlPlaneLocationPrivacyErasureDurabilityMode.RetainedAuthority
            ]);
        await Assert.That(
            form.FindComponents<MudSelectItem<ControlPlaneLocationPrivacyErasureDurabilityMode>>().Count)
            .IsEqualTo(2);
        await Assert.That(form.Markup)
            .Contains("Transactional erasure without pre-erasure-backup replay protection.");
        await Assert.That(form.Markup)
            .DoesNotContain("An independent retained authority is replayed before traffic.");
        await Assert.That(form.FindComponents<MudTextField<string>>().Count(component =>
            component.Instance.Label == "Authority secret reference")).IsEqualTo(0);
    }

    [Test]
    public async Task DeploymentSpecificationForm_RetainedModeRequiresOpaqueReferenceAndClearsItOnDefault()
    {
        await using var context = CreateContext();
        context.Render<MudPopoverProvider>();
        ControlPlaneDeploymentSpecification? submitted = null;
        EventCallback<ControlPlaneDeploymentSpecification> callback = EventCallback.Factory.Create(
            this,
            (ControlPlaneDeploymentSpecification specification) => submitted = specification);
        var form = context.Render(Page(
            "ControlPlaneDeploymentSpecificationForm",
            ("Specification", DeploymentSpecification()),
            ("OnSubmit", callback)));
        var mode = form.FindComponents<MudSelect<ControlPlaneLocationPrivacyErasureDurabilityMode>>()
            .Single(component => component.Instance.Label == "Erasure durability");

        await form.InvokeAsync(() => mode.Instance.ValueChanged.InvokeAsync(
            ControlPlaneLocationPrivacyErasureDurabilityMode.RetainedAuthority));
        var authority = form.FindComponents<MudTextField<string>>().Single(component =>
            component.Instance.Label == "Authority secret reference");
        await Assert.That(form.Markup)
            .DoesNotContain("Transactional erasure without pre-erasure-backup replay protection.");
        await Assert.That(form.Markup)
            .Contains("An independent retained authority is replayed before traffic.");
        var authorityInput = authority.Find("input");
        await Assert.That(authority.Find("label").GetAttribute("for"))
            .IsEqualTo(authorityInput.GetAttribute("id"));
        await Assert.That(authorityInput.GetAttribute("type")).IsEqualTo("password");
        await Assert.That(authorityInput.HasAttribute("required")).IsTrue();
        await Assert.That(authorityInput.GetAttribute("aria-required")).IsEqualTo("true");
        form.Find("button[aria-label='Create preview']").Click();
        await Assert.That(submitted).IsNull();
        await Assert.That(form.Markup).Contains("secret://");
        await Assert.That(form.FindAll("[role='alert']").Count).IsEqualTo(1);

        await form.InvokeAsync(() => authority.Instance.ValueChanged.InvokeAsync(
            "secret://retained-authority/ui-canary"));
        await form.InvokeAsync(() => mode.Instance.ValueChanged.InvokeAsync(
            ControlPlaneLocationPrivacyErasureDurabilityMode.ApplicationDatabase));
        await Assert.That(form.FindComponents<MudTextField<string>>().Count(component =>
            component.Instance.Label == "Authority secret reference")).IsEqualTo(0);
        form.Find("button[aria-label='Create preview']").Click();
        form.WaitForAssertion(() =>
        {
            if (submitted is null)
            {
                throw new InvalidOperationException("The application-database specification did not submit.");
            }
        });
        await Assert.That(submitted!.LocationPrivacyErasureDurabilityMode)
            .IsEqualTo(ControlPlaneLocationPrivacyErasureDurabilityMode.ApplicationDatabase);
        await Assert.That(submitted.Secrets.LocationPrivacyAuthority).IsNull();
    }

    [Arguments(null)]
    [Arguments("")]
    [Arguments("postgresql://authority.invalid/database")]
    [Arguments("secret://authority/path?token=leak")]
    [Test]
    public async Task DeploymentSpecificationForm_InvalidRetainedReferenceNeverDispatches(
        string? authorityReference)
    {
        await using var context = CreateContext();
        context.Render<MudPopoverProvider>();
        var submissions = 0;
        EventCallback<ControlPlaneDeploymentSpecification> callback = EventCallback.Factory.Create(
            this,
            (ControlPlaneDeploymentSpecification _) => submissions++);
        var form = context.Render(Page(
            "ControlPlaneDeploymentSpecificationForm",
            ("Specification", DeploymentSpecification()),
            ("OnSubmit", callback)));
        var mode = form.FindComponents<MudSelect<ControlPlaneLocationPrivacyErasureDurabilityMode>>()
            .Single(component => component.Instance.Label == "Erasure durability");
        await form.InvokeAsync(() => mode.Instance.ValueChanged.InvokeAsync(
            ControlPlaneLocationPrivacyErasureDurabilityMode.RetainedAuthority));
        var authority = form.FindComponents<MudTextField<string>>().Single(component =>
            component.Instance.Label == "Authority secret reference");
        await form.InvokeAsync(() => authority.Instance.ValueChanged.InvokeAsync(authorityReference));

        form.Find("button[aria-label='Create preview']").Click();

        await Assert.That(submissions).IsEqualTo(0);
        await Assert.That(form.Markup).Contains("secret://");
    }

    [Test]
    public async Task DeploymentSpecificationForm_LoadedRetainedIntentRepopulatesAndSubmits()
    {
        await using var context = CreateContext();
        context.Render<MudPopoverProvider>();
        var expected = DeploymentSpecification(
            ControlPlaneLocationPrivacyErasureDurabilityMode.RetainedAuthority,
            "secret://retained-authority/repreview");
        ControlPlaneDeploymentSpecification? submitted = null;
        EventCallback<ControlPlaneDeploymentSpecification> callback = EventCallback.Factory.Create(
            this,
            (ControlPlaneDeploymentSpecification specification) => submitted = specification);

        var form = context.Render(Page(
            "ControlPlaneDeploymentSpecificationForm",
            ("Specification", expected),
            ("SubmitLabel", "Create revision preview"),
            ("OnSubmit", callback)));

        var mode = form.FindComponents<MudSelect<ControlPlaneLocationPrivacyErasureDurabilityMode>>()
            .Single(component => component.Instance.Label == "Erasure durability");
        var authority = form.FindComponents<MudTextField<string>>().Single(component =>
            component.Instance.Label == "Authority secret reference");
        await Assert.That(mode.Instance.GetState(component => component.Value))
            .IsEqualTo(ControlPlaneLocationPrivacyErasureDurabilityMode.RetainedAuthority);
        await Assert.That(authority.Instance.GetState(component => component.Value))
            .IsEqualTo("secret://retained-authority/repreview");
        form.Find("button[aria-label='Create revision preview']").Click();
        form.WaitForAssertion(() =>
        {
            if (submitted is null)
            {
                throw new InvalidOperationException("The retained specification did not submit.");
            }
        });
        await Assert.That(submitted).IsEqualTo(expected);
    }

    private static readonly string[] SecretReferenceCanaries =
    [
        "secret://baseline/database",
        "secret://baseline/setup",
        "secret://baseline/client",
        "secret://baseline/keycloak-admin",
        "secret://baseline/keycloak-database",
        "secret://baseline/object-storage",
        "secret://baseline/smtp",
        "secret://baseline/redis",
        "secret://baseline/location-privacy-authority"
    ];

    private static ControlPlaneDeploymentSpecification DeploymentSpecification(
        ControlPlaneLocationPrivacyErasureDurabilityMode erasureDurabilityMode =
            ControlPlaneLocationPrivacyErasureDurabilityMode.ApplicationDatabase,
        string? locationPrivacyAuthority = null) =>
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
            ControlPlaneStorageMode.S3Compatible,
            new Uri("https://storage.invalid"),
            ControlPlaneEmailMode.ExternalSmtp,
            "smtp.invalid",
            587,
            ControlPlaneBackupProfile.Standard7Days,
            new ControlPlaneSecretReferences(
                SecretReferenceCanaries[0],
                SecretReferenceCanaries[1],
                SecretReferenceCanaries[2],
                SecretReferenceCanaries[3],
                SecretReferenceCanaries[4],
                SecretReferenceCanaries[5],
                SecretReferenceCanaries[6],
                SecretReferenceCanaries[7],
                locationPrivacyAuthority),
            erasureDurabilityMode);
}

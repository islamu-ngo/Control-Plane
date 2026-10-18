// ABOUTME: Proves command status announcements and focus remain separate in the shared Blazor primitive.
// ABOUTME: Guards loading, success, error, long-text, and mixed-direction command-result semantics.

using Bunit;
using Event.ControlPlane.Client.Components.Common;

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed class ControlPlaneCommandStatusCharacterizationTests
{
    [Test]
    public async Task Loading_UsesOneStableLiveOnlyContextWithoutMovingFocus()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var status = context.Render<ControlPlaneCommandStatus>(parameters => parameters
            .Add(component => component.Loading, true));

        var live = status.Find(".control-plane-command-status__live");
        await Assert.That(live.GetAttribute("role")).IsEqualTo("status");
        await Assert.That(live.GetAttribute("aria-live")).IsEqualTo("polite");
        await Assert.That(live.GetAttribute("aria-atomic")).IsEqualTo("true");
        await Assert.That(live.HasAttribute("tabindex")).IsFalse();
        await Assert.That(live.TextContent.Trim()).IsEqualTo("Command in progress.");
        await Assert.That(status.FindAll(".control-plane-command-status__result")).IsEmpty();
        await Assert.That(context.JSInterop.Invocations).IsEmpty();
    }

    [Test]
    public async Task Success_ReplacesContextWithFocusedNonLiveHeadingAndMessage()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var status = context.Render<ControlPlaneCommandStatus>(parameters => parameters
            .Add(component => component.Message, "Managed deployment scheduled."));

        var result = status.Find(".control-plane-command-status__result");
        await Assert.That(result.GetAttribute("tabindex")).IsEqualTo("-1");
        await Assert.That(result.HasAttribute("role")).IsFalse();
        await Assert.That(result.HasAttribute("aria-live")).IsFalse();
        await Assert.That(result.QuerySelector("h2")?.TextContent).IsEqualTo("Command completed");
        await Assert.That(result.QuerySelector("p")?.TextContent).IsEqualTo("Managed deployment scheduled.");
        await Assert.That(status.Find(".control-plane-command-status__live").TextContent).IsEmpty();
        await Assert.That(context.JSInterop.Invocations.Any(invocation =>
            invocation.Identifier == "Blazor._internal.domWrapper.focus")).IsTrue();
    }

    [Test]
    public async Task Error_UsesAnErrorHeadingWithoutMakingTheFocusTargetLive()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        const string message = "تعذر تنفيذ الأمر because-the-returned-context-was-no-longer-current";

        var status = context.Render<ControlPlaneCommandStatus>(parameters => parameters
            .Add(component => component.Message, message)
            .Add(component => component.Failed, true));

        var result = status.Find(".control-plane-command-status__result");
        await Assert.That(result.QuerySelector("h2")?.TextContent).IsEqualTo("Command failed");
        await Assert.That(result.QuerySelector("p")?.GetAttribute("dir")).IsEqualTo("auto");
        await Assert.That(result.TextContent).Contains(message);
        await Assert.That(result.HasAttribute("role")).IsFalse();
        await Assert.That(result.HasAttribute("aria-live")).IsFalse();
        await Assert.That(status.FindAll("[tabindex][aria-live], [tabindex][role='status'], [tabindex][role='alert']"))
            .IsEmpty();
        await Assert.That(context.JSInterop.Invocations.Any(invocation =>
            invocation.Identifier == "Blazor._internal.domWrapper.focus")).IsTrue();
    }
}

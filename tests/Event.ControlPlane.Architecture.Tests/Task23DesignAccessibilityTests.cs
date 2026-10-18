// ABOUTME: Guards the Todo 23 design-token, responsive-container, and shared command-status contracts.
// ABOUTME: Keeps every existing command page on the same non-duplicating announcement and focus primitive.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class Task23DesignAccessibilityTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Test]
    public async Task MudThemeOwnsPaletteAndCssAliasesItsEmittedVariables()
    {
        var layout = Read("src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor");
        var css = Read("src/Event.ControlPlane.Blazor/wwwroot/css/control-plane.css");

        await Assert.That(layout).Contains("LinesInputs = \"#7A867F\"");
        await Assert.That(layout).Contains("PrimaryDarken = \"#095E54\"");
        await Assert.That(layout).Contains("Warning = \"#8A5200\"");
        await Assert.That(css).Contains("--cp-bg: var(--mud-palette-background);");
        await Assert.That(css).Contains("--cp-panel: var(--mud-palette-surface);");
        await Assert.That(css).Contains("--cp-text: var(--mud-palette-text-primary);");
        await Assert.That(css).Contains("--cp-input-line: var(--mud-palette-lines-inputs);");
        await Assert.That(css).Contains("--cp-warning: var(--mud-palette-warning);");
        await Assert.That(css).Contains("border-color: var(--cp-warning);");
        await Assert.That(css).DoesNotMatch("#[0-9A-Fa-f]{3,8}");
    }

    [Test]
    public async Task SharedContentOwnsHeaderContainerAndAdaptivePreferences()
    {
        var css = Read("src/Event.ControlPlane.Blazor/wwwroot/css/control-plane.css");

        await Assert.That(css).Contains(".cp-content {");
        await Assert.That(css).Contains("container-type: inline-size;");
        await Assert.That(css).Contains("@media (forced-colors: active)");
        await Assert.That(css).Contains("@media (prefers-reduced-motion: reduce)");
    }

    [Arguments("#7A867F", "#FFFFFF")]
    [Arguments("#8A5200", "#FFF6DF")]
    [Test]
    public async Task FunctionalBoundariesMeetThreeToOneContrast(string foreground, string background)
    {
        await Assert.That(ContrastRatio(foreground, background)).IsGreaterThanOrEqualTo(3d);
    }

    [Test]
    public async Task EveryExistingCommandPageUsesTheSharedStatusPrimitive()
    {
        var pages = new[]
        {
            "src/Event.ControlPlane.Client/Pages/Overview/ControlPlaneOverviewPage.razor",
            "src/Event.ControlPlane.Client/Pages/Fleet/ControlPlaneFleetPage.razor",
            "src/Event.ControlPlane.Client/Pages/Customers/ControlPlaneCustomersPage.razor",
            "src/Event.ControlPlane.Client/Pages/Customers/ControlPlaneCustomerDetailPage.razor",
            "src/Event.ControlPlane.Client/Pages/Connections/ControlPlaneConnectionsPage.razor",
            "src/Event.ControlPlane.Client/Pages/Deployments/ControlPlaneDeploymentsPage.razor",
            "src/Event.ControlPlane.Client/Pages/Webhooks/ControlPlaneWebhookPublicationsPage.razor"
        };

        foreach (var page in pages)
        {
            var source = Read(page);
            await Assert.That(source).Contains("<ControlPlaneCommandStatus");
            await Assert.That(source).DoesNotContain("@ref=\"_operationStatus\"");
        }
    }

    [Test]
    public async Task PanelKeepsItsSingleCompactActionAtTheInlineEnd()
    {
        var css = Read("src/Event.ControlPlane.Client/Components/Common/ControlPlanePanel.razor.css");
        var deployments = Read(
            "src/Event.ControlPlane.Client/Pages/Deployments/ControlPlaneDeploymentsPage.razor");

        await Assert.That(css).Contains(".control-plane-panel--single-compact-action");
        await Assert.That(css).Contains("grid-template-columns: minmax(0, 1fr) auto;");
        await Assert.That(css).Contains("justify-content: flex-end;");
        await Assert.That(deployments).Contains("DetailsPanelClass");
        await Assert.That(deployments).Contains("control-plane-panel--single-compact-action");
    }

    private static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(RepositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    private static double ContrastRatio(string first, string second)
    {
        var lighter = Math.Max(Luminance(first), Luminance(second));
        var darker = Math.Min(Luminance(first), Luminance(second));
        return (lighter + 0.05d) / (darker + 0.05d);
    }

    private static double Luminance(string color)
    {
        var channels = Enumerable.Range(0, 3)
            .Select(index => Convert.ToInt32(color.Substring(1 + (index * 2), 2), 16) / 255d)
            .Select(channel => channel <= 0.04045d
                ? channel / 12.92d
                : Math.Pow((channel + 0.055d) / 1.055d, 2.4d))
            .ToArray();
        return (0.2126d * channels[0]) + (0.7152d * channels[1]) + (0.0722d * channels[2]);
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException("Unable to locate the Event Control Plane repository root.");
    }
}

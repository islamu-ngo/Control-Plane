// ABOUTME: Guards final closure of the mandatory dependency workstream and its alignment handoff.
// ABOUTME: Requires one completed mandatory state and one resumed, unstarted alignment next task.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class FinalMandatoryHandoffTests
{
    [Test]
    public async Task MandatoryWorkstream_IsCompleteAndAlignmentHasOneCurrentTask()
    {
        string root = FindRepositoryRoot();
        string mandatoryDirectory = Path.Combine(root, "dev/active/mandatory-platform-dependencies");
        string alignmentDirectory = Path.Combine(root, "dev/active/event-reference-alignment");

        string mandatory = await ReadCombinedAsync(
            Path.Combine(mandatoryDirectory, "mandatory-platform-dependencies-plan.md"),
            Path.Combine(mandatoryDirectory, "mandatory-platform-dependencies-context.md"),
            Path.Combine(mandatoryDirectory, "mandatory-platform-dependencies-tasks.md"));
        string alignment = await ReadCombinedAsync(
            Path.Combine(alignmentDirectory, "event-reference-alignment-plan.md"),
            Path.Combine(alignmentDirectory, "event-reference-alignment-context.md"),
            Path.Combine(alignmentDirectory, "event-reference-alignment-tasks.md"));

        foreach (string required in new[]
        {
            "Complete - mandatory provider implementation accepted",
            "56/56",
            "Phases A-F complete",
            "Keycloak 26.5.2",
            "Cerbos bundle `20260715_1`",
            "Svix 1.96.1",
            "External Coolify live verification remains opt-in",
            "No mandatory capability or implementation task remains",
            "A.1 Freeze Runtime/OpenAPI Posture Inventory"
        })
        {
            await Assert.That(mandatory).Contains(required);
        }

        await Assert.That(alignment).Contains("Active - resumed after mandatory provider completion");
        await Assert.That(alignment).Contains("0/11 resumed tasks complete");
        await Assert.That(alignment).Contains("A.1 Freeze Runtime/OpenAPI Posture Inventory");
        int uncheckedAlignmentTasks = alignment
            .Split('\n')
            .Count(line => line.StartsWith("- [ ] **", StringComparison.Ordinal));
        await Assert.That(uncheckedAlignmentTasks).IsEqualTo(11);
        await Assert.That(mandatory).DoesNotContain("55/56");
        await Assert.That(mandatory).DoesNotContain("F.4 final handoff");
    }

    private static async Task<string> ReadCombinedAsync(params string[] paths)
    {
        string[] documents = await Task.WhenAll(paths.Select(path => File.ReadAllTextAsync(path)));
        return string.Join('\n', documents);
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException("Repository root was not found.");
    }
}

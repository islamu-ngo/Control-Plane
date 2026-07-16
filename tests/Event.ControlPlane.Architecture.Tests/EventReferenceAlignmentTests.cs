// ABOUTME: Guards the resumed Event-reference alignment backlog after mandatory provider completion.
// ABOUTME: Requires implementation-sized current tasks and rejects superseded authorization or webhook assumptions.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class EventReferenceAlignmentTests
{
    [Test]
    public async Task AlignmentBacklog_IsResumedWithCurrentProviderAwareTasks()
    {
        string root = FindRepositoryRoot();
        string directory = Path.Combine(root, "dev/active/event-reference-alignment");
        string plan = await File.ReadAllTextAsync(Path.Combine(directory, "event-reference-alignment-plan.md"));
        string context = await File.ReadAllTextAsync(Path.Combine(directory, "event-reference-alignment-context.md"));
        string tasks = await File.ReadAllTextAsync(Path.Combine(directory, "event-reference-alignment-tasks.md"));
        string combined = string.Join('\n', plan, context, tasks);

        foreach (string required in new[]
        {
            "Active - resumed after mandatory provider completion",
            "A.1 Freeze Runtime/OpenAPI Posture Inventory",
            "A.2 Add Risk-Weighted HTTP Contract Suites",
            "A.3 Enforce Workload and JSON Failure Contracts",
            "B.1 Validate HAL Targets in the Generated Client Boundary",
            "B.2 Prove Relation-to-Page Lifecycle Dispatch",
            "B.3 Add Durable Generated-Client Contract Tests",
            "C.1 Establish Authenticated Playwright Harness",
            "C.2 Execute Six-Route Responsive and Accessibility Matrix",
            "C.3 Prove Reconnect, Preference, and Secret-Absence States",
            "D.1 Execute Remaining Operational Drills",
            "D.2 Consolidate Theme and CSS Authority",
            "Keycloak-only human authentication",
            "Cerbos-only fine-grained authorization",
            "Svix-only outbound webhooks",
            "Coolify-only orchestration",
            "Event.ControlPlane.PlatformDependencies.IntegrationTests"
        })
        {
            await Assert.That(combined).Contains(required);
        }

        foreach (string forbidden in new[]
        {
            "Paused - waiting for `mandatory-platform-dependencies` Phase F",
            "DO NOT IMPLEMENT YET",
            "revised Phase B Task B.1",
            "local request-authorizer engine",
            "custom onboarding callbacks",
            "provider substitution"
        })
        {
            await Assert.That(combined).DoesNotContain(forbidden);
        }
    }

    [Test]
    public async Task PhaseS_HandoffIsCompleteAndLeavesA1Pending()
    {
        string root = FindRepositoryRoot();
        string directory = Path.Combine(root, "dev/active/event-reference-alignment");
        string plan = await File.ReadAllTextAsync(Path.Combine(directory, "event-reference-alignment-plan.md"));
        string context = await File.ReadAllTextAsync(Path.Combine(directory, "event-reference-alignment-context.md"));
        string tasks = await File.ReadAllTextAsync(Path.Combine(directory, "event-reference-alignment-tasks.md"));
        string combined = string.Join('\n', plan, context, tasks);

        foreach (string required in new[]
        {
            "Phase S - COMPLETE",
            "controller-first",
            "version-neutral",
            "thin MVC",
            "manual validation",
            "RFC7807",
            "batched",
            "fail closed",
            "deterministic",
            "EF model",
            "cross-process"
        })
        {
            await Assert.That(combined).Contains(required);
        }

        await Assert.That(tasks).Contains("- [ ] **A.1 Freeze Runtime/OpenAPI Posture Inventory**");
        await Assert.That(tasks).DoesNotContain("- [x] **A.1 Freeze Runtime/OpenAPI Posture Inventory**");
        await Assert.That(FindHandoffViolations(combined)).IsEmpty();
    }

    [Test]
    public async Task PhaseSFixture_RejectsCompletedA1AndMissingEvidence()
    {
        string root = FindRepositoryRoot();
        string fixture = await File.ReadAllTextAsync(Path.Combine(
            root,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/Task21/InvalidAlignmentHandoff.md"));
        string violations = string.Join('\n', FindHandoffViolations(fixture));

        await Assert.That(violations).Contains("A.1 must remain pending");
        await Assert.That(violations).Contains("missing evidence reference");
    }

    private static IReadOnlyList<string> FindHandoffViolations(string document)
    {
        var violations = new List<string>();
        if (document.Contains("- [x] **A.1 Freeze Runtime/OpenAPI Posture Inventory**", StringComparison.Ordinal))
        {
            violations.Add("A.1 must remain pending");
        }

        for (int task = 1; task <= 20; task++)
        {
            string evidencePath = $".omo/evidence/task-{task}-control-plane-structure-mvc-alignment.txt";
            if (!document.Contains(evidencePath, StringComparison.Ordinal))
            {
                violations.Add($"missing evidence reference: {evidencePath}");
            }
        }

        return violations;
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

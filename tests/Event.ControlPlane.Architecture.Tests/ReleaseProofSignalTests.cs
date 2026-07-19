// ABOUTME: Executes the production guide's release-proof traps under real shell signals.
// ABOUTME: Locks single cleanup, immediate termination, and conventional INT/TERM statuses.

using System.Diagnostics;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class ReleaseProofSignalTests
{
    [Test]
    [Arguments("INT", 130)]
    [Arguments("TERM", 143)]
    public async Task ReleaseProofSignalTrap_CleansOnceAndStopsImmediately(
        string signal,
        int expectedExitCode)
    {
        ProbeResult result = await RunSignalProbeAsync(await ReadTrapBlockAsync(), signal);

        await Assert.That(SignalContractViolations(result, expectedExitCode)).IsEmpty();
    }

    [Test]
    public async Task ReleaseProofCleanup_IsIdempotentWhenInvokedTwice()
    {
        ProbeResult result = await RunCleanupIdempotenceProbeAsync(await ReadTrapBlockAsync());

        await Assert.That(CleanupContractViolations(result)).IsEmpty();
    }

    [Test]
    [Arguments("INT", 130)]
    [Arguments("TERM", 143)]
    public async Task MutationWithoutSignalExit_IsRejectedCausally(
        string signal,
        int expectedExitCode)
    {
        string traps = RemoveExactlyOnce(await ReadTrapBlockAsync(), "  exit \"$status\"\n");
        ProbeResult result = await RunSignalProbeAsync(traps, signal);
        string[] violations = SignalContractViolations(result, expectedExitCode);

        await Assert.That(violations).Contains("exit:0");
        await Assert.That(violations).Contains("continued-after-signal");
        await Assert.That(violations.Length).IsEqualTo(2);
    }

    [Test]
    public async Task MutationWithoutCleanupIdempotence_IsRejectedCausally()
    {
        const string idempotentBody =
            "  if (( cleanup_complete )); then\n" +
            "    return 0\n" +
            "  fi\n\n" +
            "  cleanup_complete=1\n";
        string traps = RemoveExactlyOnce(await ReadTrapBlockAsync(), idempotentBody);
        ProbeResult result = await RunCleanupIdempotenceProbeAsync(traps);
        string[] violations = CleanupContractViolations(result);

        await Assert.That(violations).Contains("cleanup:2");
        await Assert.That(violations.Length).IsEqualTo(1);
    }

    private static async Task<string> ReadTrapBlockAsync()
    {
        string guide = await File.ReadAllTextAsync(
            Path.Combine(FindRepositoryRoot(), "docs/PRODUCTION_OPERATIONS.md"));
        return ExtractSignalTrapBlock(guide);
    }

    private static string ExtractSignalTrapBlock(string guide)
    {
        const string startMarker = "cleanup_release_proof() (";
        const string endMarker = "trap 'handle_signal 143' TERM";
        int start = guide.IndexOf(startMarker, StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidOperationException("Release-proof signal trap block was not found.");
        }

        int end = guide.IndexOf(endMarker, start, StringComparison.Ordinal);
        if (end < 0)
        {
            throw new InvalidOperationException("Release-proof signal trap block was not found.");
        }

        return guide[start..(end + endMarker.Length)];
    }

    private static string RemoveExactlyOnce(string source, string mutationTarget)
    {
        int start = source.IndexOf(mutationTarget, StringComparison.Ordinal);
        if (start < 0 || source.IndexOf(mutationTarget, start + mutationTarget.Length, StringComparison.Ordinal) >= 0)
        {
            throw new InvalidOperationException("Release-proof mutation target must occur exactly once.");
        }

        return source.Remove(start, mutationTarget.Length);
    }

    private static Task<ProbeResult> RunSignalProbeAsync(string traps, string signal) =>
        RunProbeAsync(
            traps,
            """
            printf '%s\n' before-signal >> "$probe_log"
            kill -s "$signal_name" "$$"
            printf '%s\n' continued-after-signal >> "$probe_log"
            """,
            signal);

    private static Task<ProbeResult> RunCleanupIdempotenceProbeAsync(string traps) =>
        RunProbeAsync(
            traps,
            """
            trap - EXIT INT TERM
            cleanup_once
            cleanup_once
            printf '%s\n' completed-idempotence-probe >> "$probe_log"
            """,
            "NONE");

    private static string[] SignalContractViolations(ProbeResult result, int expectedExitCode)
    {
        var violations = new List<string>();
        if (result.ExitCode != expectedExitCode)
        {
            violations.Add($"exit:{result.ExitCode}");
        }

        AddCommonViolations(result, violations);
        if (result.Events.Count(value => value == "before-signal") != 1)
        {
            violations.Add("before-signal");
        }

        if (result.Events.Contains("continued-after-signal", StringComparer.Ordinal))
        {
            violations.Add("continued-after-signal");
        }

        return [.. violations];
    }

    private static string[] CleanupContractViolations(ProbeResult result)
    {
        var violations = new List<string>();
        AddCommonViolations(result, violations);
        if (result.ExitCode != 0)
        {
            violations.Add($"exit:{result.ExitCode}");
        }

        if (result.Events.Count(value => value == "completed-idempotence-probe") != 1)
        {
            violations.Add("incomplete-idempotence-probe");
        }

        return [.. violations];
    }

    private static void AddCommonViolations(ProbeResult result, ICollection<string> violations)
    {
        if (result.Output.Length > 0)
        {
            violations.Add("process-output");
        }

        int cleanupCount = result.Events.Count(value => value == "cleanup");
        if (cleanupCount != 1)
        {
            violations.Add($"cleanup:{cleanupCount}");
        }
    }

    private static string BuildHarness(string traps, string actions) =>
        """
        set -euo pipefail

        probe_log="$1"
        signal_name="$2"
        migration_keys=probe-migration-keys
        migration_credentials=probe-migration-credentials
        bff_keys=probe-bff-keys
        bff_sessions=probe-bff-sessions
        images=(probe-api probe-blazor probe-migration probe-provisioner probe-validation)
        compose=(docker compose --project-name release-signal-probe)

        docker() {
          if [[ "$1" == compose && " $* " == *" down "* ]]; then
            printf '%s\n' cleanup >> "$probe_log"
          fi
        }

        """ + traps +
        "\n\n" + actions;

    private static async Task<ProbeResult> RunProbeAsync(
        string traps,
        string actions,
        string signal)
    {
        string temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            $"event-control-plane-release-proof-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temporaryDirectory);
        string harnessPath = Path.Combine(temporaryDirectory, "signal-probe.sh");
        string logPath = Path.Combine(temporaryDirectory, "signal-probe.log");

        try
        {
            await File.WriteAllTextAsync(harnessPath, BuildHarness(traps, actions));
            ProcessResult process = await RunProcessAsync(harnessPath, logPath, signal);
            string[] events = await File.ReadAllLinesAsync(logPath);
            return new ProbeResult(process.ExitCode, process.Output, events);
        }
        finally
        {
            Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    private static async Task<ProcessResult> RunProcessAsync(
        string harnessPath,
        string logPath,
        string signal)
    {
        var startInfo = new ProcessStartInfo("/bin/bash")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add(harnessPath);
        startInfo.ArgumentList.Add(logPath);
        startInfo.ArgumentList.Add(signal);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Release-proof signal harness did not start.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }

            throw;
        }

        return new ProcessResult(process.ExitCode, await stdout + await stderr);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
    }

    private sealed record ProcessResult(int ExitCode, string Output);

    private sealed record ProbeResult(int ExitCode, string Output, string[] Events);
}

// ABOUTME: Validates actual same-run reports supplied by the protected candidate job.
// ABOUTME: Missing local inputs skip explicitly; required mode cannot fall back to synthetic fixtures.

using System.Text.Json;

namespace Event.ControlPlane.Operations.Tests;

public sealed class CandidateEvidenceTests
{
    [Test]
    [Category("CandidateEvidence")]
    public async Task SuppliedCandidateEvidence_IsBoundToTrustedProducerAndNativeResults()
    {
        string? mode = Environment.GetEnvironmentVariable("CONTROL_PLANE_REQUIRE_CANDIDATE_EVIDENCE");
        if (mode is not null and not "true" and not "false")
            throw new InvalidDataException("evidence: invalid required-input mode");
        string[] keys = ["GITHUB_EVENT_NAME", "GITHUB_REF_PROTECTED", "GITHUB_REPOSITORY", "GITHUB_WORKFLOW_REF", "GITHUB_REF",
            "GITHUB_SHA", "GITHUB_WORKFLOW_SHA", "GITHUB_RUN_ID", "GITHUB_RUN_ATTEMPT", "CONTROL_PLANE_EXPECTED_SHA", "CONTROL_PLANE_QUALIFICATION_ENVIRONMENT"];
        var environment = keys.ToDictionary(key => key, Environment.GetEnvironmentVariable);
        ReleaseReceiptValidator.Assessment? result = ReleaseReceiptValidator.ValidateSupplied(
            Environment.GetEnvironmentVariable("CONTROL_PLANE_CANDIDATE_EVIDENCE"), mode == "true",
            ReleaseReceiptValidator.LoadPolicy(Repository.Root), environment, DateTimeOffset.UtcNow);
        if (result is null)
        {
            Skip.Test("No supplied candidate evidence; local execution is not qualification.");
            return;
        }
        // This is a downstream result, deliberately excluded from its own input reports.
        Console.WriteLine(JsonSerializer.Serialize(result));
        await Assert.That(result.CodeChecksComplete).IsTrue();
        await Assert.That(result.ReadyForHumanAdmission).IsFalse();
    }
}

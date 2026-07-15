// ABOUTME: Probes the Cerbos decision boundary with fixed non-sensitive readiness values.
// ABOUTME: Treats allow or deny as reachable and reports provider failures only as coarse unhealthy state.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Infrastructure.Authorization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.Health;

internal sealed class CerbosHealthCheck(
    ICerbosDecisionClient decisionClient,
    IOptions<CerbosOptions> options) : IHealthCheck
{
    private static readonly CerbosCheck Probe = new(
        new CerbosPrincipal(
            "control-plane-readiness",
            ["BootstrapHuman"],
            new CerbosAttributeSet(
                new Dictionary<string, string> { ["operator_status"] = "pending" },
                new Dictionary<string, bool> { ["authenticated"] = true },
                new Dictionary<string, IReadOnlyList<string>>
                {
                    ["scopes"] = ["control-plane.operator"]
                })),
        new CerbosResource(
            "control_plane_initialization",
            "readiness",
            new CerbosAttributeSet(
                new Dictionary<string, string> { ["status"] = "open" },
                new Dictionary<string, bool>(),
                new Dictionary<string, IReadOnlyList<string>>())),
        new CerbosAction("read"));

    private readonly string _policyBundleVersion = options.Value.PolicyBundleVersion;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            CerbosDecisionResult result = await decisionClient.CheckAsync(Probe, cancellationToken);
            IReadOnlyDictionary<string, object> data = VersionData(
                result.Outcome == CerbosDecisionOutcome.Allow ? _policyBundleVersion : null);
            return result.Outcome switch
            {
                CerbosDecisionOutcome.Allow => HealthCheckResult.Healthy(data: data),
                CerbosDecisionOutcome.Deny => HealthCheckResult.Unhealthy(
                    "Cerbos policy bundle version is unavailable.",
                    data: data),
                _ => HealthCheckResult.Unhealthy(
                    "Cerbos authorization is unavailable.",
                    data: data)
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return HealthCheckResult.Unhealthy(
                "Cerbos authorization readiness failed.",
                data: VersionData(null));
        }
    }

    private IReadOnlyDictionary<string, object> VersionData(string? loadedVersion) =>
        new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["expectedPolicyBundleVersion"] = _policyBundleVersion,
            ["loadedPolicyBundleVersion"] = loadedVersion ?? string.Empty
        };
}

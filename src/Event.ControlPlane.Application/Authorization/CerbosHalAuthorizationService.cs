// ABOUTME: Authorizes bounded HAL mutation candidates through the shared Cerbos catalog and batch boundary.
// ABOUTME: Deduplicates equivalent checks and fails the complete link batch closed when decisions are unavailable.

using Event.ControlPlane.Application.Abstractions;

namespace Event.ControlPlane.Application.Authorization;

public sealed record CerbosHalAuthorizationCandidate(
    ControlPlaneAuthorizationCatalogEntry Entry,
    CerbosResourceFacts ResourceFacts);

public sealed record CerbosHalAuthorizationResult(
    bool IsUnavailable,
    IReadOnlySet<CerbosHalAuthorizationCandidate> AllowedCandidates);

public sealed class CerbosHalAuthorizationService(
    ICurrentActor actor,
    ICerbosDecisionClient decisionClient)
{
    private const int MaximumBatchSize = 100;

    public async Task<CerbosHalAuthorizationResult> AuthorizeAsync(
        IReadOnlyList<CerbosHalAuthorizationCandidate> candidates,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0)
        {
            return new(false, new HashSet<CerbosHalAuthorizationCandidate>());
        }

        try
        {
            CerbosHalAuthorizationCandidate[] uniqueCandidates = candidates
                .Distinct()
                .ToArray();
            ControlPlanePrincipalAttributes principalAttributes = uniqueCandidates
                .Aggregate(
                    ControlPlanePrincipalAttributes.None,
                    (attributes, candidate) => attributes | candidate.Entry.PrincipalAttributes);
            ControlPlaneAuthorizationCatalogEntry principalEntry = uniqueCandidates[0].Entry with
            {
                PrincipalAttributes = principalAttributes
            };
            CerbosPrincipal principal = CerbosAuthorizationContextMapper.MapPrincipal(principalEntry, actor);
            var allowed = new HashSet<CerbosHalAuthorizationCandidate>();

            for (int offset = 0; offset < uniqueCandidates.Length; offset += MaximumBatchSize)
            {
                CerbosHalAuthorizationCandidate[] batchCandidates = uniqueCandidates
                    .Skip(offset)
                    .Take(MaximumBatchSize)
                    .ToArray();
                CerbosBatchCheckItem[] items = batchCandidates
                    .Select((candidate, index) => new CerbosBatchCheckItem(
                        $"hal-{offset + index}",
                        CerbosAuthorizationContextMapper.MapResource(candidate.Entry, candidate.ResourceFacts),
                        new CerbosAction(candidate.Entry.Action)))
                    .ToArray();
                CerbosBatchDecisionResult result = await decisionClient.CheckBatchAsync(
                    new CerbosBatchCheck(principal, items),
                    cancellationToken);
                if (!TryApplyDecisions(batchCandidates, items, result, allowed))
                {
                    return new(true, new HashSet<CerbosHalAuthorizationCandidate>());
                }
            }

            return new(false, allowed);
        }
        catch (ArgumentException)
        {
            return new(true, new HashSet<CerbosHalAuthorizationCandidate>());
        }
        catch (InvalidOperationException)
        {
            return new(true, new HashSet<CerbosHalAuthorizationCandidate>());
        }
    }

    private static bool TryApplyDecisions(
        IReadOnlyList<CerbosHalAuthorizationCandidate> candidates,
        IReadOnlyList<CerbosBatchCheckItem> items,
        CerbosBatchDecisionResult result,
        HashSet<CerbosHalAuthorizationCandidate> allowed)
    {
        if (result.Decisions.Count != items.Count)
        {
            return false;
        }

        var decisions = new Dictionary<string, CerbosDecisionOutcome>(StringComparer.Ordinal);
        foreach (CerbosBatchDecision decision in result.Decisions)
        {
            if (!decisions.TryAdd(decision.CorrelationId, decision.Outcome)
                || decision.Outcome == CerbosDecisionOutcome.Unavailable)
            {
                return false;
            }
        }

        for (int index = 0; index < items.Count; index++)
        {
            if (!decisions.TryGetValue(items[index].CorrelationId, out CerbosDecisionOutcome outcome))
            {
                return false;
            }

            if (outcome == CerbosDecisionOutcome.Allow)
            {
                allowed.Add(candidates[index]);
            }
        }

        return true;
    }
}

// ABOUTME: Defines the Application anti-corruption boundary for Cerbos authorization decisions.
// ABOUTME: Represents single and batch checks with private primitives and explicit fail-closed outcomes.

namespace Event.ControlPlane.Application.Authorization;

public sealed record CerbosAttributeSet(
    IReadOnlyDictionary<string, string> Strings,
    IReadOnlyDictionary<string, bool> Booleans,
    IReadOnlyDictionary<string, IReadOnlyList<string>> StringLists);

public sealed record CerbosPrincipal(
    string Id,
    IReadOnlyList<string> Roles,
    CerbosAttributeSet Attributes);

public sealed record CerbosResource(
    string Kind,
    string Id,
    CerbosAttributeSet Attributes);

public readonly record struct CerbosAction(string Value);

public sealed record CerbosCheck(
    CerbosPrincipal Principal,
    CerbosResource Resource,
    CerbosAction Action);

public sealed record CerbosBatchCheckItem(
    string CorrelationId,
    CerbosResource Resource,
    CerbosAction Action);

public sealed record CerbosBatchCheck(
    CerbosPrincipal Principal,
    IReadOnlyList<CerbosBatchCheckItem> Items);

public enum CerbosDecisionOutcome
{
    Allow,
    Deny,
    Unavailable
}

public sealed record CerbosDecisionResult(CerbosDecisionOutcome Outcome);

public sealed record CerbosBatchDecision(
    string CorrelationId,
    CerbosDecisionOutcome Outcome);

public sealed record CerbosBatchDecisionResult(
    IReadOnlyList<CerbosBatchDecision> Decisions);

public interface ICerbosDecisionClient
{
    Task<CerbosDecisionResult> CheckAsync(
        CerbosCheck check,
        CancellationToken cancellationToken);

    Task<CerbosBatchDecisionResult> CheckBatchAsync(
        CerbosBatchCheck check,
        CancellationToken cancellationToken);
}

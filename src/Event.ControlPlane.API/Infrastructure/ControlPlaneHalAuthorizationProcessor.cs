// ABOUTME: Routes every mutation link in a response graph through one authorization-service invocation.
// ABOUTME: Uses bounded provider batches, removes denied links, and fails closed when decisions are unavailable.

using System.Collections;
using System.Reflection;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;

namespace Event.ControlPlane.API.Infrastructure;

internal sealed class ControlPlaneHalAuthorizationProcessor(
    ICurrentActor actor,
    ICerbosDecisionClient decisionClient)
{
    private const int MaximumVisitedObjects = 4096;

    internal async Task<Microsoft.AspNetCore.Mvc.ProblemDetails?> AuthorizeAsync(
        object value,
        CancellationToken cancellationToken)
    {
        CandidateCollection collection = CollectCandidates(value);
        if (collection.HasInvalidActionLink)
        {
            return new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Invalid action metadata",
                Type = "urn:event-control-plane:problem:invalid_hal_response",
                Detail = "The response action metadata is incomplete or inconsistent.",
                Extensions = { ["code"] = "invalid_hal_response" }
            };
        }

        IReadOnlyList<LinkCandidate> links = collection.Links;
        if (links.Count == 0)
        {
            return null;
        }

        var service = new CerbosHalAuthorizationService(actor, decisionClient);
        CerbosHalAuthorizationResult authorization = await service.AuthorizeAsync(
            links.Select(link => link.Candidate).ToArray(),
            cancellationToken);
        if (!authorization.IsUnavailable)
        {
            RemoveCandidates(links, authorization.AllowedCandidates);
            return null;
        }

        RemoveCandidates(links, new HashSet<CerbosHalAuthorizationCandidate>());
        return new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = StatusCodes.Status503ServiceUnavailable,
            Title = "Authorization service unavailable",
            Type = "urn:event-control-plane:problem:authorization_service_unavailable",
            Detail = "The authorization service could not determine the available actions.",
            Extensions = { ["code"] = "authorization_service_unavailable" }
        };
    }

    private static CandidateCollection CollectCandidates(object value)
    {
        var candidates = new List<LinkCandidate>();
        bool hasInvalidActionLink = false;
        var pending = new Stack<object>();
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        pending.Push(value);

        while (pending.Count > 0)
        {
            object current = pending.Pop();
            if (current is string or Uri || !visited.Add(current))
            {
                continue;
            }

            if (visited.Count > MaximumVisitedObjects)
            {
                throw new InvalidOperationException("HAL response graph exceeds the authorization bound.");
            }

            if (current is IDictionary<string, ControlPlaneHalLink> links)
            {
                foreach ((string relation, ControlPlaneHalLink link) in links)
                {
                    if (link is null)
                    {
                        hasInvalidActionLink = true;
                        continue;
                    }

                    bool governedAction = IsGovernedAction(relation, link);
                    if (!governedAction)
                    {
                        continue;
                    }

                    if (links.IsReadOnly
                        || !ControlPlaneMutationRelations.IsAllowed(relation, link.Method)
                        || link.AuthorizationCandidate is not { } candidate
                        || !StringComparer.Ordinal.Equals(
                            candidate.Entry.MutationRelation,
                            relation)
                        || !ControlPlaneAuthorizationCatalog.Entries.Contains(candidate.Entry))
                    {
                        hasInvalidActionLink = true;
                        continue;
                    }

                    candidates.Add(new LinkCandidate(links, relation, candidate));
                }

                continue;
            }

            if (current is IReadOnlyDictionary<string, ControlPlaneHalLink> readOnlyLinks)
            {
                hasInvalidActionLink |= readOnlyLinks.Any(link =>
                    link.Value is null || IsGovernedAction(link.Key, link.Value));
                continue;
            }

            if (current is IEnumerable enumerable)
            {
                foreach (object? item in enumerable)
                {
                    if (item is not null)
                    {
                        pending.Push(item);
                    }
                }

                continue;
            }

            Type type = current.GetType();
            if (type.IsPrimitive || type.IsEnum || type.IsValueType)
            {
                continue;
            }

            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (property.GetIndexParameters().Length == 0
                    && property.GetValue(current) is { } propertyValue)
                {
                    pending.Push(propertyValue);
                }
            }
        }

        return new CandidateCollection(candidates, hasInvalidActionLink);
    }

    private static bool IsGovernedAction(string relation, ControlPlaneHalLink link) =>
        ControlPlaneMutationRelations.IsRegisteredRelation(relation)
        || ControlPlaneMutationRelations.IsMutationMethod(link.Method)
        || !HttpMethods.IsGet(link.Method)
        || link.AuthorizationCandidate is not null;

    private static void RemoveCandidates(
        IEnumerable<LinkCandidate> links,
        IReadOnlySet<CerbosHalAuthorizationCandidate> allowed)
    {
        foreach (LinkCandidate link in links)
        {
            if (!allowed.Contains(link.Candidate))
            {
                link.Links.Remove(link.Relation);
            }
        }
    }

    private sealed record LinkCandidate(
        IDictionary<string, ControlPlaneHalLink> Links,
        string Relation,
        CerbosHalAuthorizationCandidate Candidate);

    private sealed record CandidateCollection(
        IReadOnlyList<LinkCandidate> Links,
        bool HasInvalidActionLink);
}

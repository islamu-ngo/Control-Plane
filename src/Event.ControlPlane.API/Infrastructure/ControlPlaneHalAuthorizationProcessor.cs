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
        IReadOnlyList<LinkCandidate> links = CollectCandidates(value);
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
            Extensions = { ["code"] = "authorization_service_unavailable" }
        };
    }

    private static IReadOnlyList<LinkCandidate> CollectCandidates(object value)
    {
        var candidates = new List<LinkCandidate>();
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
                    if (link.AuthorizationCandidate is { } candidate)
                    {
                        candidates.Add(new LinkCandidate(links, relation, candidate));
                    }
                }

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

        return candidates;
    }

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
}

// ABOUTME: Represents a secret-free Coolify connection with server-authoritative HAL affordances.
// ABOUTME: Removes discovery links when validation or connection state cannot safely support them.

using System.Text.Json.Serialization;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.API.Infrastructure;

public sealed record ControlPlaneHalLink(string Href, string Method, bool Templated = false)
{
    [JsonIgnore]
    internal CerbosHalAuthorizationCandidate? AuthorizationCandidate { get; init; }
}

public sealed record ControlPlanePagedResource<T>(
    IReadOnlyList<T> Items,
    int PageNumber,
    int PageSize,
    long TotalCount,
    long TotalPages,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ControlPlanePagedResource<T> From<TSource>(
        PaginatedResult<TSource> page,
        Func<TSource, T> map,
        IReadOnlyDictionary<string, ControlPlaneHalLink> links) =>
        new(
            [.. page.Items.Select(map)],
            page.PageNumber,
            page.PageSize,
            page.TotalCount,
            page.TotalPages,
            links);
}

public sealed record CoolifyConnectionResource(
    Guid Id,
    Uri Endpoint,
    string TeamReference,
    InfrastructureConnectionStatus Status,
    DateTimeOffset? LastValidatedAt,
    DateTimeOffset? LastSuccessfulValidationAt,
    bool? LastValidationSucceeded,
    string? LastValidationErrorCode,
    string? ProviderVersion,
    int? CapabilitySnapshotVersion,
    DateTimeOffset? CapabilitySnapshotObservedAt,
    IReadOnlyList<CoolifyTokenPermission> DeclaredTokenPermissions,
    IReadOnlyList<string> Capabilities,
    DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static CoolifyConnectionResource From(InfrastructureConnectionView connection) =>
        new(
            connection.Id,
            connection.Endpoint,
            connection.TeamReference,
            connection.Status,
            connection.LastValidatedAt,
            connection.LastSuccessfulValidationAt,
            connection.LastValidationSucceeded,
            connection.LastValidationErrorCode,
            connection.ProviderVersion,
            connection.CapabilitySnapshotVersion,
            connection.CapabilitySnapshotObservedAt,
            connection.DeclaredTokenPermissions,
            connection.Capabilities,
            connection.UpdatedAt,
            BuildLinks(connection));

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> BuildLinks(
        InfrastructureConnectionView connection)
    {
        var root = $"/api/infrastructure-connections/coolify/{connection.Id}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(root, "GET")
        };
        if (connection.Status == InfrastructureConnectionStatus.Revoked)
        {
            return links;
        }

        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.Revoke,
            $"{root}/revoke",
            HttpMethods.Post,
            "infrastructure_connection",
            resourceFacts: new CerbosResourceFacts(
                connection.Id,
                Status: connection.Status.ToString()));
        if (connection.Status != InfrastructureConnectionStatus.Enabled)
        {
            return links;
        }

        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.Validate,
            $"{root}/validate",
            HttpMethods.Post,
            "infrastructure_connection",
            resourceFacts: new CerbosResourceFacts(
                connection.Id,
                Status: connection.Status.ToString()));
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.RotateCredential,
            $"{root}/rotate-credential",
            HttpMethods.Post,
            "infrastructure_connection",
            resourceFacts: new CerbosResourceFacts(
                connection.Id,
                Status: connection.Status.ToString()));
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.Disable,
            $"{root}/disable",
            HttpMethods.Post,
            "infrastructure_connection",
            resourceFacts: new CerbosResourceFacts(
                connection.Id,
                Status: connection.Status.ToString()));
        if (connection.LastValidationSucceeded != true
            || connection.CapabilitySnapshotVersion != CoolifyCapabilityNames.SnapshotVersion)
        {
            return links;
        }

        if (connection.Capabilities.Contains(CoolifyCapabilityNames.ProjectsRead, StringComparer.Ordinal))
        {
            links["projects"] = new($"{root}/projects", "GET");
        }

        if (connection.Capabilities.Contains(CoolifyCapabilityNames.EnvironmentsRead, StringComparer.Ordinal))
        {
            links["project-environments"] = new(
                $"{root}/projects/{{projectUuid}}/environments",
                "GET",
                Templated: true);
        }

        if (connection.Capabilities.Contains(CoolifyCapabilityNames.ServicesRead, StringComparer.Ordinal))
        {
            links["services"] = new($"{root}/services", "GET");
        }

        if (connection.Capabilities.Contains(CoolifyCapabilityNames.DeploymentsRead, StringComparer.Ordinal))
        {
            links["running-deployments"] = new($"{root}/running-deployments", "GET");
        }

        if (connection.Capabilities.Contains(CoolifyCapabilityNames.ServersRead, StringComparer.Ordinal))
        {
            links["servers"] = new($"{root}/servers", "GET");
        }

        return links;
    }
}

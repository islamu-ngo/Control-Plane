// ABOUTME: Defines the closed HAL relation registry for every shipped Control Plane mutation.
// ABOUTME: Rejects mutations absent from the provider-neutral authorization catalog during startup.

using Event.ControlPlane.Application.Authorization;

namespace Event.ControlPlane.API.Infrastructure;

[AttributeUsage(AttributeTargets.Method)]
public sealed class ControlPlaneMutationRelationMetadata(string relation, string method) : Attribute
{
    public string Relation { get; } = relation;
    public string Method { get; } = method;
}

public static class ControlPlaneMutationRelations
{
    public const string Bootstrap = "bootstrap";
    public const string IssueBootstrapProof = "issue-bootstrap-proof";
    public const string ClaimFirstOwner = "claim-first-owner";
    public const string RotateBootstrapSecret = "rotate-bootstrap-secret";
    public const string Create = "create";
    public const string CreatePreview = "create-preview";
    public const string Preview = "preview";
    public const string Approve = "approve";
    public const string Activate = "activate";
    public const string Enable = "enable";
    public const string GrantRole = "grant-role";
    public const string RevokeRole = "revoke-role";
    public const string Provision = "provision";
    public const string Clone = "clone";
    public const string Adopt = "adopt";
    public const string BindProviderResources = "bind-provider-resources";
    public const string IssueRegistrationChallenge = "issue-registration-challenge";
    public const string CompleteRegistration = "complete-registration";
    public const string RefreshStatus = "refresh-status";
    public const string ReconcileProvider = "reconcile-provider";
    public const string Restart = "restart";
    public const string Redeploy = "redeploy";
    public const string Cancel = "cancel";
    public const string Execute = "execute";
    public const string Retry = "retry";
    public const string Resolve = "resolve";
    public const string RotateCredential = "rotate-credential";
    public const string Revoke = "revoke";
    public const string Disable = "disable";
    public const string Validate = "validate";
    public const string Update = "update";
    public const string Archive = "archive";
    public const string Restore = "restore";
    public const string UpdateCapacity = "update-capacity-policy";
    public const string ManageWebhooks = "manage-webhooks";

    private static readonly IReadOnlyDictionary<string, string> AllowedMethods =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Bootstrap] = HttpMethods.Post,
            [IssueBootstrapProof] = HttpMethods.Post,
            [ClaimFirstOwner] = HttpMethods.Post,
            [RotateBootstrapSecret] = HttpMethods.Post,
            [Create] = HttpMethods.Post,
            [CreatePreview] = HttpMethods.Post,
            [Preview] = HttpMethods.Post,
            [Approve] = HttpMethods.Post,
            [Activate] = HttpMethods.Post,
            [Enable] = HttpMethods.Post,
            [GrantRole] = HttpMethods.Post,
            [RevokeRole] = HttpMethods.Post,
            [Provision] = HttpMethods.Post,
            [Clone] = HttpMethods.Post,
            [Adopt] = HttpMethods.Post,
            [BindProviderResources] = HttpMethods.Post,
            [IssueRegistrationChallenge] = HttpMethods.Post,
            [CompleteRegistration] = HttpMethods.Post,
            [RefreshStatus] = HttpMethods.Post,
            [ReconcileProvider] = HttpMethods.Post,
            [Restart] = HttpMethods.Post,
            [Redeploy] = HttpMethods.Post,
            [Cancel] = HttpMethods.Post,
            [Execute] = HttpMethods.Post,
            [Retry] = HttpMethods.Post,
            [Resolve] = HttpMethods.Post,
            [RotateCredential] = HttpMethods.Post,
            [Revoke] = HttpMethods.Post,
            [Disable] = HttpMethods.Post,
            [Validate] = HttpMethods.Post,
            [Update] = HttpMethods.Put,
            [Archive] = HttpMethods.Post,
            [Restore] = HttpMethods.Post,
            [UpdateCapacity] = HttpMethods.Post,
            [ManageWebhooks] = HttpMethods.Post
        };

    public static IReadOnlyCollection<string> RegisteredRelations => AllowedMethods.Keys.ToArray();

    public static TBuilder WithMutationRelation<TBuilder>(
        this TBuilder builder,
        string relation,
        string method)
        where TBuilder : IEndpointConventionBuilder
    {
        EnsureMutationMethod(method);
        EnsureAllowed(relation, method);
        builder.WithMetadata(new ControlPlaneMutationRelationMetadata(relation, method));
        return builder;
    }

    public static void Add(
        IDictionary<string, ControlPlaneHalLink> links,
        string relation,
        string href,
        string method,
        string resourceKind,
        bool templated = false,
        CerbosResourceFacts? resourceFacts = null)
    {
        EnsureMutationMethod(method);
        EnsureAllowed(relation, method);
        ControlPlaneAuthorizationCatalogEntry entry = ControlPlaneAuthorizationCatalog.Entries.Single(
            candidate => candidate.MutationRelation == relation
                && candidate.ResourceKind == resourceKind);
        links.Add(
            relation,
            new ControlPlaneHalLink(href, method, templated)
            {
                AuthorizationCandidate = new CerbosHalAuthorizationCandidate(
                    entry,
                    resourceFacts ?? new CerbosResourceFacts())
            });
    }

    public static WebApplication ValidateMutationRelations(this WebApplication app)
    {
        ControlPlaneAuthorizationCatalog.Validate();
        var catalogRelations = ControlPlaneAuthorizationCatalog.Entries
            .Where(entry => entry.MutationRelation is not null)
            .Select(entry => entry.MutationRelation!)
            .ToHashSet(StringComparer.Ordinal);
        if (!catalogRelations.SetEquals(AllowedMethods.Keys))
        {
            throw new InvalidOperationException(
                "The HAL mutation registry and authorization catalog do not match.");
        }

        var invalid = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint => new
            {
                Endpoint = endpoint,
                Methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods
                    .Where(IsMutationMethod)
                    .ToArray() ?? []
            })
            .Where(item => item.Methods.Length > 0)
            .Where(item => item.Endpoint.Metadata.GetMetadata<ControlPlaneMutationRelationMetadata>() is not { } metadata
                || !IsAllowed(metadata.Relation, metadata.Method)
                || item.Methods.Length != 1
                || !StringComparer.Ordinal.Equals(item.Methods[0], metadata.Method))
            .Select(item => item.Endpoint.RoutePattern.RawText ?? item.Endpoint.DisplayName ?? "unknown")
            .ToArray();
        if (invalid.Length > 0)
        {
            throw new InvalidOperationException(
                $"Mutation endpoints are missing registered HAL relations: {string.Join(", ", invalid)}.");
        }

        return app;
    }

    private static void EnsureAllowed(string relation, string method)
    {
        if (!IsAllowed(relation, method))
        {
            throw new InvalidOperationException("The HAL mutation relation and method are not registered.");
        }
    }

    internal static bool IsAllowed(string relation, string method) =>
        AllowedMethods.TryGetValue(relation, out var allowedMethod)
        && StringComparer.Ordinal.Equals(allowedMethod, method);

    internal static bool IsRegisteredRelation(string relation) =>
        AllowedMethods.ContainsKey(relation);

    private static void EnsureMutationMethod(string method)
    {
        if (!IsMutationMethod(method))
        {
            throw new InvalidOperationException("The HAL mutation method is not supported.");
        }
    }

    internal static bool IsMutationMethod(string method) =>
        HttpMethods.IsPost(method)
        || HttpMethods.IsPut(method)
        || HttpMethods.IsPatch(method)
        || HttpMethods.IsDelete(method);
}

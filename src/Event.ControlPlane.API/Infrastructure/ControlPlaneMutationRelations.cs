// ABOUTME: Defines the closed HAL relation registry for every shipped Control Plane mutation.
// ABOUTME: Rejects unregistered mutation endpoints and HAL materialization during application startup.

namespace Event.ControlPlane.API.Infrastructure;

public sealed record ControlPlaneMutationRelationMetadata(string Relation);

public static class ControlPlaneMutationRelations
{
    public const string Bootstrap = "bootstrap";
    public const string Create = "create";
    public const string CreatePreview = "create-preview";
    public const string Preview = "preview";
    public const string Approve = "approve";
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
    public const string Rotate = "rotate";
    public const string RotateCredential = "rotate-credential";
    public const string Revoke = "revoke";
    public const string Disable = "disable";
    public const string Validate = "validate";
    public const string Update = "update";
    public const string Archive = "archive";
    public const string Restore = "restore";
    public const string UpdateCapacity = "update-capacity-policy";

    private static readonly HashSet<string> Allowed =
    [
        Bootstrap,
        Create,
        CreatePreview,
        Preview,
        Approve,
        Provision,
        Clone,
        Adopt,
        BindProviderResources,
        IssueRegistrationChallenge,
        CompleteRegistration,
        RefreshStatus,
        ReconcileProvider,
        Restart,
        Redeploy,
        Cancel,
        Execute,
        Retry,
        Rotate,
        RotateCredential,
        Revoke,
        Disable,
        Validate,
        Update,
        Archive,
        Restore,
        UpdateCapacity
    ];

    public static TBuilder WithMutationRelation<TBuilder>(
        this TBuilder builder,
        string relation)
        where TBuilder : IEndpointConventionBuilder
    {
        EnsureAllowed(relation);
        builder.WithMetadata(new ControlPlaneMutationRelationMetadata(relation));
        return builder;
    }

    public static void Add(
        IDictionary<string, ControlPlaneHalLink> links,
        string relation,
        string href)
    {
        EnsureAllowed(relation);
        links.Add(relation, new ControlPlaneHalLink(href, "POST"));
    }

    public static WebApplication ValidateMutationRelations(this WebApplication app)
    {
        var invalid = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods
                .Any(method => method is "POST" or "PUT" or "PATCH" or "DELETE") == true)
            .Where(endpoint => endpoint.Metadata.GetMetadata<ControlPlaneMutationRelationMetadata>() is not { } metadata
                || !Allowed.Contains(metadata.Relation))
            .Select(endpoint => endpoint.RoutePattern.RawText ?? endpoint.DisplayName ?? "unknown")
            .ToArray();
        if (invalid.Length > 0)
        {
            throw new InvalidOperationException(
                $"Mutation endpoints are missing registered HAL relations: {string.Join(", ", invalid)}.");
        }

        return app;
    }

    private static void EnsureAllowed(string relation)
    {
        if (!Allowed.Contains(relation))
        {
            throw new InvalidOperationException("The HAL mutation relation is not registered.");
        }
    }
}

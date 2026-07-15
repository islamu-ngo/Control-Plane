// ABOUTME: Maps trusted actor metadata and owner-scoped resource facts into bounded Cerbos primitives.
// ABOUTME: Keeps fact loading separate from policy decisions and preserves not-found before authorization.

using System.Collections.ObjectModel;
using Event.ControlPlane.Application.Abstractions;

namespace Event.ControlPlane.Application.Authorization;

public sealed record CerbosResourceFacts(
    Guid? ResourceId = null,
    Guid? PartnerAccountId = null,
    Guid? CustomerAccountId = null,
    string? Status = null);

public sealed record CerbosResourceContextResult(bool IsFound, CerbosResource? Resource)
{
    public static CerbosResourceContextResult Found(CerbosResource resource) => new(true, resource);
    public static CerbosResourceContextResult NotFound() => new(false, null);
}

public interface IAuthorizationResourceFactsContributor<in TRequest>
{
    Task<CerbosResourceFacts?> LoadAsync(TRequest request, CancellationToken cancellationToken);
}

public static class CerbosAuthorizationContextMapper
{
    private const int MaximumSubjectLength = 200;
    private const int MaximumRoleCount = 16;
    private const int MaximumRoleLength = 64;
    private const int MaximumScopeCount = 32;
    private const int MaximumScopeLength = 128;
    private const int MaximumResourceIdLength = 200;
    private const int MaximumStatusLength = 64;

    public static CerbosPrincipal MapPrincipal(
        ControlPlaneAuthorizationCatalogEntry entry,
        ICurrentActor actor)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(actor);

        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        var booleans = new Dictionary<string, bool>(StringComparer.Ordinal);
        var lists = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        string principalId = "anonymous";

        if (entry.PrincipalAttributes.HasFlag(ControlPlanePrincipalAttributes.Authenticated))
        {
            booleans["authenticated"] = actor.IsAuthenticated;
        }

        if (entry.PrincipalAttributes.HasFlag(ControlPlanePrincipalAttributes.Subject)
            && !string.IsNullOrWhiteSpace(actor.Subject))
        {
            principalId = Normalize(actor.Subject, MaximumSubjectLength, nameof(actor.Subject));
            strings["subject"] = principalId;
        }

        AddGuid(strings, "operator_account_id", entry.PrincipalAttributes,
            ControlPlanePrincipalAttributes.OperatorAccountId, actor.OperatorAccountId);
        AddGuid(strings, "support_grant_id", entry.PrincipalAttributes,
            ControlPlanePrincipalAttributes.SupportGrantId, actor.SupportGrantId);
        AddGuid(strings, "partner_account_id", entry.PrincipalAttributes,
            ControlPlanePrincipalAttributes.PartnerAccountId, actor.PartnerAccountId);

        if (entry.PrincipalAttributes.HasFlag(ControlPlanePrincipalAttributes.OperatorStatus)
            && actor.OperatorStatus is { } operatorStatus)
        {
            strings["operator_status"] = NormalizeStatus(operatorStatus.ToString());
        }

        IReadOnlyList<string> roles = entry.PrincipalAttributes.HasFlag(
                ControlPlanePrincipalAttributes.OperatorRoles)
            ? NormalizeSet(actor.Roles, MaximumRoleCount, MaximumRoleLength, nameof(actor.Roles))
            : ClassificationRoles(entry.Classification);
        if (entry.PrincipalAttributes.HasFlag(ControlPlanePrincipalAttributes.Scopes))
        {
            lists["scopes"] = NormalizeSet(
                actor.Scopes,
                MaximumScopeCount,
                MaximumScopeLength,
                nameof(actor.Scopes));
        }

        return new CerbosPrincipal(principalId, roles, Attributes(strings, booleans, lists));
    }

    public static CerbosResource MapResource(
        ControlPlaneAuthorizationCatalogEntry entry,
        CerbosResourceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(facts);

        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        AddRequiredGuid(strings, "resource_id", entry.ResourceAttributes,
            ControlPlaneResourceAttributes.ResourceId, facts.ResourceId);
        AddRequiredGuid(strings, "partner_account_id", entry.ResourceAttributes,
            ControlPlaneResourceAttributes.PartnerAccountId, facts.PartnerAccountId);
        AddRequiredGuid(strings, "customer_account_id", entry.ResourceAttributes,
            ControlPlaneResourceAttributes.CustomerAccountId, facts.CustomerAccountId);

        if (entry.ResourceAttributes.HasFlag(ControlPlaneResourceAttributes.Status))
        {
            strings["status"] = NormalizeStatus(NormalizeRequired(
                facts.Status,
                MaximumStatusLength,
                nameof(facts.Status)));
        }

        string resourceId = facts.ResourceId?.ToString("D")
            ?? facts.CustomerAccountId?.ToString("D")
            ?? facts.PartnerAccountId?.ToString("D")
            ?? entry.ResourceKind;
        return new CerbosResource(
            entry.ResourceKind,
            Normalize(resourceId, MaximumResourceIdLength, nameof(resourceId)),
            Attributes(strings, [], []));
    }

    public static async Task<CerbosResourceContextResult> LoadResourceAsync<TRequest>(
        ControlPlaneAuthorizationCatalogEntry entry,
        TRequest request,
        IAuthorizationResourceFactsContributor<TRequest> contributor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(contributor);
        CerbosResourceFacts? facts = await contributor.LoadAsync(request, cancellationToken);
        return facts is null
            ? CerbosResourceContextResult.NotFound()
            : CerbosResourceContextResult.Found(MapResource(entry, facts));
    }

    private static CerbosAttributeSet Attributes(
        Dictionary<string, string> strings,
        Dictionary<string, bool> booleans,
        Dictionary<string, IReadOnlyList<string>> lists) =>
        new(
            new ReadOnlyDictionary<string, string>(strings),
            new ReadOnlyDictionary<string, bool>(booleans),
            new ReadOnlyDictionary<string, IReadOnlyList<string>>(lists));

    private static void AddGuid<TFlags>(
        Dictionary<string, string> attributes,
        string key,
        TFlags present,
        TFlags required,
        Guid? value)
        where TFlags : struct, Enum
    {
        if (present.HasFlag(required) && value is { } id)
        {
            attributes[key] = RequireVersion7(id, key).ToString("D");
        }
    }

    private static void AddRequiredGuid<TFlags>(
        Dictionary<string, string> attributes,
        string key,
        TFlags present,
        TFlags required,
        Guid? value)
        where TFlags : struct, Enum
    {
        if (!present.HasFlag(required))
        {
            return;
        }

        attributes[key] = RequireVersion7(
            value ?? throw new InvalidOperationException($"Required resource fact '{key}' is missing."),
            key).ToString("D");
    }

    private static Guid RequireVersion7(Guid value, string parameterName) =>
        value.Version == 7
            ? value
            : throw new ArgumentOutOfRangeException(parameterName);

    private static IReadOnlyList<string> NormalizeSet(
        IEnumerable<string> values,
        int maximumCount,
        int maximumLength,
        string parameterName)
    {
        string[] normalized = values
            .Select(value => Normalize(value, maximumLength, parameterName))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        return normalized.Length <= maximumCount
            ? normalized
            : throw new ArgumentOutOfRangeException(parameterName);
    }

    private static IReadOnlyList<string> ClassificationRoles(
        ControlPlaneAuthorizationClassification classification) => classification switch
        {
            ControlPlaneAuthorizationClassification.OperatorEnrollment => ["OperatorEnrollment"],
            ControlPlaneAuthorizationClassification.PartnerMachine => ["PartnerMachine"],
            ControlPlaneAuthorizationClassification.RegistrationChallenge => ["RegistrationChallenge"],
            ControlPlaneAuthorizationClassification.BootstrapHuman => ["BootstrapHuman"],
            _ => Array.Empty<string>()
        };

    private static string NormalizeStatus(string value) =>
        Normalize(value, MaximumStatusLength, nameof(value)).ToLowerInvariant();

    private static string NormalizeRequired(string? value, int maximumLength, string parameterName) =>
        Normalize(value ?? throw new InvalidOperationException($"Required resource fact '{parameterName}' is missing."),
            maximumLength,
            parameterName);

    private static string Normalize(string value, int maximumLength, string parameterName)
    {
        string normalized = value.Trim();
        return normalized.Length is > 0 && normalized.Length <= maximumLength
            ? normalized
            : throw new ArgumentOutOfRangeException(parameterName);
    }
}

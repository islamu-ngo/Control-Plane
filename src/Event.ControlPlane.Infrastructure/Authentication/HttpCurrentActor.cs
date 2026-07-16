// ABOUTME: Projects the authenticated HTTP principal into the Application current-actor boundary.
// ABOUTME: Requires a stable user subject and exposes bounded roles/scopes without tokens or HTTP state.

using System.Security.Claims;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Domain.Accounts;
using Microsoft.AspNetCore.Http;

namespace Event.ControlPlane.Infrastructure.Authentication;

internal sealed class HttpCurrentActor(IHttpContextAccessor httpContextAccessor) : ICurrentActor
{
    private HttpContext? HttpContext => httpContextAccessor.HttpContext;
    private ClaimsPrincipal Principal => HttpContext?.User ?? new ClaimsPrincipal();
    private CurrentActorProfile? Profile => HttpContext?.Items[RequestContextKeys.CurrentActorProfile]
        as CurrentActorProfile;

    public bool IsAuthenticated => Principal.Identity?.IsAuthenticated == true;
    public CurrentActorKind Kind => HttpContext?.Items[RequestContextKeys.CurrentActorKind]
        is CurrentActorKind kind
            ? kind
            : CurrentActorKind.Unknown;
    public string? Subject => Principal.FindFirstValue("sub")
        ?? Principal.FindFirstValue(ClaimTypes.NameIdentifier);
    public Guid? PartnerAccountId => Kind == CurrentActorKind.HumanOperator
        ? Profile?.PartnerAccountId
        : GuidClaim("partner_account_id");
    public IReadOnlySet<string> Roles => Kind == CurrentActorKind.HumanOperator
        ? Profile?.Roles ?? EmptySet
        : Claims(ClaimTypes.Role, "role");
    public IReadOnlySet<string> Scopes => ScopeClaims();
    public Guid? SupportGrantId => Profile?.SupportGrantId;
    public Guid? RegistrationChallengeId => Kind == CurrentActorKind.RegistrationChallenge
        ? GuidClaim("registration_challenge_id")
        : null;
    public Guid? OperatorAccountId => Profile?.OperatorAccountId;
    public OperatorAccountStatus? OperatorStatus => Profile?.OperatorStatus;

    private static IReadOnlySet<string> EmptySet { get; } = new HashSet<string>();

    private Guid? GuidClaim(string type) =>
        Guid.TryParse(Principal.FindFirstValue(type), out var value) && value.Version == 7
            ? value
            : null;

    private IReadOnlySet<string> ScopeClaims()
    {
        var values = Claims("scope", "scp")
            .SelectMany(value => value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return new HashSet<string>(values, StringComparer.Ordinal);
    }

    private IReadOnlySet<string> Claims(params string[] types) =>
        new HashSet<string>(
            Principal.Claims
                .Where(claim => types.Contains(claim.Type, StringComparer.Ordinal))
                .Select(claim => claim.Value)
                .Where(value => !string.IsNullOrWhiteSpace(value)),
            StringComparer.Ordinal);
}

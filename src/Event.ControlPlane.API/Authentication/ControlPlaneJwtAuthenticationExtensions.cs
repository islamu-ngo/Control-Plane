// ABOUTME: Configures separate fail-closed Keycloak JWT schemes for humans and partner automation.
// ABOUTME: Requires exact audience and authorized party while binding machine tokens to one UUIDv7 partner.

using System.Security.Claims;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Domain.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace Event.ControlPlane.API.Authentication;

public static class ControlPlaneJwtAuthenticationExtensions
{
    internal const string EndpointAuthenticationScheme = "ControlPlaneEndpointBearer";
    public const string HumanOperatorAuthenticationScheme = JwtBearerDefaults.AuthenticationScheme;
    public const string PartnerMachineAuthenticationScheme = "PartnerMachineBearer";
    public const string HumanOperatorPolicy = "control-plane-human-operator";
    public const string HumanBootstrapPolicy = "control-plane-human-bootstrap";
    public const string HumanEnrollmentPolicy = "control-plane-human-enrollment";
    public const string PartnerOnboardingCreatePolicy = "control-plane-partner-onboarding-create";
    public const string PartnerOnboardingReadPolicy = "control-plane-partner-onboarding-read";
    public const string PartnerOnboardingCancelPolicy = "control-plane-partner-onboarding-cancel";
    public const string PartnerCustomersCreatePolicy = "control-plane-partner-customers-create";

    private const string HumanOperatorScope = "control-plane.operator";
    private const string HumanOperatorRole = "control-plane-operator";
    private const string ApiAudience = "event-control-plane-api";
    private const string HumanClient = "islamu-event-control-plane";
    private const string PartnerClient = "event-control-plane-partner-automation";

    public static IServiceCollection AddControlPlaneJwtAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        var humanOptions = ControlPlaneJwtOptions.FromConfiguration(configuration, "ApiJwt");
        var partnerOptions = ControlPlaneJwtOptions.FromConfiguration(configuration, "PartnerMachineJwt");
        var missingKeys = humanOptions.MissingRequiredKeys
            .Concat(partnerOptions.MissingRequiredKeys)
            .ToArray();
        if (missingKeys.Length > 0)
        {
            throw new InvalidOperationException(
                $"Missing required configuration: {string.Join(", ", missingKeys)}.");
        }

        humanOptions.Validate(environment, ApiAudience, HumanClient);
        partnerOptions.Validate(environment, ApiAudience, PartnerClient);
        if (!string.Equals(humanOptions.Authority, partnerOptions.Authority, StringComparison.Ordinal)
            || !string.Equals(humanOptions.Audience, partnerOptions.Audience, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "ApiJwt and PartnerMachineJwt must target the same authority and audience.");
        }

        if (humanOptions.AuthorizedParties.Intersect(
                partnerOptions.AuthorizedParties,
                StringComparer.Ordinal).Any())
        {
            throw new InvalidOperationException(
                "Human and partner-machine authorized parties must be disjoint.");
        }

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = EndpointAuthenticationScheme;
                options.DefaultChallengeScheme = EndpointAuthenticationScheme;
            })
            .AddPolicyScheme(
                EndpointAuthenticationScheme,
                EndpointAuthenticationScheme,
                policy => policy.ForwardDefaultSelector = SelectAuthenticationScheme)
            .AddJwtBearer(
                HumanOperatorAuthenticationScheme,
                jwt => ConfigureJwt(jwt, humanOptions, environment, CurrentActorKind.HumanOperator))
            .AddJwtBearer(
                PartnerMachineAuthenticationScheme,
                jwt => ConfigureJwt(jwt, partnerOptions, environment, CurrentActorKind.PartnerMachine));
        services.AddHealthChecks()
            .AddCheck<JwtMetadataHealthCheck>(
                "api-jwt-metadata",
                failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy,
                tags: ["ready"]);

        var authorization = services.AddAuthorizationBuilder();
        authorization.AddPolicy(HumanOperatorPolicy, policy =>
        {
            policy.AddAuthenticationSchemes(HumanOperatorAuthenticationScheme);
            policy.RequireAuthenticatedUser();
            policy.RequireAssertion(context =>
                HasActorKind(context, CurrentActorKind.HumanOperator)
                && HasActiveOperatorProfile(context)
                && HasScope(context.User, HumanOperatorScope));
            policy.RequireRole(HumanOperatorRole);
        });
        authorization.AddPolicy(HumanBootstrapPolicy, policy =>
        {
            policy.AddAuthenticationSchemes(HumanOperatorAuthenticationScheme);
            policy.RequireAuthenticatedUser();
            policy.RequireAssertion(context =>
                HasActorKind(context, CurrentActorKind.HumanOperator)
                && HasBootstrapOperatorProfile(context)
                && HasScope(context.User, HumanOperatorScope));
            policy.RequireRole(HumanOperatorRole);
        });
        authorization.AddPolicy(HumanEnrollmentPolicy, policy =>
        {
            policy.AddAuthenticationSchemes(HumanOperatorAuthenticationScheme);
            policy.RequireAuthenticatedUser();
            policy.RequireAssertion(context =>
                HasActorKind(context, CurrentActorKind.HumanOperator)
                && HasEnrollmentOperatorProfile(context)
                && HasScope(context.User, HumanOperatorScope));
            policy.RequireRole(HumanOperatorRole);
        });
        AddPartnerMachinePolicy(
            authorization,
            PartnerOnboardingCreatePolicy,
            PartnerMachineScopes.OnboardingCreate);
        AddPartnerMachinePolicy(
            authorization,
            PartnerOnboardingReadPolicy,
            PartnerMachineScopes.OnboardingRead);
        AddPartnerMachinePolicy(
            authorization,
            PartnerOnboardingCancelPolicy,
            PartnerMachineScopes.OnboardingCancel);
        AddPartnerMachinePolicy(
            authorization,
            PartnerCustomersCreatePolicy,
            PartnerMachineScopes.CustomersCreate);
        return services;
    }

    public static bool IsPartnerMachinePolicy(string? policy) => policy is
        PartnerOnboardingCreatePolicy
        or PartnerOnboardingReadPolicy
        or PartnerOnboardingCancelPolicy
        or PartnerCustomersCreatePolicy;

    internal static string SelectAuthenticationScheme(HttpContext context) =>
        context.GetEndpoint()?.Metadata
            .GetOrderedMetadata<IAuthorizeData>()
            .Any(data => IsPartnerMachinePolicy(data.Policy)) == true
                ? PartnerMachineAuthenticationScheme
                : HumanOperatorAuthenticationScheme;

    internal static string? RequiredSubject(ClaimsPrincipal? principal) =>
        RequiredSingleClaim(principal, "sub")
        ?? RequiredSingleClaim(principal, ClaimTypes.NameIdentifier);

    private static void ConfigureJwt(
        JwtBearerOptions jwt,
        ControlPlaneJwtOptions options,
        IWebHostEnvironment environment,
        CurrentActorKind actorKind)
    {
        jwt.Authority = options.Authority;
        jwt.RequireHttpsMetadata = !environment.IsDevelopment();
        jwt.MapInboundClaims = false;
        jwt.RefreshOnIssuerKeyNotFound = true;
        jwt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            ValidateAudience = true,
            AudienceValidator = (audiences, _, _) =>
                audiences.Contains(options.Audience!, StringComparer.Ordinal),
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromMinutes(5),
            NameClaimType = "preferred_username",
            RoleClaimType = "role"
        };
        jwt.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var principal = context.Principal;
                var subject = RequiredSubject(principal);
                var authorizedParty = RequiredSingleClaim(principal, "azp");
                if (subject is null
                    || authorizedParty is null
                    || !options.AuthorizedParties.Contains(authorizedParty, StringComparer.Ordinal)
                    || actorKind == CurrentActorKind.PartnerMachine
                    && RequiredPartnerAccountId(principal) is null)
                {
                    context.Fail("The authenticated token identity is not allowed.");
                    return;
                }

                if (actorKind == CurrentActorKind.HumanOperator)
                {
                    AddRealmRoles(principal);
                    try
                    {
                        var profile = await context.HttpContext.RequestServices
                            .GetRequiredService<ICurrentActorEnricher>()
                            .EnrichHumanAsync(
                                subject,
                                RequestedSupportGrantId(context.HttpContext.Request),
                                context.HttpContext.RequestAborted);
                        context.HttpContext.Items[RequestContextKeys.CurrentActorProfile] = profile;
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        context.HttpContext.RequestServices
                            .GetRequiredService<ILoggerFactory>()
                            .CreateLogger("ControlPlaneJwt")
                            .LogError(
                                exception,
                                "Human operator profile enrichment failed with {FailureType}",
                                exception.GetType().Name);
                        context.Fail("The authenticated operator profile is unavailable.");
                        return;
                    }
                }

                context.HttpContext.Items[RequestContextKeys.CurrentActorKind] = actorKind;
            },
            OnAuthenticationFailed = context =>
            {
                context.HttpContext.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("ControlPlaneJwt")
                    .LogWarning(
                        "JWT {ActorKind} authentication failed with {FailureType}",
                        actorKind,
                        context.Exception.GetType().Name);
                return Task.CompletedTask;
            }
        };
    }

    private static void AddPartnerMachinePolicy(
        AuthorizationBuilder authorization,
        string policyName,
        string requiredScope)
    {
        authorization.AddPolicy(policyName, policy =>
        {
            policy.AddAuthenticationSchemes(PartnerMachineAuthenticationScheme);
            policy.RequireAuthenticatedUser();
            policy.RequireAssertion(context =>
                HasActorKind(context, CurrentActorKind.PartnerMachine)
                && RequiredPartnerAccountId(context.User) is not null
                && HasScope(context.User, requiredScope));
        });
    }

    private static bool HasActorKind(
        AuthorizationHandlerContext context,
        CurrentActorKind requiredKind) =>
        context.Resource is HttpContext httpContext
        && httpContext.Items[RequestContextKeys.CurrentActorKind] is CurrentActorKind actorKind
        && actorKind == requiredKind;

    private static bool HasActiveOperatorProfile(AuthorizationHandlerContext context) =>
        context.Resource is HttpContext httpContext
        && httpContext.Items[RequestContextKeys.CurrentActorProfile] is CurrentActorProfile
        {
            OperatorAccountId.Version: 7,
            OperatorStatus: OperatorAccountStatus.Active
        } profile
        && profile.Roles.Count > 0;

    private static bool HasBootstrapOperatorProfile(AuthorizationHandlerContext context) =>
        context.Resource is HttpContext httpContext
        && httpContext.Items[RequestContextKeys.CurrentActorProfile] is CurrentActorProfile
        {
            OperatorAccountId.Version: 7
        } profile
        && (profile.OperatorStatus == OperatorAccountStatus.Pending
            || profile.OperatorStatus == OperatorAccountStatus.Active
            && profile.Roles.Contains(nameof(OperatorRole.Owner)));

    private static bool HasEnrollmentOperatorProfile(AuthorizationHandlerContext context) =>
        context.Resource is HttpContext httpContext
        && httpContext.Items[RequestContextKeys.CurrentActorProfile] is CurrentActorProfile
        {
            OperatorAccountId.Version: 7,
            OperatorStatus: OperatorAccountStatus.Pending or OperatorAccountStatus.Active
        };

    private static Guid? RequestedSupportGrantId(HttpRequest request) =>
        request.Headers.TryGetValue("X-Support-Grant-ID", out var values)
        && values.Count == 1
        && Guid.TryParse(values[0], out var supportGrantId)
        && supportGrantId.Version == 7
            ? supportGrantId
            : null;

    internal static Guid? RequiredPartnerAccountId(ClaimsPrincipal? principal) =>
        Guid.TryParse(RequiredSingleClaim(principal, "partner_account_id"), out var partnerAccountId)
        && partnerAccountId.Version == 7
            ? partnerAccountId
            : null;

    private static string? RequiredSingleClaim(ClaimsPrincipal? principal, string claimType)
    {
        var values = principal?.FindAll(claimType)
            .Select(claim => claim.Value)
            .Take(2)
            .ToArray() ?? [];
        return values.Length == 1
            && values[0].Length is > 0 and <= 200
            && !string.IsNullOrWhiteSpace(values[0])
                ? values[0]
                : null;
    }

    private static bool HasScope(ClaimsPrincipal principal, string requiredScope) =>
        principal.Claims
            .Where(claim => claim.Type is "scope" or "scp")
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(requiredScope, StringComparer.Ordinal);

    private static void AddRealmRoles(ClaimsPrincipal? principal)
    {
        var identity = principal?.Identity as ClaimsIdentity;
        var realmAccess = principal?.FindFirstValue("realm_access");
        if (identity is null || string.IsNullOrWhiteSpace(realmAccess) || realmAccess.Length > 4_096)
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(realmAccess);
            if (!document.RootElement.TryGetProperty("roles", out var roles)
                || roles.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var role in roles.EnumerateArray().Take(32))
            {
                var value = role.GetString();
                if (!string.IsNullOrWhiteSpace(value) && value.Length <= 200)
                {
                    identity.AddClaim(new Claim("role", value));
                }
            }
        }
        catch (JsonException)
        {
        }
    }
}

internal sealed record ControlPlaneJwtOptions(
    string SectionName,
    string? Authority,
    string? Audience,
    string[] AuthorizedParties)
{
    private const string AuthorityPath = "/realms/ISLAMU-Control-Plane-Admin";

    public IReadOnlyList<string> MissingRequiredKeys
    {
        get
        {
            var missing = new List<string>(3);
            if (string.IsNullOrWhiteSpace(Authority))
            {
                missing.Add($"{SectionName}:Authority");
            }

            if (string.IsNullOrWhiteSpace(Audience))
            {
                missing.Add($"{SectionName}:Audience");
            }

            if (AuthorizedParties.Length == 0 || AuthorizedParties.Any(string.IsNullOrWhiteSpace))
            {
                missing.Add($"{SectionName}:AuthorizedParties");
            }

            return missing;
        }
    }

    public static ControlPlaneJwtOptions FromConfiguration(
        IConfiguration configuration,
        string sectionName) =>
        new(
            sectionName,
            configuration[$"{sectionName}:Authority"],
            configuration[$"{sectionName}:Audience"],
            configuration.GetSection($"{sectionName}:AuthorizedParties").Get<string[]>() ?? []);

    public void Validate(
        IWebHostEnvironment environment,
        string expectedAudience,
        string expectedAuthorizedParty)
    {
        if (!Uri.TryCreate(Authority, UriKind.Absolute, out var authority)
            || authority.Scheme != Uri.UriSchemeHttps
                && !(environment.IsDevelopment() && authority.Scheme == Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(authority.UserInfo)
            || !string.IsNullOrEmpty(authority.Query)
            || !string.IsNullOrEmpty(authority.Fragment)
            || authority.AbsolutePath != AuthorityPath)
        {
            throw new InvalidOperationException($"{SectionName}:Authority must be an absolute HTTPS URI.");
        }

        if (!string.Equals(Audience, expectedAudience, StringComparison.Ordinal)
            || AuthorizedParties.Length != 1
            || !string.Equals(
                AuthorizedParties[0],
                expectedAuthorizedParty,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{SectionName}:Audience and {SectionName}:AuthorizedParties must match the canonical client contract.");
        }
    }
}

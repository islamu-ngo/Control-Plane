// ABOUTME: Configures separate fail-closed Keycloak JWT schemes for humans and partner automation.
// ABOUTME: Requires exact audience and authorized party while binding machine tokens to one UUIDv7 partner.

using System.Security.Claims;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace Event.ControlPlane.API.Authentication;

public static class ControlPlaneJwtAuthenticationExtensions
{
    public const string HumanOperatorAuthenticationScheme = JwtBearerDefaults.AuthenticationScheme;
    public const string PartnerMachineAuthenticationScheme = "PartnerMachineBearer";
    public const string HumanOperatorPolicy = "control-plane-human-operator";
    public const string PartnerOnboardingCreatePolicy = "control-plane-partner-onboarding-create";
    public const string PartnerOnboardingReadPolicy = "control-plane-partner-onboarding-read";
    public const string PartnerOnboardingCancelPolicy = "control-plane-partner-onboarding-cancel";
    public const string PartnerCustomersCreatePolicy = "control-plane-partner-customers-create";

    private const string HumanOperatorScope = "control-plane.operator";
    private const string HumanOperatorRole = "control-plane-operator";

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
            if (environment.IsDevelopment()
                && !humanOptions.HasAnyConfiguration
                && !partnerOptions.HasAnyConfiguration)
            {
                return services;
            }

            throw new InvalidOperationException(
                $"Missing required configuration: {string.Join(", ", missingKeys)}.");
        }

        humanOptions.Validate(environment, maximumAuthorizedParties: 8);
        partnerOptions.Validate(environment, maximumAuthorizedParties: 256);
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
                options.DefaultAuthenticateScheme = HumanOperatorAuthenticationScheme;
                options.DefaultChallengeScheme = HumanOperatorAuthenticationScheme;
            })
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

    internal static string? RequiredSubject(ClaimsPrincipal? principal) =>
        principal?.FindFirstValue("sub")
        ?? principal?.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? principal?.FindFirstValue("sid");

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
            OnTokenValidated = context =>
            {
                var principal = context.Principal;
                var authorizedParty = RequiredSingleClaim(principal, "azp");
                if (RequiredSubject(principal) is null
                    || authorizedParty is null
                    || !options.AuthorizedParties.Contains(authorizedParty, StringComparer.Ordinal)
                    || actorKind == CurrentActorKind.PartnerMachine
                    && RequiredPartnerAccountId(principal) is null)
                {
                    context.Fail("The authenticated token identity is not allowed.");
                    return Task.CompletedTask;
                }

                if (actorKind == CurrentActorKind.HumanOperator)
                {
                    AddRealmRoles(principal);
                }

                context.HttpContext.Items[RequestContextKeys.CurrentActorKind] = actorKind;
                return Task.CompletedTask;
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

    private static Guid? RequiredPartnerAccountId(ClaimsPrincipal? principal) =>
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
    public bool HasAnyConfiguration =>
        !string.IsNullOrWhiteSpace(Authority)
        || !string.IsNullOrWhiteSpace(Audience)
        || AuthorizedParties.Length > 0;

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

    public void Validate(IWebHostEnvironment environment, int maximumAuthorizedParties)
    {
        if (!Uri.TryCreate(Authority, UriKind.Absolute, out var authority)
            || authority.Scheme != Uri.UriSchemeHttps
                && !(environment.IsDevelopment() && authority.Scheme == Uri.UriSchemeHttp))
        {
            throw new InvalidOperationException($"{SectionName}:Authority must be an absolute HTTPS URI.");
        }

        if (Audience!.Length > 200
            || AuthorizedParties.Length > maximumAuthorizedParties
            || AuthorizedParties.Any(value => value.Length > 200)
            || AuthorizedParties.Distinct(StringComparer.Ordinal).Count() != AuthorizedParties.Length)
        {
            throw new InvalidOperationException($"{SectionName} audience configuration exceeds its bounds.");
        }
    }
}

// ABOUTME: Exercises the configured human and partner JwtBearer boundaries with representative principals.
// ABOUTME: Proves exact party, audience, scope, UUIDv7 binding, and actor-kind separation fail closed.

using System.Security.Claims;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class PartnerMachineAuthenticationTests
{
    private const string Authority = "https://identity.example/realms/control-plane";
    private const string Audience = "event-control-plane-api";
    private const string HumanClient = "event-control-plane-blazor";
    private const string MachineClient = "event-control-plane-partner-automation";
    private const string PartnerAccountId = "01980e90-4a80-7000-8000-000000000001";

    [Test]
    public async Task BoundMachineWithCreateScope_PassesItsPolicyOnly()
    {
        await using var provider = CreateProvider();
        var principal = MachinePrincipal(
            MachineClient,
            PartnerAccountId,
            PartnerMachineScopes.OnboardingCreate);
        var context = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme,
            principal);

        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var create = await authorization.AuthorizeAsync(
            principal,
            context.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy);
        var read = await authorization.AuthorizeAsync(
            principal,
            context.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy);

        await Assert.That(context.Result?.Failure).IsNull();
        await Assert.That(create.Succeeded).IsTrue();
        await Assert.That(read.Succeeded).IsFalse();
    }

    [Test]
    public async Task MachineWithoutScope_FailsTheScopedPolicy()
    {
        await using var provider = CreateProvider();
        var principal = MachinePrincipal(MachineClient, PartnerAccountId, null);
        var context = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme,
            principal);

        var result = await provider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(
            principal,
            context.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy);

        await Assert.That(context.Result?.Failure).IsNull();
        await Assert.That(result.Succeeded).IsFalse();
    }

    [Test]
    public async Task MissingOrInvalidPartnerBinding_FailsTokenValidation()
    {
        await using var provider = CreateProvider();
        var missing = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme,
            MachinePrincipal(MachineClient, null, PartnerMachineScopes.OnboardingRead));
        var invalid = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme,
            MachinePrincipal(MachineClient, Guid.NewGuid().ToString(), PartnerMachineScopes.OnboardingRead));
        var duplicatePrincipal = MachinePrincipal(
            MachineClient,
            PartnerAccountId,
            PartnerMachineScopes.OnboardingRead);
        ((ClaimsIdentity)duplicatePrincipal.Identity!).AddClaim(
            new Claim("partner_account_id", PartnerAccountId));
        var duplicate = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme,
            duplicatePrincipal);

        await Assert.That(missing.Result?.Failure).IsNotNull();
        await Assert.That(invalid.Result?.Failure).IsNotNull();
        await Assert.That(duplicate.Result?.Failure).IsNotNull();
        await Assert.That(missing.HttpContext.Items.ContainsKey(RequestContextKeys.CurrentActorKind)).IsFalse();
        await Assert.That(invalid.HttpContext.Items.ContainsKey(RequestContextKeys.CurrentActorKind)).IsFalse();
    }

    [Test]
    public async Task WrongAuthorizedParty_FailsBothDirections()
    {
        await using var provider = CreateProvider();
        var machineAsHuman = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme,
            MachinePrincipal(MachineClient, PartnerAccountId, PartnerMachineScopes.OnboardingRead));
        var humanAsMachine = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme,
            HumanPrincipal(HumanClient));

        await Assert.That(machineAsHuman.Result?.Failure).IsNotNull();
        await Assert.That(humanAsMachine.Result?.Failure).IsNotNull();
    }

    [Test]
    public async Task WrongAudience_IsRejectedByBothSchemes()
    {
        await using var provider = CreateProvider();
        var options = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>();
        var human = options.Get(
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme)
            .TokenValidationParameters;
        var machine = options.Get(
            ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme)
            .TokenValidationParameters;

        await Assert.That(human.AudienceValidator!(["wrong-audience"], null!, human)).IsFalse();
        await Assert.That(machine.AudienceValidator!(["wrong-audience"], null!, machine)).IsFalse();
        await Assert.That(machine.AudienceValidator!([Audience], null!, machine)).IsTrue();
    }

    [Test]
    public async Task HumanAndMachinePolicies_AreMutuallyExclusive()
    {
        await using var provider = CreateProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var machinePrincipal = MachinePrincipal(
            MachineClient,
            PartnerAccountId,
            $"{PartnerMachineScopes.OnboardingRead} control-plane.operator");
        var machineContext = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme,
            machinePrincipal);
        var humanPrincipal = HumanPrincipal(HumanClient);
        var humanContext = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme,
            humanPrincipal);

        var machineAsHuman = await authorization.AuthorizeAsync(
            machinePrincipal,
            machineContext.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy);
        var humanAsMachine = await authorization.AuthorizeAsync(
            humanPrincipal,
            humanContext.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy);

        await Assert.That(machineAsHuman.Succeeded).IsFalse();
        await Assert.That(humanAsMachine.Succeeded).IsFalse();
    }

    private static ServiceProvider CreateProvider()
    {
        var values = new Dictionary<string, string?>
        {
            ["ApiJwt:Authority"] = Authority,
            ["ApiJwt:Audience"] = Audience,
            ["ApiJwt:AuthorizedParties:0"] = HumanClient,
            ["PartnerMachineJwt:Authority"] = Authority,
            ["PartnerMachineJwt:Audience"] = Audience,
            ["PartnerMachineJwt:AuthorizedParties:0"] = MachineClient
        };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControlPlaneJwtAuthentication(configuration, new TestEnvironment());
        return services.BuildServiceProvider();
    }

    private static async Task<TokenValidatedContext> ValidateAsync(
        IServiceProvider provider,
        string schemeName,
        ClaimsPrincipal principal)
    {
        var options = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(schemeName);
        var httpContext = new DefaultHttpContext
        {
            RequestServices = provider,
            User = principal
        };
        var context = new TokenValidatedContext(
            httpContext,
            new AuthenticationScheme(schemeName, schemeName, typeof(JwtBearerHandler)),
            options)
        {
            Principal = principal
        };
        await options.Events.OnTokenValidated(context);
        return context;
    }

    private static ClaimsPrincipal MachinePrincipal(
        string authorizedParty,
        string? partnerAccountId,
        string? scope)
    {
        var claims = new List<Claim>
        {
            new("sub", "machine-subject"),
            new("azp", authorizedParty)
        };
        if (partnerAccountId is not null)
        {
            claims.Add(new Claim("partner_account_id", partnerAccountId));
        }

        if (scope is not null)
        {
            claims.Add(new Claim("scope", scope));
        }

        return Principal(claims, ControlPlaneJwtAuthenticationExtensions.PartnerMachineAuthenticationScheme);
    }

    private static ClaimsPrincipal HumanPrincipal(string authorizedParty) => Principal(
        [
            new Claim("sub", "human-subject"),
            new Claim("azp", authorizedParty),
            new Claim("scope", "control-plane.operator"),
            new Claim("realm_access", "{\"roles\":[\"control-plane-operator\"]}")
        ],
        ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme);

    private static ClaimsPrincipal Principal(IEnumerable<Claim> claims, string authenticationType) =>
        new(new ClaimsIdentity(claims, authenticationType, "preferred_username", "role"));

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Event.ControlPlane.API.IntegrationTests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = AppContext.BaseDirectory;
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

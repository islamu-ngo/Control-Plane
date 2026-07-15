// ABOUTME: Exercises the configured human and partner JwtBearer boundaries with representative principals.
// ABOUTME: Proves exact party, audience, scope, UUIDv7 binding, and actor-kind separation fail closed.

using System.Security.Claims;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Domain.Accounts;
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
    private const string Authority = "https://identity.example/realms/ISLAMU-Control-Plane-Admin";
    private const string Audience = "event-control-plane-api";
    private const string HumanClient = "islamu-event-control-plane";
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

    [Test]
    public async Task HumanPolicy_RequiresActiveDatabaseOperatorProfile()
    {
        await using var provider = CreateProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();

        var activePrincipal = HumanPrincipal(HumanClient, "active-subject");
        var activeContext = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme,
            activePrincipal);
        var pendingPrincipal = HumanPrincipal(HumanClient, "pending-subject");
        var pendingContext = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme,
            pendingPrincipal);

        var active = await authorization.AuthorizeAsync(
            activePrincipal,
            activeContext.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy);
        var pending = await authorization.AuthorizeAsync(
            pendingPrincipal,
            pendingContext.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy);

        await Assert.That(active.Succeeded).IsTrue();
        await Assert.That(pending.Succeeded).IsFalse();
        await Assert.That(activeContext.HttpContext.Items[RequestContextKeys.CurrentActorProfile])
            .IsTypeOf<CurrentActorProfile>();
    }

    [Test]
    public async Task BootstrapPolicy_AdmitsPendingAndActiveOwnerButNotDisabledOperator()
    {
        await using var provider = CreateProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();

        var pendingPrincipal = HumanPrincipal(HumanClient, "pending-subject");
        var pendingContext = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme,
            pendingPrincipal);
        var ownerPrincipal = HumanPrincipal(HumanClient, "owner-subject");
        var ownerContext = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme,
            ownerPrincipal);
        var disabledPrincipal = HumanPrincipal(HumanClient, "disabled-subject");
        var disabledContext = await ValidateAsync(
            provider,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme,
            disabledPrincipal);

        var pendingBootstrap = await authorization.AuthorizeAsync(
            pendingPrincipal,
            pendingContext.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.HumanBootstrapPolicy);
        var pendingOperator = await authorization.AuthorizeAsync(
            pendingPrincipal,
            pendingContext.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy);
        var ownerBootstrap = await authorization.AuthorizeAsync(
            ownerPrincipal,
            ownerContext.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.HumanBootstrapPolicy);
        var disabledBootstrap = await authorization.AuthorizeAsync(
            disabledPrincipal,
            disabledContext.HttpContext,
            ControlPlaneJwtAuthenticationExtensions.HumanBootstrapPolicy);

        await Assert.That(pendingBootstrap.Succeeded).IsTrue();
        await Assert.That(pendingOperator.Succeeded).IsFalse();
        await Assert.That(ownerBootstrap.Succeeded).IsTrue();
        await Assert.That(disabledBootstrap.Succeeded).IsFalse();
    }

    [Test]
    public async Task MissingDevelopmentConfiguration_FailsBeforeJwtMetadataAccess()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        Exception? failure = null;

        try
        {
            services.AddControlPlaneJwtAuthentication(configuration, new TestEnvironment());
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(failure!.Message).Contains("ApiJwt:Authority");
        await Assert.That(failure.Message).Contains("PartnerMachineJwt:Authority");
    }

    [Test]
    public async Task MismatchedCanonicalClientConfiguration_FailsBeforeJwtMetadataAccess()
    {
        var values = new Dictionary<string, string?>
        {
            ["ApiJwt:Authority"] = Authority,
            ["ApiJwt:Audience"] = "event-control-plane-partner-automation",
            ["ApiJwt:AuthorizedParties:0"] = HumanClient,
            ["PartnerMachineJwt:Authority"] = Authority,
            ["PartnerMachineJwt:Audience"] = "event-control-plane-partner-automation",
            ["PartnerMachineJwt:AuthorizedParties:0"] = MachineClient
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        Exception? failure = null;

        try
        {
            services.AddControlPlaneJwtAuthentication(configuration, new TestEnvironment());
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(failure!.Message).Contains("ApiJwt:Audience");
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
        services.AddSingleton<ICurrentActorEnricher, TestCurrentActorEnricher>();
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

    private static ClaimsPrincipal HumanPrincipal(
        string authorizedParty,
        string subject = "human-subject") => Principal(
        [
            new Claim("sub", subject),
            new Claim("azp", authorizedParty),
            new Claim("scope", "control-plane.operator"),
            new Claim("realm_access", "{\"roles\":[\"control-plane-operator\"]}")
        ],
        ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme);

    private static ClaimsPrincipal Principal(IEnumerable<Claim> claims, string authenticationType) =>
        new(new ClaimsIdentity(claims, authenticationType, "preferred_username", "role"));

    private sealed class TestCurrentActorEnricher : ICurrentActorEnricher
    {
        public Task<CurrentActorProfile> EnrichHumanAsync(
            string subject,
            Guid? requestedSupportGrantId,
            CancellationToken cancellationToken)
        {
            var status = subject switch
            {
                "pending-subject" => OperatorAccountStatus.Pending,
                "disabled-subject" => OperatorAccountStatus.Disabled,
                _ => OperatorAccountStatus.Active
            };
            var role = subject == "owner-subject"
                ? nameof(OperatorRole.Owner)
                : nameof(OperatorRole.Administrator);
            return Task.FromResult(new CurrentActorProfile(
                Guid.Parse("01980f24-b800-7000-8000-000000000010"),
                status,
                status == OperatorAccountStatus.Active
                    ? new HashSet<string>([role], StringComparer.Ordinal)
                    : new HashSet<string>(StringComparer.Ordinal),
                null,
                null));
        }
    }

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

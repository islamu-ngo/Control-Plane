// ABOUTME: Characterizes mandatory Infrastructure registration and options validation before Task 9 moves code.
// ABOUTME: Proves missing provider configuration fails closed and every provider port remains registered once.

using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Infrastructure.Authorization;
using Event.ControlPlane.Infrastructure.Coolify;
using Event.ControlPlane.Infrastructure.Observability;
using Event.ControlPlane.Infrastructure.Provisioning;
using Event.ControlPlane.Infrastructure.Webhooks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class Task9InfrastructureRegistrationCharacterizationTests
{
    [Test]
    public async Task ProviderTelemetry_EmitsOnlyBoundedTransportTags()
    {
        Activity? observed = null;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Event.ControlPlane",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.OperationName == "provider.request")
                {
                    observed = activity;
                }
            }
        };
        ActivitySource.AddActivityListener(listener);

        using var handler = new CoolifyProviderTelemetryHandler
        {
            InnerHandler = new StaticResponseHandler(HttpStatusCode.ServiceUnavailable)
        };
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "https://provider.invalid/resources/secret-resource?token=secret-query");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "secret-token");
        using HttpResponseMessage response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(observed).IsNotNull();
        Dictionary<string, object?> tags = observed!.TagObjects.ToDictionary(tag => tag.Key, tag => tag.Value);
        await Assert.That(tags.Keys).IsEquivalentTo(["provider", "http.method", "outcome"]);
        await Assert.That(tags["provider"]).IsEqualTo("coolify");
        await Assert.That(tags["http.method"]).IsEqualTo("POST");
        await Assert.That(tags["outcome"]).IsEqualTo("http-5xx");
        string serializedTags = string.Join('|', tags.Select(tag => $"{tag.Key}={tag.Value}"));
        await Assert.That(serializedTags).DoesNotContain("provider.invalid");
        await Assert.That(serializedTags).DoesNotContain("secret");
    }

    [Test]
    public async Task MandatoryProviderConfiguration_FailsClosed()
    {
        IConfiguration missingDirectories = new ConfigurationBuilder().Build();
        await Assert.That(() => new ServiceCollection()
                .AddControlPlaneInfrastructure(missingDirectories))
            .Throws<InvalidOperationException>();

        var root = Path.Combine(Path.GetTempPath(), $"control-plane-task-9-{Guid.NewGuid():N}");
        try
        {
            IConfiguration missingAuthToken = Configuration(
                root,
                includeProviderEndpoints: true,
                includeAuthToken: false);
            await Assert.That(() => new ServiceCollection()
                    .AddControlPlaneInfrastructure(missingAuthToken))
                .Throws<InvalidOperationException>();

            IConfiguration missingProviderEndpoints = Configuration(root, includeProviderEndpoints: false);
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControlPlaneInfrastructure(missingProviderEndpoints);
            await using ServiceProvider provider = services.BuildServiceProvider();

            await Assert.That(() => provider.GetRequiredService<IOptions<SvixOptions>>().Value)
                .Throws<OptionsValidationException>();
            await Assert.That(() => provider.GetRequiredService<IOptions<CerbosOptions>>().Value)
                .Throws<OptionsValidationException>();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Test]
    public async Task ProviderPortsAndValidatedOptions_AreRegisteredExactlyOnce()
    {
        var root = Path.Combine(Path.GetTempPath(), $"control-plane-task-9-{Guid.NewGuid():N}");
        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControlPlaneInfrastructure(Configuration(root, includeProviderEndpoints: true));

            IReadOnlyDictionary<Type, ServiceLifetime> registrations =
                new Dictionary<Type, ServiceLifetime>
                {
                    [typeof(ICoolifyClient)] = ServiceLifetime.Scoped,
                    [typeof(IEventManagementClient)] = ServiceLifetime.Scoped,
                    [typeof(ICerbosDecisionClient)] = ServiceLifetime.Singleton,
                    [typeof(ISvixMessagePublisher)] = ServiceLifetime.Singleton,
                    [typeof(CoolifyProviderTelemetryHandler)] = ServiceLifetime.Transient,
                    [typeof(EventManagementProviderTelemetryHandler)] = ServiceLifetime.Transient
                };
            foreach ((Type serviceType, ServiceLifetime lifetime) in registrations)
            {
                ServiceDescriptor[] descriptors = services
                    .Where(descriptor => descriptor.ServiceType == serviceType)
                    .ToArray();
                await Assert.That(descriptors).Count().IsEqualTo(1);
                await Assert.That(descriptors[0].Lifetime).IsEqualTo(lifetime);
            }

            await using ServiceProvider provider = services.BuildServiceProvider();
            await Assert.That(provider.GetRequiredService<IOptions<CoolifyOptions>>().Value)
                .IsNotNull();
            await Assert.That(provider.GetRequiredService<IOptions<CerbosOptions>>().Value)
                .IsNotNull();
            await Assert.That(provider.GetRequiredService<IOptions<SvixOptions>>().Value)
                .IsNotNull();
            await Assert.That(provider.GetRequiredService<IOptions<EventStackOptions>>().Value)
                .IsNotNull();
            using IServiceScope scope = provider.CreateScope();
            foreach (Type providerPort in registrations.Keys.Where(type => type.IsInterface))
            {
                await Assert.That(scope.ServiceProvider.GetRequiredService(providerPort))
                    .IsNotNull();
            }
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Test]
    public async Task SvixTimeout_CannotOutliveTheClosedTwoCallClaimContract()
    {
        var root = Path.Combine(Path.GetTempPath(), $"control-plane-task-10-{Guid.NewGuid():N}");
        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControlPlaneInfrastructure(Configuration(
                root,
                includeProviderEndpoints: true,
                svixRequestTimeout: "00:00:30"));
            await using ServiceProvider provider = services.BuildServiceProvider();

            SvixOptions options = provider.GetRequiredService<IOptions<SvixOptions>>().Value;
            int maximumProviderCalls = SvixAmbiguousAcceptanceContract.MaximumProviderCallsPerClaim;
            await Assert.That(options.RequestTimeout)
                .IsEqualTo(SvixAmbiguousAcceptanceContract.MaximumProviderCallDuration);
            await Assert.That(maximumProviderCalls).IsEqualTo(2);
            await Assert.That(SvixAmbiguousAcceptanceContract.ClaimLease)
                .IsEqualTo(TimeSpan.FromMinutes(2));

            var invalidServices = new ServiceCollection();
            invalidServices.AddLogging();
            invalidServices.AddControlPlaneInfrastructure(Configuration(
                root,
                includeProviderEndpoints: true,
                svixRequestTimeout: "00:00:30.001"));
            await using ServiceProvider invalidProvider = invalidServices.BuildServiceProvider();
            await Assert.That(() => invalidProvider.GetRequiredService<IOptions<SvixOptions>>().Value)
                .Throws<OptionsValidationException>();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static IConfiguration Configuration(
        string root,
        bool includeProviderEndpoints,
        bool includeAuthToken = true,
        string? svixRequestTimeout = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["CredentialProtection:KeyDirectory"] = Path.Combine(root, "keys"),
            ["CredentialProtection:CredentialDirectory"] = Path.Combine(root, "credentials")
        };
        if (includeAuthToken)
        {
            values["Svix:AuthToken"] = "task-9-characterization-token";
        }

        if (includeProviderEndpoints)
        {
            values["Svix:Endpoint"] = "https://svix.invalid";
            values["Cerbos:Endpoint"] = "http://cerbos.invalid";
            values["Cerbos:PolicyBundleVersion"] = "task_9";
        }

        if (svixRequestTimeout is not null)
        {
            values["Svix:RequestTimeout"] = svixRequestTimeout;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private sealed class StaticResponseHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(statusCode));
    }
}

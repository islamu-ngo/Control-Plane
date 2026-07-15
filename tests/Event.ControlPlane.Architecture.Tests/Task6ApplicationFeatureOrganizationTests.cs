// ABOUTME: Enforces Task 6 CQRS organization and MediatR handler coverage for provisioning features.
// ABOUTME: Preserves cohesive multi-request handlers while rejecting aggregate files with separate command and query handlers.

using System.Text.RegularExpressions;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using MediatR;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class Task6ApplicationFeatureOrganizationTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private static readonly string ApplicationFeaturesRoot = Path.Combine(
        RepositoryRoot,
        "src/Event.ControlPlane.Application/Features");
    private static readonly string[] FeatureNames =
    [
        "InfrastructureConnections",
        "Deployments",
        "ManagedInstances",
        "Operations",
        "Onboarding"
    ];
    private static readonly string[] RemovedAggregateFiles =
    [
        "Deployments/EventDeploymentPreviewHandlers.cs",
        "ManagedInstances/ManagedEventInstanceFeature.cs",
        "ManagedInstances/ManagedEventInstanceRegistrationFeature.cs",
        "ManagedInstances/ProviderReconciliationFeature.cs",
        "Operations/ProvisioningOperationFeature.cs"
    ];

    [Test]
    public async Task Task6Features_HaveNoUnapprovedCommandQueryHandlerAggregates()
    {
        var violations = FeatureFiles()
            .SelectMany(path => CommandQueryHandlerAggregateViolations(
                RelativePath(path),
                File.ReadAllText(path)))
            .ToArray();

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
        await Assert.That(RemovedAggregateFiles.Where(path => File.Exists(Path.Combine(ApplicationFeaturesRoot, path))))
            .IsEmpty();
    }

    [Test]
    public async Task Task6Requests_HaveExactlyOneDiscoveredMediatRHandler()
    {
        var assembly = typeof(CreateCoolifyConnectionCommand).Assembly;
        var applicationTypes = assembly.GetTypes();
        var featureNamespaces = FeatureNames
            .Select(name => $"Event.ControlPlane.Application.Features.{name}")
            .ToHashSet(StringComparer.Ordinal);
        var violations = new List<string>();

        foreach (var requestType in applicationTypes.Where(type =>
                     featureNamespaces.Contains(type.Namespace ?? string.Empty)
                     && type is { IsAbstract: false, IsInterface: false }))
        {
            var requestContract = requestType.GetInterfaces().SingleOrDefault(type =>
                type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IRequest<>));
            if (requestContract is null)
            {
                continue;
            }

            var responseType = requestContract.GetGenericArguments()[0];
            var handlerContract = typeof(IRequestHandler<,>).MakeGenericType(requestType, responseType);
            var handlers = applicationTypes.Where(type =>
                    type is { IsAbstract: false, IsInterface: false }
                    && handlerContract.IsAssignableFrom(type))
                .ToArray();
            if (handlers.Length != 1)
            {
                violations.Add($"{requestType.FullName}: {handlers.Length} handlers");
            }
        }

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task CommandQueryHandlerAggregateNegativeFixture_IsRejected()
    {
        var fixture = Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/task-6-co-located-command-query-handlers.cs.txt");
        var source = await File.ReadAllTextAsync(fixture);
        var violations = CommandQueryHandlerAggregateViolations(RelativePath(fixture), source).ToArray();

        await Assert.That(violations).Count().IsEqualTo(1);
        await Assert.That(violations[0]).Contains("separate command and query handlers must not share a file");
    }

    private static string[] FeatureFiles() =>
        FeatureNames.SelectMany(feature => Directory.EnumerateFiles(
                Path.Combine(ApplicationFeaturesRoot, feature),
                "*.cs",
                SearchOption.AllDirectories))
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static IEnumerable<string> CommandQueryHandlerAggregateViolations(
        string path,
        string source)
    {
        if (HandlerTypePattern().Matches(source).Count > 1
            && CommandHandlerContractPattern().IsMatch(source)
            && QueryHandlerContractPattern().IsMatch(source))
        {
            yield return $"{path}: separate command and query handlers must not share a file";
        }
    }

    private static string RelativePath(string path) =>
        Path.GetRelativePath(RepositoryRoot, path).Replace('\\', '/');

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }

    private static Regex HandlerTypePattern() =>
        new(
            @"^(?:(?:public|internal|file|private|protected|sealed|abstract|static|partial|readonly|ref|unsafe)\s+)*class\s+[A-Za-z_][A-Za-z0-9_]*Handler\b",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static Regex CommandHandlerContractPattern() =>
        new(
            @"IRequestHandler\s*<\s*[A-Za-z_][A-Za-z0-9_]*Command\b",
            RegexOptions.CultureInvariant);

    private static Regex QueryHandlerContractPattern() =>
        new(
            @"IRequestHandler\s*<\s*[A-Za-z_][A-Za-z0-9_]*Query\b",
            RegexOptions.CultureInvariant);
}

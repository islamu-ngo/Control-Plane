// ABOUTME: Enforces Task 5 folder ownership and MediatR handler coverage for organized features.
// ABOUTME: Uses an isolated negative fixture without changing the Task 1 structural baseline.

using System.Text.RegularExpressions;
using Event.ControlPlane.Application.Features.Customers;
using MediatR;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class Task5ApplicationFeatureOrganizationTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private static readonly string ApplicationFeaturesRoot = Path.Combine(
        RepositoryRoot,
        "src/Event.ControlPlane.Application/Features");
    private static readonly string[] FeatureNames =
    [
        "Customers",
        "Partners",
        "Operators",
        "Support",
        "Evidence",
        "Fleet"
    ];
    private static readonly string[] RemovedAggregateFiles =
    [
        "Customers/CustomerAccountFeature.cs",
        "Customers/CustomerProvisioningProfileFeature.cs",
        "Customers/PartnerMachineCustomerFeature.cs",
        "Partners/PartnerAccountFeature.cs",
        "Operators/OperatorAdministrationFeature.cs",
        "Support/SupportGrantFeature.cs",
        "Evidence/EvidenceExportFeature.cs",
        "Fleet/FleetOperationsFeature.cs"
    ];

    [Test]
    public async Task Task5Types_LiveInFocusedFoldersWithOnePrimaryTypePerFile()
    {
        var files = OrganizedFiles();
        var violations = files.SelectMany(FolderViolations).ToArray();

        await Assert.That(files).Count().IsEqualTo(91);
        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
        await Assert.That(RemovedAggregateFiles.Where(path => File.Exists(Path.Combine(ApplicationFeaturesRoot, path))))
            .IsEmpty();
    }

    [Test]
    public async Task Task5Requests_HaveExactlyOneDiscoveredMediatRHandler()
    {
        var assembly = typeof(CreateCustomerAccountCommand).Assembly;
        var applicationTypes = assembly.GetTypes();
        var violations = new List<string>();

        foreach (var file in OrganizedFiles().Where(path => path.Contains("/Requests/", StringComparison.Ordinal)))
        {
            var typeName = Path.GetFileNameWithoutExtension(file);
            var featureName = FeatureName(file);
            var requestType = assembly.GetType(
                $"Event.ControlPlane.Application.Features.{featureName}.{typeName}",
                throwOnError: false);
            if (requestType is null)
            {
                violations.Add($"{file}: request type not found");
                continue;
            }

            var requestContract = requestType.GetInterfaces().SingleOrDefault(type =>
                type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IRequest<>));
            if (requestContract is null)
            {
                violations.Add($"{file}: IRequest<TResponse> not found");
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
    public async Task FolderConventionNegativeFixture_IsRejected()
    {
        var fixture = Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/task-5-application-feature-folder-negative.txt");
        var paths = File.ReadLines(fixture)
            .Where(line => !string.IsNullOrWhiteSpace(line) && !line.StartsWith('#'))
            .ToArray();
        var violations = paths.SelectMany(FolderViolations).ToArray();

        await Assert.That(paths).Count().IsEqualTo(1);
        await Assert.That(violations.Any(violation =>
                violation.Contains("handler must live under Handlers", StringComparison.Ordinal)))
            .IsTrue();
    }

    private static string[] OrganizedFiles() =>
        FeatureNames.SelectMany(feature => Directory.EnumerateFiles(
                Path.Combine(ApplicationFeaturesRoot, feature),
                "*.cs",
                SearchOption.AllDirectories))
            .Select(RelativePath)
            .Where(path => path.Contains("/Contracts/", StringComparison.Ordinal)
                || path.Contains("/Requests/", StringComparison.Ordinal)
                || path.Contains("/Handlers/", StringComparison.Ordinal)
                || path.Contains("/Validators/", StringComparison.Ordinal)
                || path.Contains("/Services/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static IEnumerable<string> FolderViolations(string path)
    {
        var fileName = Path.GetFileNameWithoutExtension(path);
        if (fileName.EndsWith("Handler", StringComparison.Ordinal)
            && !path.Contains("/Handlers/", StringComparison.Ordinal))
        {
            yield return $"{path}: handler must live under Handlers";
        }

        if (path.Contains("/Requests/Commands/", StringComparison.Ordinal)
            && !fileName.EndsWith("Command", StringComparison.Ordinal))
        {
            yield return $"{path}: command request name mismatch";
        }

        if (path.Contains("/Requests/Queries/", StringComparison.Ordinal)
            && !fileName.EndsWith("Query", StringComparison.Ordinal))
        {
            yield return $"{path}: query request name mismatch";
        }

        if (path.Contains("/Handlers/", StringComparison.Ordinal)
            && !fileName.EndsWith("Handler", StringComparison.Ordinal))
        {
            yield return $"{path}: handler name mismatch";
        }

        if (path.Contains("/Validators/", StringComparison.Ordinal)
            && !fileName.Contains("Validator", StringComparison.Ordinal))
        {
            yield return $"{path}: validator name mismatch";
        }

        if (!File.Exists(Path.Combine(RepositoryRoot, path)))
        {
            yield break;
        }

        var source = File.ReadAllText(Path.Combine(RepositoryRoot, path));
        var lines = File.ReadLines(Path.Combine(RepositoryRoot, path)).Take(2).ToArray();
        if (lines.Length != 2 || lines.Any(line => !line.StartsWith("// ABOUTME:", StringComparison.Ordinal)))
        {
            yield return $"{path}: missing ABOUTME header";
        }

        var primaryTypes = PrimaryTypePattern().Matches(source)
            .Select(match => match.Groups[1].Value)
            .ToArray();
        if (primaryTypes.Length != 1 || !string.Equals(primaryTypes.SingleOrDefault(), fileName, StringComparison.Ordinal))
        {
            yield return $"{path}: expected one primary type named {fileName}";
        }
    }

    private static string FeatureName(string path)
    {
        const string marker = "/Features/";
        var start = path.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        return path[start..path.IndexOf('/', start)];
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

    private static Regex PrimaryTypePattern() =>
        new(
            @"^(?:(?:public|internal|file|private|protected|sealed|abstract|static|partial|readonly|ref|unsafe)\s+)*(?:class|record(?:\s+(?:class|struct))?|struct|interface|enum)\s+([A-Za-z_][A-Za-z0-9_]*)",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);
}

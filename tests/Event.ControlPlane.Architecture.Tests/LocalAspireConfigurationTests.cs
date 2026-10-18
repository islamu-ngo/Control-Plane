// ABOUTME: Guards collision-free local host bindings for provider containers owned by the private AppHost.
// ABOUTME: Keeps provider container ports stable while Aspire assigns private host ports dynamically.

using System.Text;
using System.Text.RegularExpressions;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class LocalAspireConfigurationTests
{
    private const string CerbosHttpEndpoint =
        ".WithHttpEndpoint(targetPort: 3592, name: \"http\")";
    private const string CerbosGrpcEndpoint =
        ".WithEndpoint(targetPort: 3593, name: \"grpc\", scheme: \"http\")";
    private const string SvixHttpEndpoint =
        ".WithHttpEndpoint(targetPort: 8071, name: \"http\")";

    [Test]
    public async Task ProviderEndpoints_RetainContainerPortsWithoutFixedHostBindings()
    {
        string root = FindRepositoryRoot();
        string source = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.AppHost/Program.cs"));

        int cerbosStart = source.IndexOf("var cerbos = builder", StringComparison.Ordinal);
        int svixStart = source.IndexOf("var svix = builder", StringComparison.Ordinal);
        int providersEnd = source.IndexOf(
            "if (builder.Configuration.GetValue<bool>(\"PlatformDependenciesOnly\"))",
            StringComparison.Ordinal);

        await Assert.That(cerbosStart).IsGreaterThanOrEqualTo(0);
        await Assert.That(svixStart).IsGreaterThan(cerbosStart);
        await Assert.That(providersEnd).IsGreaterThan(svixStart);
        await Assert.That(FindProviderEndpointApiShapeViolations(
            source[cerbosStart..svixStart],
            CerbosHttpEndpoint,
            CerbosGrpcEndpoint)).IsEmpty();
        await Assert.That(FindProviderEndpointApiShapeViolations(
            source[svixStart..providersEnd],
            SvixHttpEndpoint)).IsEmpty();
    }

    [Test]
    public async Task LocalSvixToken_DoesNotExpireWhileTheAppHostIsRunning()
    {
        string source = await File.ReadAllTextAsync(Path.Combine(
            FindRepositoryRoot(),
            "src/Event.ControlPlane.AppHost/Program.cs"));
        int tokenStart = source.IndexOf("static string CreateSvixAuthToken", StringComparison.Ordinal);
        int tokenEnd = source.IndexOf("static string Base64Url", tokenStart, StringComparison.Ordinal);

        await Assert.That(tokenStart).IsGreaterThanOrEqualTo(0);
        await Assert.That(tokenEnd).IsGreaterThan(tokenStart);
        string tokenSource = source[tokenStart..tokenEnd];
        await Assert.That(tokenSource).Contains("nbf = now - 5");
        await Assert.That(tokenSource).Contains("iss = \"svix-server\"");
        await Assert.That(tokenSource).Contains("sub = \"org_control_plane_development\"");
        await Assert.That(tokenSource).DoesNotContain("exp =");
    }

    [Test]
    public async Task SecurityContractApiRelay_DoesNotAlterTheOrdinaryBlazorApiReference()
    {
        string source = await File.ReadAllTextAsync(Path.Combine(
            FindRepositoryRoot(),
            "src/Event.ControlPlane.AppHost/Program.cs"));

        await Assert.That(source).Contains(
            "string? securityContractApiProxyUrl = builder.Configuration[\"SecurityContractApiProxyUrl\"]");
        await Assert.That(source).Contains(
            "blazor.WithEnvironment(\"ControlPlaneApi__BaseUrl\", securityContractApiProxyUrl)");
        await Assert.That(source).Contains(
            "blazor.WithEnvironment(\"ControlPlaneApi__BaseUrl\", api.GetEndpoint(\"http\"))");
        await Assert.That(source).Contains(".WithReference(api)");
        await Assert.That(source).Contains(".WaitFor(api)");
    }

    [Test]
    [Arguments("named", ".WithHttpEndpoint(targetPort: 3592, port: 3592, name: \"http\")")]
    [Arguments("positional-http", ".WithHttpEndpoint(3592, 3592, \"http\")")]
    [Arguments("positional-generic", ".WithEndpoint(3593, 3593, \"grpc\", scheme: \"http\")")]
    [Arguments("https", ".WithHttpsEndpoint(targetPort: 3592, port: 3592, name: \"https\")")]
    [Arguments("callback", ".WithEndpoint(\"grpc\", endpoint => endpoint.Port = 3593)")]
    [Arguments("token-whitespace", ". WithEndpoint(3593, 3593, \"grpc\", scheme: \"http\")")]
    [Arguments("token-comment", "./*comment*/WithEndpoint(3593, 3593, \"grpc\", scheme: \"http\")")]
    [Arguments(
        "explicit-generic",
        ".WithEndpoint<ContainerResource>(3593, 3593, \"grpc\", scheme: \"http\")")]
    [Arguments(
        "computed-callback",
        "const int GrpcHostPort = 3_500 + 93; .WithEndpoint(\"grpc\", endpoint => endpoint.Port = GrpcHostPort)")]
    public async Task ProviderEndpointGuard_RejectsEachNonCanonicalEndpointIndependently(
        string mutation,
        string mutatedSource)
    {
        await Assert.That(mutation).IsNotEmpty();
        await Assert.That(FindProviderEndpointApiShapeViolations(mutatedSource)).IsNotEmpty();
    }

    [Test]
    public async Task ProviderEndpointGuard_RejectsAnAdditionalEndpointAfterCanonicalEndpoints()
    {
        string mutatedSource = $"""
            {CerbosHttpEndpoint}
            {CerbosGrpcEndpoint}
            .WithHttpEndpoint(targetPort: 9999, name: "additional")
            """;

        await Assert.That(FindProviderEndpointApiShapeViolations(
            mutatedSource,
            CerbosHttpEndpoint,
            CerbosGrpcEndpoint)).IsNotEmpty();
    }

    private static IReadOnlyList<string> FindProviderEndpointApiShapeViolations(
        string source,
        params string[] canonicalEndpoints)
    {
        var violations = new List<string>();
        string remaining = RemoveCSharpTrivia(source);

        foreach (string endpoint in canonicalEndpoints)
        {
            string normalizedEndpoint = RemoveCSharpTrivia(endpoint);
            int index = remaining.IndexOf(normalizedEndpoint, StringComparison.Ordinal);
            if (index < 0)
            {
                violations.Add($"missing canonical endpoint: {endpoint}");
                continue;
            }

            remaining = remaining.Remove(index, normalizedEndpoint.Length);
        }

        if (Regex.IsMatch(remaining, @"\.(?:WithEndpoint|WithHttpEndpoint|WithHttpsEndpoint)\b"))
        {
            violations.Add("provider chain contains a noncanonical endpoint invocation");
        }

        if (Regex.IsMatch(remaining, @"\bPort="))
        {
            violations.Add("provider endpoint assigns an annotation host port");
        }

        return violations;
    }

    private static string RemoveCSharpTrivia(string source)
    {
        var result = new StringBuilder(source.Length);
        bool inString = false;
        bool inVerbatimString = false;
        bool inCharacter = false;

        for (int index = 0; index < source.Length; index++)
        {
            char current = source[index];
            if (inString)
            {
                result.Append(current);
                if (inVerbatimString && current == '"' && index + 1 < source.Length && source[index + 1] == '"')
                {
                    result.Append(source[++index]);
                }
                else if (!inVerbatimString && current == '\\' && index + 1 < source.Length)
                {
                    result.Append(source[++index]);
                }
                else if (current == '"')
                {
                    inString = false;
                    inVerbatimString = false;
                }

                continue;
            }

            if (inCharacter)
            {
                result.Append(current);
                if (current == '\\' && index + 1 < source.Length)
                {
                    result.Append(source[++index]);
                }
                else if (current == '\'')
                {
                    inCharacter = false;
                }

                continue;
            }

            if (current == '/' && index + 1 < source.Length && source[index + 1] == '/')
            {
                index += 2;
                while (index < source.Length && source[index] != '\n')
                {
                    index++;
                }

                index--;
                continue;
            }

            if (current == '/' && index + 1 < source.Length && source[index + 1] == '*')
            {
                index += 2;
                while (index + 1 < source.Length && (source[index] != '*' || source[index + 1] != '/'))
                {
                    index++;
                }

                index++;
                continue;
            }

            if (char.IsWhiteSpace(current))
            {
                continue;
            }

            result.Append(current);
            if (current == '"')
            {
                inString = true;
                inVerbatimString = index > 0 && source[index - 1] == '@';
            }
            else if (current == '\'')
            {
                inCharacter = true;
            }
        }

        return result.ToString();
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Repository root was not found.");
    }
}

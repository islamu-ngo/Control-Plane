// ABOUTME: Verifies focused ownership for Task 2 account, deployment, and shared Domain types.
// ABOUTME: Rejects multi-primary source input while documenting the exact post-split file map.

using System.Text.RegularExpressions;

namespace ControlPlane.Architecture.Tests;

public sealed class Task2DomainStructureTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static readonly IReadOnlyDictionary<string, string> FocusedTypeFiles =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["src/ControlPlane.Domain/Accounts/AccountStatus.cs"] = "AccountStatus",
            ["src/ControlPlane.Domain/Accounts/ControlPlaneCapacityPolicy.cs"] = "ControlPlaneCapacityPolicy",
            ["src/ControlPlane.Domain/Accounts/CustomerAccount.cs"] = "CustomerAccount",
            ["src/ControlPlane.Domain/Accounts/OperatorAccount.cs"] = "OperatorAccount",
            ["src/ControlPlane.Domain/Accounts/OperatorAccounts.cs"] = "OperatorAccounts",
            ["src/ControlPlane.Domain/Accounts/OperatorAccountStatus.cs"] = "OperatorAccountStatus",
            ["src/ControlPlane.Domain/Accounts/OperatorRole.cs"] = "OperatorRole",
            ["src/ControlPlane.Domain/Accounts/OperatorRoleAssignment.cs"] = "OperatorRoleAssignment",
            ["src/ControlPlane.Domain/Accounts/PartnerAccount.cs"] = "PartnerAccount",
            ["src/ControlPlane.Domain/Common/DomainGuard.cs"] = "DomainGuard",
            ["src/ControlPlane.Domain/Common/DomainIdentity.cs"] = "DomainIdentity",
            ["src/ControlPlane.Domain/Common/UtcTime.cs"] = "UtcTime",
            ["src/ControlPlane.Domain/Deployments/EventDeployment.cs"] = "EventDeployment",
            ["src/ControlPlane.Domain/Deployments/EventDeploymentStatus.cs"] = "EventDeploymentStatus",
            ["src/ControlPlane.Domain/Deployments/InstanceCompatibilityState.cs"] = "InstanceCompatibilityState",
            ["src/ControlPlane.Domain/Deployments/InstanceRegistrationState.cs"] = "InstanceRegistrationState",
            ["src/ControlPlane.Domain/Deployments/InstanceTrustState.cs"] = "InstanceTrustState",
            ["src/ControlPlane.Domain/Deployments/ManagedEventEnvironment.cs"] = "ManagedEventEnvironment",
            ["src/ControlPlane.Domain/Deployments/ManagedEventInstance.cs"] = "ManagedEventInstance",
            ["src/ControlPlane.Domain/Deployments/ManagedEventInstanceOrigin.cs"] = "ManagedEventInstanceOrigin"
        };

    [Test]
    public async Task AccountDeploymentAndSharedDomainTypes_HaveFocusedOwnership()
    {
        foreach (var (relativePath, expectedType) in FocusedTypeFiles)
        {
            var source = File.ReadAllText(Path.Combine(RepositoryRoot, relativePath));
            var types = TopLevelTypePattern().Matches(source);

            await Assert.That(types).Count().IsEqualTo(1);
            await Assert.That(types[0].Groups[1].Value).IsEqualTo(expectedType);
            await Assert.That(source.StartsWith("// ABOUTME:", StringComparison.Ordinal)).IsTrue();
        }

        await Assert.That(File.Exists(Path.Combine(
            RepositoryRoot,
            "src/ControlPlane.Domain/Accounts/Accounts.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(
            RepositoryRoot,
            "src/ControlPlane.Domain/Common/DomainConventions.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(
            RepositoryRoot,
            "src/ControlPlane.Domain/Deployments/Deployments.cs"))).IsFalse();
    }

    [Test]
    public async Task MultiPrimaryDomainFixture_IsRejected()
    {
        const string multiPrimaryFixture = """
            namespace ControlPlane.Domain.Accounts;

            public sealed class PartnerAccount;
            public sealed class CustomerAccount;
            """;

        await Assert.That(TopLevelTypePattern().Matches(multiPrimaryFixture)).Count().IsEqualTo(2);
    }

    private static Regex TopLevelTypePattern() =>
        new(
            @"^(?:(?:public|internal|file|private|protected|sealed|abstract|static|partial|readonly|ref|unsafe)\s+)*(?:class|record(?:\s+(?:class|struct))?|struct|interface|enum)\s+([A-Za-z_][A-Za-z0-9_]*)",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate ControlPlane.slnx.");
    }
}

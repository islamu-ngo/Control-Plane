// ABOUTME: Verifies focused ownership for Task 2 account, deployment, and shared Domain types.
// ABOUTME: Rejects multi-primary source input while documenting the exact post-split file map.

using System.Text.RegularExpressions;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class Task2DomainStructureTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static readonly IReadOnlyDictionary<string, string> FocusedTypeFiles =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["src/Event.ControlPlane.Domain/Accounts/AccountStatus.cs"] = "AccountStatus",
            ["src/Event.ControlPlane.Domain/Accounts/ControlPlaneCapacityPolicy.cs"] = "ControlPlaneCapacityPolicy",
            ["src/Event.ControlPlane.Domain/Accounts/CustomerAccount.cs"] = "CustomerAccount",
            ["src/Event.ControlPlane.Domain/Accounts/OperatorAccount.cs"] = "OperatorAccount",
            ["src/Event.ControlPlane.Domain/Accounts/OperatorAccounts.cs"] = "OperatorAccounts",
            ["src/Event.ControlPlane.Domain/Accounts/OperatorAccountStatus.cs"] = "OperatorAccountStatus",
            ["src/Event.ControlPlane.Domain/Accounts/OperatorRole.cs"] = "OperatorRole",
            ["src/Event.ControlPlane.Domain/Accounts/OperatorRoleAssignment.cs"] = "OperatorRoleAssignment",
            ["src/Event.ControlPlane.Domain/Accounts/PartnerAccount.cs"] = "PartnerAccount",
            ["src/Event.ControlPlane.Domain/Common/DomainGuard.cs"] = "DomainGuard",
            ["src/Event.ControlPlane.Domain/Common/DomainIdentity.cs"] = "DomainIdentity",
            ["src/Event.ControlPlane.Domain/Common/UtcTime.cs"] = "UtcTime",
            ["src/Event.ControlPlane.Domain/Deployments/EventDeployment.cs"] = "EventDeployment",
            ["src/Event.ControlPlane.Domain/Deployments/EventDeploymentStatus.cs"] = "EventDeploymentStatus",
            ["src/Event.ControlPlane.Domain/Deployments/InstanceCompatibilityState.cs"] = "InstanceCompatibilityState",
            ["src/Event.ControlPlane.Domain/Deployments/InstanceRegistrationState.cs"] = "InstanceRegistrationState",
            ["src/Event.ControlPlane.Domain/Deployments/InstanceTrustState.cs"] = "InstanceTrustState",
            ["src/Event.ControlPlane.Domain/Deployments/ManagedEventEnvironment.cs"] = "ManagedEventEnvironment",
            ["src/Event.ControlPlane.Domain/Deployments/ManagedEventInstance.cs"] = "ManagedEventInstance",
            ["src/Event.ControlPlane.Domain/Deployments/ManagedEventInstanceOrigin.cs"] = "ManagedEventInstanceOrigin"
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
            "src/Event.ControlPlane.Domain/Accounts/Accounts.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Domain/Common/DomainConventions.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Domain/Deployments/Deployments.cs"))).IsFalse();
    }

    [Test]
    public async Task MultiPrimaryDomainFixture_IsRejected()
    {
        const string multiPrimaryFixture = """
            namespace Event.ControlPlane.Domain.Accounts;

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
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }
}

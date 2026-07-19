// ABOUTME: Verifies infrastructure connection validation evidence and terminal lifecycle rules.
// ABOUTME: Protects last-known-good capabilities and opaque credential references across failures.

using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class InfrastructureConnectionTests
{
    private static readonly DateTimeOffset CreatedAt =
        new(2026, 7, 11, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task FailedValidation_PreservesLastKnownGoodEvidence()
    {
        var connection = CreateConnection();
        var successfulAt = CreatedAt.AddMinutes(1);
        var failedAt = CreatedAt.AddMinutes(2);

        connection.RecordSuccessfulValidation(
            "4.1.2",
            1,
            ["projects.read", "services.read"],
            successfulAt);
        connection.RecordFailedValidation("coolify_unreachable", failedAt);

        await Assert.That(connection.LastValidatedAt).IsEqualTo(failedAt);
        await Assert.That(connection.LastSuccessfulValidationAt).IsEqualTo(successfulAt);
        await Assert.That(connection.LastValidationSucceeded).IsFalse();
        await Assert.That(connection.LastValidationErrorCode).IsEqualTo("coolify_unreachable");
        await Assert.That(connection.Capabilities).IsEquivalentTo(["projects.read", "services.read"]);
    }

    [Test]
    public async Task DisabledConnection_CannotValidateOrReplaceCredential()
    {
        var connection = CreateConnection();
        connection.SetEnabled(false, CreatedAt.AddMinutes(1));

        await Assert.That(() => connection.RecordSuccessfulValidation(
                "4.1.2",
                1,
                [],
                CreatedAt.AddMinutes(2)))
            .Throws<InvalidOperationException>();
        await Assert.That(() => connection.RecordFailedValidation("coolify_unreachable", CreatedAt.AddMinutes(2)))
            .Throws<InvalidOperationException>();
        await Assert.That(() => connection.ReplaceCredentialReference("replacement", CreatedAt.AddMinutes(2)))
            .Throws<InvalidOperationException>();
        await Assert.That(connection.CredentialReference).IsEqualTo("credential-ref");
    }

    [Test]
    public async Task Revocation_IsTerminalAndClearsTheLiveCredentialReference()
    {
        var connection = CreateConnection();
        connection.RecordSuccessfulValidation(
            "4.1.2",
            1,
            ["projects.read"],
            CreatedAt.AddMinutes(1));
        connection.Revoke(CreatedAt.AddMinutes(2));

        await Assert.That(connection.Status).IsEqualTo(InfrastructureConnectionStatus.Revoked);
        await Assert.That(connection.CredentialReference).IsNull();
        await Assert.That(() => connection.RequireCredentialReference())
            .Throws<InvalidOperationException>();
        await Assert.That(connection.Capabilities).IsEquivalentTo(["projects.read"]);
        await Assert.That(connection.LastSuccessfulValidationAt).IsEqualTo(CreatedAt.AddMinutes(1));
        await Assert.That(() => connection.SetEnabled(true, CreatedAt.AddMinutes(3)))
            .Throws<InvalidOperationException>();
        await Assert.That(() => connection.UpdateConnection(
                new Uri("https://replacement.example"),
                "24",
                CreatedAt.AddMinutes(3)))
            .Throws<InvalidOperationException>();
        await Assert.That(() => connection.ReplaceCredentialReference("replacement", CreatedAt.AddMinutes(3)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task CapabilityPolicy_RequiresExactCapabilityOnLatestSuccessfulSnapshot()
    {
        var connection = CreateConnection();
        connection.RecordSuccessfulValidation(
            "4.1.2",
            CoolifyCapabilityNames.SnapshotVersion,
            [CoolifyCapabilityNames.TeamRead],
            CreatedAt.AddMinutes(1));

        await Assert.That(CoolifyConnectionCapabilityPolicy.Supports(
            connection,
            CoolifyCapabilityNames.ServicesRedeploy)).IsFalse();

        connection.RecordSuccessfulValidation(
            "4.1.2",
            CoolifyCapabilityNames.SnapshotVersion,
            [CoolifyCapabilityNames.TeamRead, CoolifyCapabilityNames.ServicesRedeploy],
            CreatedAt.AddMinutes(2));

        await Assert.That(CoolifyConnectionCapabilityPolicy.Supports(
            connection,
            CoolifyCapabilityNames.ServicesRedeploy)).IsTrue();

        connection.RecordFailedValidation("coolify_unreachable", CreatedAt.AddMinutes(3));

        await Assert.That(CoolifyConnectionCapabilityPolicy.Supports(
            connection,
            CoolifyCapabilityNames.ServicesRedeploy)).IsFalse();
    }

    private static InfrastructureConnection CreateConnection() =>
        InfrastructureConnection.CreateCoolify(
            Guid.Parse("0198023c-e800-7000-8000-000000000001"),
            Guid.Parse("0198023c-e800-7000-8000-000000000002"),
            new Uri("https://coolify.example"),
            "23",
            "credential-ref",
            [CoolifyTokenPermission.Read],
            CreatedAt);
}

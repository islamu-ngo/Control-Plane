// ABOUTME: Runs the production Svix adapter against an isolated self-hosted provider graph.
// ABOUTME: Keeps provider idempotency and lookup evidence independent from human authorization scenarios.

using TUnit.Core;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

public sealed class RealSvixContractTests
{
    [Test]
    public async Task RealSvix_PreservesIdempotencyLookupAndOutageRecovery()
    {
        await using var testLock = await PlatformTestLock.AcquireAsync();
        await using var platform = await RealKeycloakFixture.StartAsync();

        await RealSvixAssertions.AssertAsync(platform);
    }
}

// ABOUTME: Verifies exact callback signatures and hostile endpoint rejection without network access.
// ABOUTME: Locks the no-redirect, no-cookie, no-proxy transport posture used for signed callbacks.

using System.Net;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Infrastructure.Callbacks;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class ClientOnboardingCallbackSenderTests
{
    [Test]
    public async Task Sign_ProducesExactCanonicalHmacSha256()
    {
        var signature = ClientOnboardingCallbackSender.Sign(
            "partner-secret",
            1,
            Guid.Parse("01981111-0000-7000-8000-000000000001"),
            2,
            Guid.Parse("01981111-0000-7000-8000-000000000002"),
            "1783864800",
            "{\"schemaVersion\":1,\"eventId\":\"01981111-0000-7000-8000-000000000002\"}");

        await Assert.That(signature).IsEqualTo(
            "7472a1fdda5bab126e4ed475c9dd50ace963dbc66f1f8724a76e4d87ebd72cf9");
    }

    [Test]
    public async Task EndpointPolicy_RejectsEveryNonGlobalIpv4RangeAndRetainsIpv6Protection()
    {
        var policy = new CallbackEndpointPolicy();
        var denied = new[]
        {
            "0.0.0.1", "10.10.1.5", "100.64.0.1", "127.0.0.1", "169.254.1.1",
            "172.16.0.1", "192.0.0.1", "192.0.2.1", "192.88.99.1", "192.168.1.1",
            "198.18.0.1", "198.51.100.1", "203.0.113.1", "224.0.0.1", "240.0.0.1",
            "::", "::1", "::ffff:127.0.0.1", "64:ff9b::a00:1", "64:ff9b:1::1",
            "100::1", "100:0:0:1::1", "2001::1", "2001:2::1", "2001:10::1",
            "2001:db8::1", "2001:c000::1", "2002::1", "2003:4000::1", "2420::1",
            "2640::1", "2a20::1", "2c10::1", "2cff::1", "2d00::1", "2e00::1",
            "3000::1", "3800::1", "3c00::1", "3e00::1", "3f00::1", "3ffe::1",
            "3fff::1", "4000::1", "5f00::1",
            "fc00::1", "fec0::1", "fe80::1", "ff02::1"
        };
        foreach (var address in denied)
        {
            var literal = IPAddress.Parse(address);
            var host = literal.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
                ? $"[{address}]"
                : address;
            await Assert.That(CallbackEndpointGuard.IsPublicAddress(literal)).IsFalse();
            await Assert.That(await policy.IsAllowedAsync(
                new Uri($"https://{host}/callback"),
                CancellationToken.None)).IsFalse();
        }

        var allowed = new[]
        {
            "8.8.8.8", "64:ff9b::808:808", "2001:1::1", "2001:1::2", "2001:1::3",
            "2001:3::1", "2001:4:112::1", "2001:20::1", "2001:30::1",
            "2001:200::1", "2001:bfff::1", "2001:4860:4860::8888", "2003::1",
            "2003:3fff::1", "240f::1", "241f::1", "260f::1", "2610::1",
            "2620::1", "2620:4f:8000::1", "263f::1", "280f::1", "2a0f::1",
            "2a1f::1", "2c0f::1", "2606:4700:4700::1111"
        };
        foreach (var address in allowed)
        {
            var literal = IPAddress.Parse(address);
            var host = literal.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
                ? $"[{address}]"
                : address;
            await Assert.That(CallbackEndpointGuard.IsPublicAddress(literal)).IsTrue();
            await Assert.That(await policy.IsAllowedAsync(
                new Uri($"https://{host}/callback"),
                CancellationToken.None)).IsTrue();
        }
    }

    [Test]
    public async Task PrimaryHandler_DisablesAmbientRequestCapabilities()
    {
        using var handler = ClientOnboardingCallbackSender.CreatePrimaryHandler();

        await Assert.That(handler.AllowAutoRedirect).IsFalse();
        await Assert.That(handler.UseCookies).IsFalse();
        await Assert.That(handler.UseProxy).IsFalse();
        await Assert.That(handler.MaxResponseHeadersLength).IsEqualTo(16);
        await Assert.That(handler.MaxResponseDrainSize)
            .IsEqualTo(ClientOnboardingCallbackSender.MaximumResponseBytes);
    }
}

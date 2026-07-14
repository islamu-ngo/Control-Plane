// ABOUTME: Tests strict local return URL normalization used by login and logout endpoints.
// ABOUTME: Rejects absolute, network-path, backslash, control-character, and non-rooted inputs.

using Event.ControlPlane.Blazor.Authentication;

namespace Event.ControlPlane.Blazor.IntegrationTests;

public sealed class ReturnUrlNormalizerTests
{
    [Arguments("/", "/")]
    [Arguments("/fleet/deployments?state=ready", "/fleet/deployments?state=ready")]
    [Arguments("", "/")]
    [Arguments("relative", "/")]
    [Arguments("//attacker.test/path", "/")]
    [Arguments("/\\attacker.test/path", "/")]
    [Arguments("/fleet\\admin", "/")]
    [Arguments("https://attacker.test/path", "/")]
    [Arguments("/fleet\nadmin", "/")]
    [Test]
    public async Task Normalize_RequiresExactlyOneSafeLeadingSlash(string input, string expected)
    {
        await Assert.That(ReturnUrlNormalizer.Normalize(input)).IsEqualTo(expected);
    }

    [Test]
    public async Task Normalize_NullReturnsRoot()
    {
        await Assert.That(ReturnUrlNormalizer.Normalize(null)).IsEqualTo("/");
    }
}

// ABOUTME: Pins the direct API process configuration and exact-PID Linux signaling boundary.
// ABOUTME: Rejects non-loopback binding and launcher or process-group substitutions without providers.

using System.Diagnostics;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

public sealed class RealApiProcessHostTests
{
    [Test]
    public async Task DirectApiStartInfo_UsesBuiltAssemblyLoopbackAndExactDependencyConfiguration()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.CreateVersion7().ToString("N"));
        var settings = CreateSettings(root);
        var baseUri = new Uri("http://127.0.0.1:45123/");

        ProcessStartInfo startInfo = RealApiProcessHost.CreateStartInfo(settings, baseUri);

        await Assert.That(startInfo.FileName).IsEqualTo("dotnet");
        await Assert.That(startInfo.ArgumentList).HasSingleItem();
        await Assert.That(startInfo.ArgumentList[0]).EndsWith("Event.ControlPlane.API.dll");
        await Assert.That(startInfo.ArgumentList).DoesNotContain("run");
        await Assert.That(startInfo.UseShellExecute).IsFalse();
        await Assert.That(startInfo.RedirectStandardOutput).IsTrue();
        await Assert.That(startInfo.RedirectStandardError).IsTrue();
        await Assert.That(startInfo.Environment["ASPNETCORE_URLS"]).IsEqualTo(baseUri.AbsoluteUri);
        await Assert.That(startInfo.Environment["ConnectionStrings__ControlPlaneDb"])
            .IsEqualTo(settings.DatabaseConnectionString);
        await Assert.That(startInfo.Environment["ApiJwt__Authority"])
            .IsEqualTo(settings.Authority.AbsoluteUri);
        await Assert.That(startInfo.Environment["Cerbos__Endpoint"])
            .IsEqualTo(settings.CerbosEndpoint.AbsoluteUri);
        await Assert.That(startInfo.Environment["Svix__Endpoint"])
            .IsEqualTo(settings.SvixEndpoint.AbsoluteUri);
        await Assert.That(startInfo.Environment["CredentialProtection__KeyDirectory"])
            .StartsWith(root);
        await Assert.That(startInfo.Environment["CredentialProtection__CredentialDirectory"])
            .StartsWith(root);
    }

    [Test]
    public async Task DirectApiStartInfo_RejectsNonLoopbackOrCredentialBearingUrls()
    {
        RealApiProcessSettings settings = CreateSettings(Path.GetTempPath());

        await Assert.That(() => RealApiProcessHost.CreateStartInfo(
                settings,
                new Uri("http://example.com:45123/")))
            .Throws<ArgumentException>();
        await Assert.That(() => RealApiProcessHost.CreateStartInfo(
                settings,
                new Uri("http://user:password@127.0.0.1:45123/")))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task DirectApiHarnessSource_SignalsOnlyCapturedPidAndDiscardsOutput()
    {
        string source = await File.ReadAllTextAsync(Path.Combine(
            FindRepositoryRoot(),
            "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/RealApiProcessHost.cs"));

        await Assert.That(source).Contains("[LibraryImport(\"libc\", EntryPoint = \"kill\"");
        await Assert.That(source).Contains("Kill(_ownedProcessId, Sigterm)");
        await Assert.That(source).Contains("_process.StartTime.ToUniversalTime() != _ownedProcessStartTimeUtc");
        await Assert.That(source).Contains("_process.HasExited");
        await Assert.That(source).Contains("CopyToAsync(Stream.Null)");
        await Assert.That(source).Contains("OperatingSystem.IsLinux()");
        await Assert.That(source).DoesNotContain("dotnet run");
        await Assert.That(source).DoesNotContain("Process.GetProcesses");
        await Assert.That(source).DoesNotContain("entireProcessTree: true");
        await Assert.That(source).DoesNotContain("killpg");
        await Assert.That(source).DoesNotContain("pkill");
    }

    private static RealApiProcessSettings CreateSettings(string stateRoot) =>
        new(
            new Uri("http://127.0.0.1:45001/realms/ISLAMU-Control-Plane-Admin"),
            new Uri("http://127.0.0.1:45002/"),
            new Uri("http://127.0.0.1:45003/"),
            "test-only-svix-token",
            "Host=127.0.0.1;Port=45004;Database=controlplane;Username=test;Password=test",
            stateRoot);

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

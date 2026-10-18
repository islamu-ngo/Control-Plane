// ABOUTME: Owns an exact direct API process for real readiness stop-and-recovery verification.
// ABOUTME: Signals only the captured Linux PID and discards all child output without retaining secrets.

using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Event.ControlPlane.API.Authentication;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

internal sealed record RealApiProcessSettings(
    Uri Authority,
    Uri CerbosEndpoint,
    Uri SvixEndpoint,
    string SvixAuthToken,
    string DatabaseConnectionString,
    string StateRoot)
{
    internal static RealApiProcessSettings FromFixture(
        RealKeycloakFixture fixture,
        string stateRoot) =>
        new(
            new Uri(fixture.Authority),
            fixture.CerbosEndpoint,
            fixture.SvixBaseUri,
            fixture.SvixAuthToken,
            fixture.DatabaseConnectionString,
            stateRoot);
}

internal sealed partial class RealApiProcessHost : IAsyncDisposable
{
    private const int Sigterm = 15;
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan GracefulStopTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan KillTimeout = TimeSpan.FromSeconds(10);
    private readonly Process _process;
    private readonly int _ownedProcessId;
    private readonly DateTime _ownedProcessStartTimeUtc;
    private readonly Task _stdoutDrain;
    private readonly Task _stderrDrain;
    private readonly string _stateRoot;
    private bool _stopped;

    private RealApiProcessHost(
        Process process,
        Uri baseUri,
        string stateRoot,
        Task stdoutDrain,
        Task stderrDrain)
    {
        _process = process;
        _ownedProcessId = process.Id;
        _ownedProcessStartTimeUtc = process.StartTime.ToUniversalTime();
        _stdoutDrain = stdoutDrain;
        _stderrDrain = stderrDrain;
        _stateRoot = stateRoot;
        BaseUri = baseUri;
    }

    internal Uri BaseUri { get; }
    internal int ProcessId => _ownedProcessId;
    internal DateTime ProcessStartTimeUtc => _ownedProcessStartTimeUtc;
    internal bool HasExited => _process.HasExited;

    internal static async Task<RealApiProcessHost> StartAsync(
        RealApiProcessSettings settings,
        Uri? baseUri = null,
        CancellationToken cancellationToken = default)
    {
        EnsureLinux();
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(settings.StateRoot);
        Uri effectiveBaseUri = baseUri ?? ReserveLoopbackBaseUri();
        ProcessStartInfo startInfo = CreateStartInfo(settings, effectiveBaseUri);
        Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The direct API process did not start.");
        Task stdoutDrain = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        Task stderrDrain = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        var host = new RealApiProcessHost(
            process,
            effectiveBaseUri,
            settings.StateRoot,
            stdoutDrain,
            stderrDrain);
        try
        {
            await host.WaitForHealthAsync(HttpStatusCode.OK, StartupTimeout, cancellationToken);
            return host;
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }
    }

    internal static ProcessStartInfo CreateStartInfo(
        RealApiProcessSettings settings,
        Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!baseUri.IsAbsoluteUri
            || baseUri.Scheme != Uri.UriSchemeHttp
            || !baseUri.IsLoopback
            || !string.IsNullOrEmpty(baseUri.UserInfo)
            || !string.IsNullOrEmpty(baseUri.Query)
            || !string.IsNullOrEmpty(baseUri.Fragment))
        {
            throw new ArgumentException("The direct API URL must be absolute loopback HTTP.", nameof(baseUri));
        }

        string apiAssembly = typeof(ControlPlaneJwtAuthenticationExtensions).Assembly.Location;
        if (string.IsNullOrWhiteSpace(apiAssembly) || !File.Exists(apiAssembly))
        {
            throw new FileNotFoundException("The built Control Plane API assembly was not found.");
        }

        string keyDirectory = Path.Combine(settings.StateRoot, "data-protection-keys");
        string credentialDirectory = Path.Combine(settings.StateRoot, "credentials");
        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(apiAssembly)!
        };
        startInfo.ArgumentList.Add(apiAssembly);
        SetEnvironment(startInfo, "DOTNET_ENVIRONMENT", "Development");
        SetEnvironment(startInfo, "ASPNETCORE_ENVIRONMENT", "Development");
        SetEnvironment(startInfo, "ASPNETCORE_URLS", baseUri.AbsoluteUri);
        SetEnvironment(startInfo, "ConnectionStrings__ControlPlaneDb", settings.DatabaseConnectionString);
        SetEnvironment(startInfo, "ApiJwt__Authority", settings.Authority.AbsoluteUri.TrimEnd('/'));
        SetEnvironment(startInfo, "ApiJwt__Audience", "event-control-plane-api");
        SetEnvironment(startInfo, "ApiJwt__AuthorizedParties__0", "islamu-event-control-plane");
        SetEnvironment(startInfo, "PartnerMachineJwt__Authority", settings.Authority.AbsoluteUri.TrimEnd('/'));
        SetEnvironment(startInfo, "PartnerMachineJwt__Audience", "event-control-plane-api");
        SetEnvironment(
            startInfo,
            "PartnerMachineJwt__AuthorizedParties__0",
            "event-control-plane-partner-automation");
        SetEnvironment(startInfo, "CredentialProtection__KeyDirectory", keyDirectory);
        SetEnvironment(startInfo, "CredentialProtection__CredentialDirectory", credentialDirectory);
        SetEnvironment(
            startInfo,
            "ControlPlaneInitialization__DeploymentSecret",
            "local-development-initialization-secret");
        SetEnvironment(startInfo, "Cerbos__Endpoint", settings.CerbosEndpoint.AbsoluteUri);
        SetEnvironment(startInfo, "Cerbos__PolicyBundleVersion", "20260715_1");
        SetEnvironment(startInfo, "Svix__Endpoint", settings.SvixEndpoint.AbsoluteUri);
        SetEnvironment(startInfo, "Svix__AuthToken", settings.SvixAuthToken);
        SetEnvironment(startInfo, "Svix__AllowInsecureLocalHttp", "true");
        SetEnvironment(startInfo, "EventStack__ControlPlanePublicUrl", baseUri.AbsoluteUri);
        startInfo.Environment.Remove("OTEL_EXPORTER_OTLP_ENDPOINT");
        return startInfo;
    }

    internal async Task WaitForHealthAsync(
        HttpStatusCode expectedStatus,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        using var handler = new SocketsHttpHandler { UseProxy = false };
        using var client = new HttpClient(handler)
        {
            BaseAddress = BaseUri,
            Timeout = TimeSpan.FromSeconds(3)
        };
        HttpStatusCode? lastStatus = null;
        while (!deadline.IsCancellationRequested)
        {
            if (_process.HasExited)
            {
                throw new InvalidOperationException("The direct API process exited before becoming ready.");
            }

            try
            {
                using HttpResponseMessage response = await client.GetAsync("/health", deadline.Token);
                lastStatus = response.StatusCode;
                if (lastStatus == expectedStatus)
                {
                    return;
                }
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TaskCanceledException
                && !cancellationToken.IsCancellationRequested)
            {
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), deadline.Token);
        }

        throw new TimeoutException($"The direct API health boundary did not reach {(int)expectedStatus}.");
    }

    internal async Task StopAsync(CancellationToken cancellationToken = default)
    {
        EnsureLinux();
        if (_stopped)
        {
            return;
        }

        if (!_process.HasExited)
        {
            VerifyOwnedProcessIdentity();
            if (Kill(_ownedProcessId, Sigterm) != 0 && !_process.HasExited)
            {
                int error = Marshal.GetLastPInvokeError();
                VerifyOwnedProcessIdentity();
                try
                {
                    _process.Kill();
                }
                catch
                {
                    throw new Win32Exception(
                        error,
                        "SIGTERM and the exact-PID fallback failed for the owned API process.");
                }

                await _process.WaitForExitAsync(cancellationToken)
                    .WaitAsync(KillTimeout, cancellationToken);
            }
            else
            {
                try
                {
                    await _process.WaitForExitAsync(cancellationToken)
                        .WaitAsync(GracefulStopTimeout, cancellationToken);
                }
                catch (TimeoutException)
                {
                    VerifyOwnedProcessIdentity();
                    _process.Kill();
                    await _process.WaitForExitAsync(cancellationToken)
                        .WaitAsync(KillTimeout, cancellationToken);
                }
            }
        }

        await Task.WhenAll(_stdoutDrain, _stderrDrain).WaitAsync(KillTimeout, cancellationToken);
        _stopped = true;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await StopAsync();
        }
        finally
        {
            _process.Dispose();
            await DeleteStateRootAsync(_stateRoot);
        }
    }

    private static void SetEnvironment(ProcessStartInfo startInfo, string name, string value) =>
        startInfo.Environment[name] = value;

    private static Uri ReserveLoopbackBaseUri()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return new Uri($"http://127.0.0.1:{port}/");
    }

    private static void EnsureLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("The exact-PID SIGTERM harness requires Linux.");
        }
    }

    private void VerifyOwnedProcessIdentity()
    {
        if (_process.HasExited
            || _process.Id != _ownedProcessId
            || _process.StartTime.ToUniversalTime() != _ownedProcessStartTimeUtc)
        {
            throw new InvalidOperationException("The owned API process identity changed before signaling.");
        }
    }

    private static async Task DeleteStateRootAsync(string stateRoot)
    {
        for (int attempt = 0; attempt < 20 && Directory.Exists(stateRoot); attempt++)
        {
            try
            {
                Directory.Delete(stateRoot, recursive: true);
            }
            catch (IOException) when (attempt < 19)
            {
                await Task.Delay(100);
            }
            catch (UnauthorizedAccessException) when (attempt < 19)
            {
                await Task.Delay(100);
            }
        }

        if (Directory.Exists(stateRoot))
        {
            throw new IOException("The direct API state directory was not removed.");
        }
    }

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static partial int Kill(int processId, int signal);
}

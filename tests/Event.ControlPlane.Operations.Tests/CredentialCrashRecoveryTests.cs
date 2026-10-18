// ABOUTME: Kills a credential worker after file deletion and proves durable settlement on restart.
// ABOUTME: Uses uniquely named disposable PostgreSQL and asserts bounded secret-safe results.

using System.Diagnostics;
using System.Text.Json;

namespace Event.ControlPlane.Operations.Tests;

public sealed class CredentialCrashRecoveryTests
{
    [Test]
    [Category("Docker")]
    public async Task KilledCredentialWorker_RetainsIntentAndSettlesPrivatelyAfterRestart()
    {
        string container = "event-cp-credential-crash-" + Guid.NewGuid().ToString("N");
        string runtime = Path.Combine(Path.GetTempPath(), container);
        Directory.CreateDirectory(runtime);
        Process? worker = null;
        Task<string>? stdout = null;
        Task<string>? stderr = null;
        bool started = false;
        try
        {
            using JsonDocument matrix = JsonDocument.Parse(File.ReadAllText(Repository.PathIn("deploy/versions/mandatory-dependencies.json")));
            string image = matrix.RootElement.GetProperty("components").GetProperty("postgresql").GetProperty("image").GetString()!;
            await Repository.Run("docker", "run", "--detach", "--name", container, "--publish", "127.0.0.1::5432",
                "--env", "POSTGRES_HOST_AUTH_METHOD=trust", "--env", "POSTGRES_DB=controlplane", image);
            started = true;
            using var readyTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            while (true)
            {
                try { await Repository.Run("docker", "exec", container, "pg_isready", "--username", "postgres", "--dbname", "controlplane"); break; }
                catch (InvalidOperationException) { await Task.Delay(250, readyTimeout.Token); }
            }
            string port = (await Repository.Run("docker", "inspect", "--format", "{{(index (index .NetworkSettings.Ports \"5432/tcp\") 0).HostPort}}", container)).Trim();
            string connection = $"Host=127.0.0.1;Port={port};Database=controlplane;Username=postgres;Include Error Detail=false";
            string configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
            string harness = Repository.PathIn($"tests/Event.ControlPlane.CredentialCrashHarness/bin/{configuration}/net10.0/Event.ControlPlane.CredentialCrashHarness.dll");
            string seed = await Repository.Run("dotnet", harness, "seed", connection, runtime);
            await Assert.That(seed.Trim()).IsEqualTo("seeded=1;partners=0;remaining=1;files=1");

            worker = Repository.Start("dotnet", harness, "worker", connection, runtime);
            stdout = worker.StandardOutput.ReadToEndAsync();
            stderr = worker.StandardError.ReadToEndAsync();
            using var gateTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (!File.Exists(Path.Combine(runtime, "deleted.gate")))
            {
                if (worker.HasExited) throw new InvalidOperationException("Credential worker exited before the interruption gate.");
                await Task.Delay(50, gateTimeout.Token);
            }
            worker.Kill(entireProcessTree: true);
            await worker.WaitForExitAsync(gateTimeout.Token);
            await Assert.That(worker.ExitCode).IsNotEqualTo(0);
            string log = await stdout + await stderr;
            foreach (string secret in new[] { "deployment-bootstrap:019920f23d4070008000000000000005", "019920f23d4070008000000000000005", "todo7-synthetic-file-canary", runtime })
                await Assert.That(log).DoesNotContain(secret);
            string interrupted = await Repository.Run("dotnet", harness, "inspect", connection, runtime);
            await Assert.That(interrupted.Trim()).IsEqualTo("partners=0;remaining=1;files=0");
            string restarted = await Repository.Run("dotnet", harness, "restart", connection, runtime);
            await Assert.That(restarted.Trim()).IsEqualTo("processed=1;partners=0;remaining=0;files=0;audit_partner_null=1;audit_private=1");
            string settled = await Repository.Run("dotnet", harness, "inspect", connection, runtime);
            await Assert.That(settled.Trim()).IsEqualTo("partners=0;remaining=0;files=0");
        }
        finally
        {
            try
            {
                if (worker is not null)
                {
                    if (!worker.HasExited) worker.Kill(entireProcessTree: true);
                    await worker.WaitForExitAsync();
                    if (stdout is not null) await stdout;
                    if (stderr is not null) await stderr;
                    worker.Dispose();
                }
            }
            finally
            {
                try { if (started) await Repository.Run("docker", "rm", "--force", "--volumes", container); }
                finally { Directory.Delete(runtime, recursive: true); }
            }
        }
    }
}

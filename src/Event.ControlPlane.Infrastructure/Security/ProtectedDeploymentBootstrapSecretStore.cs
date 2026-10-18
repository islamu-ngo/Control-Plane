// ABOUTME: Persists the first-owner deployment secret as purpose-isolated Data Protection ciphertext.
// ABOUTME: Initializes the secret once from deployment configuration and preserves runtime rotation across restarts.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Security;
using Microsoft.AspNetCore.DataProtection;

namespace Event.ControlPlane.Infrastructure.Security;

internal sealed class ProtectedDeploymentBootstrapSecretStore : IDeploymentBootstrapSecretStore
{
    private const string FileName = "deployment-bootstrap.credential";
    private const string ReferencePrefix = "deployment-bootstrap:";
    private const int MaximumSecretLength = 512;
    private static readonly UnixFileMode DirectoryMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private static readonly UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly IDataProtector _protector;
    private readonly DirectoryInfo _directory;
    private readonly string? _initialSecret;

    public ProtectedDeploymentBootstrapSecretStore(
        IDataProtectionProvider provider,
        DirectoryInfo directory,
        string? initialSecret)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(directory);
        _protector = provider.CreateProtector("Credentials", "DeploymentBootstrap", "v1");
        _directory = Directory.CreateDirectory(directory.FullName);
        _initialSecret = initialSecret;
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_directory.FullName, DirectoryMode);
        }
    }

    public DeploymentBootstrapCredentialReference ReserveReference() =>
        new($"{ReferencePrefix}{Guid.CreateVersion7():N}");

    public async Task<TResult> UseAsync<TResult>(
        DeploymentBootstrapCredentialReference reference,
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(useSecret);
        await EnsureInitializedAsync(reference, cancellationToken);
        var protectedPayload = await File.ReadAllBytesAsync(PathFor(reference), cancellationToken);
        var plaintextBytes = _protector.Unprotect(protectedPayload);
        var plaintextChars = Encoding.UTF8.GetChars(plaintextBytes);
        try
        {
            return await useSecret(plaintextChars, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedPayload);
            CryptographicOperations.ZeroMemory(plaintextBytes);
            plaintextChars.AsSpan().Clear();
        }
    }

    public async Task StoreAsync(
        DeploymentBootstrapCredentialReference reference,
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken)
    {
        Validate(replacement);
        var protectedPayload = Protect(replacement.Span);
        try
        {
            var path = PathFor(reference);
            await using var stream = new FileStream(
                path,
                System.IO.FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4_096,
                FileOptions.Asynchronous | FileOptions.WriteThrough);
            await stream.WriteAsync(protectedPayload, cancellationToken);
            await stream.FlushAsync(cancellationToken);
            SetFileMode(path);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedPayload);
        }
    }

    public Task RevokeAsync(
        DeploymentBootstrapCredentialReference reference,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        File.Delete(PathFor(reference));
        return Task.CompletedTask;
    }

    public Task<TResult> UseAsync<TResult>(
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken) =>
        UseAsync(
            new DeploymentBootstrapCredentialReference(
                Event.ControlPlane.Domain.Accounts.ControlPlaneInitialization
                    .InitialDeploymentSecretCredentialReference),
            useSecret,
            cancellationToken);

    public async Task RotateAsync(
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken)
    {
        var reference = ReserveReference();
        await StoreAsync(reference, replacement, cancellationToken);
    }

    private async Task EnsureInitializedAsync(
        DeploymentBootstrapCredentialReference reference,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(
                reference.Value,
                Event.ControlPlane.Domain.Accounts.ControlPlaneInitialization
                    .InitialDeploymentSecretCredentialReference,
                StringComparison.Ordinal))
        {
            return;
        }

        var path = PathFor(reference);
        DeleteInitializationTemps();
        if (File.Exists(path))
        {
            return;
        }

        var initialSecret = _initialSecret?.AsMemory() ?? ReadOnlyMemory<char>.Empty;
        Validate(initialSecret);
        var protectedPayload = Protect(initialSecret.Span);
        var temporaryPath = Path.Combine(
            _directory.FullName,
            $".{FileName}.{Guid.CreateVersion7():N}.tmp");
        try
        {
            try
            {
                await using (var stream = new FileStream(
                                 temporaryPath,
                                 System.IO.FileMode.CreateNew,
                                 FileAccess.Write,
                                 FileShare.None,
                                 bufferSize: 4_096,
                                 FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    SetFileMode(temporaryPath);
                    await stream.WriteAsync(protectedPayload, cancellationToken);
                    await stream.FlushAsync(cancellationToken);
                }

                File.Move(temporaryPath, path);
            }
            catch (IOException) when (File.Exists(path))
            {
            }

            DeleteInitializationTemps();
        }
        finally
        {
            File.Delete(temporaryPath);
            CryptographicOperations.ZeroMemory(protectedPayload);
        }
    }

    private void DeleteInitializationTemps()
    {
        foreach (var temporaryPath in Directory.EnumerateFiles(
                     _directory.FullName,
                     $".{FileName}.*.tmp",
                     SearchOption.TopDirectoryOnly))
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (IOException)
            {
                // Another replica may still be closing its losing initialization candidate.
            }
            catch (UnauthorizedAccessException)
            {
                // Another replica may still hold its losing initialization candidate.
            }
        }
    }

    private string PathFor(DeploymentBootstrapCredentialReference reference)
    {
        if (string.Equals(
                reference.Value,
                Event.ControlPlane.Domain.Accounts.ControlPlaneInitialization
                    .InitialDeploymentSecretCredentialReference,
                StringComparison.Ordinal))
        {
            return System.IO.Path.Combine(_directory.FullName, FileName);
        }

        var id = reference.Value[ReferencePrefix.Length..];
        return System.IO.Path.Combine(
            _directory.FullName,
            $"deployment-bootstrap-{id}.credential");
    }

    private byte[] Protect(ReadOnlySpan<char> secret)
    {
        var plaintext = new byte[Encoding.UTF8.GetByteCount(secret)];
        Encoding.UTF8.GetBytes(secret, plaintext);
        try
        {
            return _protector.Protect(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static void Validate(ReadOnlyMemory<char> secret)
    {
        if (secret.IsEmpty || secret.Length > MaximumSecretLength)
        {
            throw new InvalidOperationException(
                "ControlPlaneInitialization:DeploymentSecret must contain 1 to 512 characters until initialization closes.");
        }
    }

    private static void SetFileMode(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, FileMode);
        }
    }
}

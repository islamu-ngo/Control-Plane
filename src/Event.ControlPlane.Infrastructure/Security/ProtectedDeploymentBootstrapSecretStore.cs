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

    public async Task<TResult> UseAsync<TResult>(
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(useSecret);
        await EnsureInitializedAsync(cancellationToken);
        var protectedPayload = await File.ReadAllBytesAsync(Path, cancellationToken);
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

    public async Task RotateAsync(
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken)
    {
        Validate(replacement);
        await EnsureInitializedAsync(cancellationToken);
        var temporaryPath = $"{Path}.{Guid.CreateVersion7():N}.tmp";
        var protectedPayload = Protect(replacement.Span);
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, protectedPayload, cancellationToken);
            SetFileMode(temporaryPath);
            File.Move(temporaryPath, Path, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedPayload);
            File.Delete(temporaryPath);
        }
    }

    private string Path => System.IO.Path.Combine(_directory.FullName, FileName);

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(Path))
        {
            return;
        }

        var initialSecret = _initialSecret?.AsMemory() ?? ReadOnlyMemory<char>.Empty;
        Validate(initialSecret);
        var protectedPayload = Protect(initialSecret.Span);
        try
        {
            try
            {
                await using var stream = new FileStream(
                    Path,
                    System.IO.FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 4_096,
                    FileOptions.Asynchronous | FileOptions.WriteThrough);
                await stream.WriteAsync(protectedPayload, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                SetFileMode(Path);
            }
            catch (IOException) when (File.Exists(Path))
            {
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedPayload);
        }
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

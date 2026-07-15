// ABOUTME: Persists the Svix auth token as purpose-isolated Data Protection ciphertext.
// ABOUTME: Initializes once from deployment configuration and exposes plaintext only to a scoped callback.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Security;
using Microsoft.AspNetCore.DataProtection;

namespace Event.ControlPlane.Infrastructure.Webhooks;

internal sealed class ProtectedSvixAuthTokenStore
{
    private const string FileName = "svix-auth.credential";
    private const int MaximumTokenLength = 4_096;
    private static readonly UnixFileMode DirectoryMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private static readonly UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly IDataProtector _protector;
    private readonly DirectoryInfo _directory;
    private readonly string? _initialToken;
    private readonly SemaphoreSlim _initializationGate = new(1, 1);

    public ProtectedSvixAuthTokenStore(
        IDataProtectionProvider provider,
        DirectoryInfo directory,
        string? initialToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(directory);
        _protector = provider.CreateProtector("Credentials", "SvixAuth", "v1");
        _directory = Directory.CreateDirectory(directory.FullName);
        _initialToken = initialToken;
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_directory.FullName, DirectoryMode);
        }
    }

    public async Task<TResult> UseAsync<TResult>(
        UseCredentialAsync<TResult> useToken,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(useToken);
        await EnsureInitializedAsync(cancellationToken);
        byte[] protectedPayload = await File.ReadAllBytesAsync(Path, cancellationToken);
        byte[] plaintextBytes = _protector.Unprotect(protectedPayload);
        char[] plaintextChars = Encoding.UTF8.GetChars(plaintextBytes);
        try
        {
            return await useToken(plaintextChars, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedPayload);
            CryptographicOperations.ZeroMemory(plaintextBytes);
            plaintextChars.AsSpan().Clear();
        }
    }

    private string Path => System.IO.Path.Combine(_directory.FullName, FileName);

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        await _initializationGate.WaitAsync(cancellationToken);
        try
        {
            ReadOnlyMemory<char> configuredToken = _initialToken?.AsMemory() ?? ReadOnlyMemory<char>.Empty;
            Validate(configuredToken);
            if (File.Exists(Path))
            {
                await ReconcileAsync(configuredToken, cancellationToken);
                return;
            }

            try
            {
                await WriteNewAsync(Path, configuredToken, cancellationToken);
            }
            catch (IOException) when (File.Exists(Path))
            {
                await ReconcileAsync(configuredToken, cancellationToken);
            }
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    private async Task ReconcileAsync(
        ReadOnlyMemory<char> configuredToken,
        CancellationToken cancellationToken)
    {
        byte[] currentProtected = await File.ReadAllBytesAsync(Path, cancellationToken);
        byte[] currentPlaintext = _protector.Unprotect(currentProtected);
        try
        {
            var configuredPlaintext = new byte[Encoding.UTF8.GetByteCount(configuredToken.Span)];
            Encoding.UTF8.GetBytes(configuredToken.Span, configuredPlaintext);
            try
            {
                if (CryptographicOperations.FixedTimeEquals(currentPlaintext, configuredPlaintext))
                {
                    return;
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(configuredPlaintext);
            }

            string temporaryPath = $"{Path}.{Guid.CreateVersion7():N}.tmp";
            try
            {
                await WriteNewAsync(temporaryPath, configuredToken, cancellationToken);
                File.Move(temporaryPath, Path, overwrite: true);
                SetFileMode(Path);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(currentProtected);
            CryptographicOperations.ZeroMemory(currentPlaintext);
        }
    }

    private async Task WriteNewAsync(
        string path,
        ReadOnlyMemory<char> token,
        CancellationToken cancellationToken)
    {
        byte[] protectedPayload = Protect(token.Span);
        try
        {
            await using var stream = new FileStream(
                path,
                System.IO.FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                4_096,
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

    private byte[] Protect(ReadOnlySpan<char> token)
    {
        var plaintext = new byte[Encoding.UTF8.GetByteCount(token)];
        Encoding.UTF8.GetBytes(token, plaintext);
        try
        {
            return _protector.Protect(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static void Validate(ReadOnlyMemory<char> token)
    {
        if (token.Length is < 16 or > MaximumTokenLength)
        {
            throw new InvalidOperationException("Svix:AuthToken must contain 16 to 4096 characters.");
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

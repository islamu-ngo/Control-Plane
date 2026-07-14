// ABOUTME: Stores connector and machine credentials as purpose-isolated Data Protection ciphertext files.
// ABOUTME: Returns opaque references and exposes plaintext only inside callback-scoped memory that is cleared.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Security;
using Microsoft.AspNetCore.DataProtection;

namespace Event.ControlPlane.Infrastructure.Security;

internal sealed class ProtectedCredentialStore :
    IConnectorCredentialStore,
    IMachineCredentialStore,
    IRegistrationBootstrapSecretStore,
    ICallbackSigningSecretStore
{
    private const int MaximumCredentialLength = 16_384;
    private static readonly UnixFileMode DirectoryMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private static readonly UnixFileMode CredentialFileMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly IDataProtector _connectorProtector;
    private readonly IDataProtector _machineProtector;
    private readonly IDataProtector _callbackProtector;
    private readonly IDataProtector _registrationBootstrapProtector;
    private readonly DirectoryInfo _directory;

    public ProtectedCredentialStore(IDataProtectionProvider provider, DirectoryInfo directory)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(directory);

        _connectorProtector = provider.CreateProtector("Credentials", "Connector", "v1");
        _machineProtector = provider.CreateProtector("Credentials", "Machine", "v1");
        _callbackProtector = provider.CreateProtector("Credentials", "CallbackSigning", "v1");
        _registrationBootstrapProtector = provider.CreateProtector(
            "Credentials",
            "RegistrationBootstrap",
            "v1");
        _directory = Directory.CreateDirectory(directory.FullName);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_directory.FullName, DirectoryMode);
        }
    }

    Task<ConnectorCredentialReference> IConnectorCredentialStore.StoreAsync(
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken) =>
        StoreConnectorAsync(credential, cancellationToken);

    Task<TResult> IConnectorCredentialStore.UseAsync<TResult>(
        ConnectorCredentialReference reference,
        UseCredentialAsync<TResult> useCredential,
        CancellationToken cancellationToken) =>
        UseAsync(
            reference.Value,
            "connector",
            _connectorProtector,
            useCredential,
            cancellationToken);

    async Task<ConnectorCredentialReference> IConnectorCredentialStore.RotateAsync(
        ConnectorCredentialReference reference,
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken)
    {
        await RotateAsync(
            reference.Value,
            "connector",
            _connectorProtector,
            replacement,
            cancellationToken);
        return reference;
    }

    Task IConnectorCredentialStore.RevokeAsync(
        ConnectorCredentialReference reference,
        CancellationToken cancellationToken) =>
        RevokeAsync(reference.Value, "connector", cancellationToken);

    Task<MachineCredentialReference> IMachineCredentialStore.StoreAsync(
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken) =>
        StoreMachineAsync(credential, cancellationToken);

    Task<TResult> IMachineCredentialStore.UseAsync<TResult>(
        MachineCredentialReference reference,
        UseCredentialAsync<TResult> useCredential,
        CancellationToken cancellationToken) =>
        UseAsync(
            reference.Value,
            "machine",
            _machineProtector,
            useCredential,
            cancellationToken);

    async Task<MachineCredentialReference> IMachineCredentialStore.RotateAsync(
        MachineCredentialReference reference,
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken)
    {
        await RotateAsync(
            reference.Value,
            "machine",
            _machineProtector,
            replacement,
            cancellationToken);
        return reference;
    }

    Task IMachineCredentialStore.RevokeAsync(
        MachineCredentialReference reference,
        CancellationToken cancellationToken) =>
        RevokeAsync(reference.Value, "machine", cancellationToken);

    async Task<CallbackSigningSecretReference> ICallbackSigningSecretStore.StoreAsync(
        ReadOnlyMemory<char> secret,
        CancellationToken cancellationToken) =>
        new(await StoreAsync("callback", _callbackProtector, secret, cancellationToken));

    Task<TResult> ICallbackSigningSecretStore.UseAsync<TResult>(
        CallbackSigningSecretReference reference,
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken) =>
        UseAsync(
            reference.Value,
            "callback",
            _callbackProtector,
            useSecret,
            cancellationToken);

    Task ICallbackSigningSecretStore.RevokeAsync(
        CallbackSigningSecretReference reference,
        CancellationToken cancellationToken) =>
        RevokeAsync(reference.Value, "callback", cancellationToken);

    async Task<TResult> IRegistrationBootstrapSecretStore.UseOrCreateAsync<TResult>(
        Guid challengeId,
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken)
    {
        var reference = RegistrationBootstrapReference(challengeId);
        var path = PathFor(reference, "registration-bootstrap");
        if (!File.Exists(path))
        {
            var tokenBytes = RandomNumberGenerator.GetBytes(32);
            var token = Convert.ToHexString(tokenBytes).ToLowerInvariant().ToCharArray();
            try
            {
                try
                {
                    await StoreWithReferenceAsync(
                        reference,
                        "registration-bootstrap",
                        _registrationBootstrapProtector,
                        token,
                        cancellationToken);
                }
                catch (IOException) when (File.Exists(path))
                {
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(tokenBytes);
                token.AsSpan().Clear();
            }
        }

        return await UseAsync(
            reference,
            "registration-bootstrap",
            _registrationBootstrapProtector,
            useSecret,
            cancellationToken);
    }

    Task<TResult> IRegistrationBootstrapSecretStore.UseAsync<TResult>(
        Guid challengeId,
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken) =>
        UseAsync(
            RegistrationBootstrapReference(challengeId),
            "registration-bootstrap",
            _registrationBootstrapProtector,
            useSecret,
            cancellationToken);

    Task IRegistrationBootstrapSecretStore.RevokeAsync(
        Guid challengeId,
        CancellationToken cancellationToken) =>
        RevokeAsync(
            RegistrationBootstrapReference(challengeId),
            "registration-bootstrap",
            cancellationToken);

    private async Task<ConnectorCredentialReference> StoreConnectorAsync(
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken) =>
        new(await StoreAsync("connector", _connectorProtector, credential, cancellationToken));

    private async Task<MachineCredentialReference> StoreMachineAsync(
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken) =>
        new(await StoreAsync("machine", _machineProtector, credential, cancellationToken));

    private async Task<string> StoreAsync(
        string kind,
        IDataProtector protector,
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken)
    {
        ValidateCredential(credential);
        var reference = $"{kind}:{Guid.CreateVersion7():N}";
        var protectedPayload = Protect(protector, credential.Span);
        try
        {
            var path = PathFor(reference, kind);
            await using var stream = new FileStream(
                path,
                System.IO.FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4_096,
                FileOptions.Asynchronous | FileOptions.WriteThrough);
            await stream.WriteAsync(protectedPayload, cancellationToken);
            await stream.FlushAsync(cancellationToken);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, CredentialFileMode);
            }

            return reference;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedPayload);
        }
    }

    private async Task StoreWithReferenceAsync(
        string reference,
        string kind,
        IDataProtector protector,
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken)
    {
        ValidateCredential(credential);
        var protectedPayload = Protect(protector, credential.Span);
        try
        {
            var path = PathFor(reference, kind);
            await using var stream = new FileStream(
                path,
                System.IO.FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4_096,
                FileOptions.Asynchronous | FileOptions.WriteThrough);
            await stream.WriteAsync(protectedPayload, cancellationToken);
            await stream.FlushAsync(cancellationToken);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, CredentialFileMode);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedPayload);
        }
    }

    private static string RegistrationBootstrapReference(Guid challengeId)
    {
        if (challengeId.Version != 7)
        {
            throw new ArgumentException("A UUIDv7 registration challenge identifier is required.", nameof(challengeId));
        }

        return $"registration-bootstrap:{challengeId:N}";
    }

    private async Task<TResult> UseAsync<TResult>(
        string reference,
        string kind,
        IDataProtector protector,
        UseCredentialAsync<TResult> useCredential,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(useCredential);
        var path = PathFor(reference, kind);
        if (!File.Exists(path))
        {
            throw new KeyNotFoundException("The credential reference is unavailable.");
        }

        var protectedPayload = await File.ReadAllBytesAsync(path, cancellationToken);
        var plaintextBytes = protector.Unprotect(protectedPayload);
        var plaintextChars = Encoding.UTF8.GetChars(plaintextBytes);
        try
        {
            return await useCredential(plaintextChars, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedPayload);
            CryptographicOperations.ZeroMemory(plaintextBytes);
            plaintextChars.AsSpan().Clear();
        }
    }

    private async Task RotateAsync(
        string reference,
        string kind,
        IDataProtector protector,
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken)
    {
        ValidateCredential(replacement);
        var path = PathFor(reference, kind);
        if (!File.Exists(path))
        {
            throw new KeyNotFoundException("The credential reference is unavailable.");
        }

        var temporaryPath = $"{path}.{Guid.CreateVersion7():N}.tmp";
        var protectedPayload = Protect(protector, replacement.Span);
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, protectedPayload, cancellationToken);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temporaryPath, CredentialFileMode);
            }

            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedPayload);
            File.Delete(temporaryPath);
        }
    }

    private Task RevokeAsync(string reference, string kind, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        File.Delete(PathFor(reference, kind));
        return Task.CompletedTask;
    }

    private static byte[] Protect(IDataProtector protector, ReadOnlySpan<char> credential)
    {
        var plaintext = new byte[Encoding.UTF8.GetByteCount(credential)];
        Encoding.UTF8.GetBytes(credential, plaintext);
        try
        {
            return protector.Protect(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private string PathFor(string reference, string expectedKind)
    {
        var prefix = $"{expectedKind}:";
        if (!reference.StartsWith(prefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(reference.AsSpan(prefix.Length), "N", out var id)
            || id.Version != 7)
        {
            throw new ArgumentException("The credential reference is invalid.", nameof(reference));
        }

        return Path.Combine(_directory.FullName, $"{expectedKind}-{id:N}.credential");
    }

    private static void ValidateCredential(ReadOnlyMemory<char> credential)
    {
        if (credential.IsEmpty || credential.Length > MaximumCredentialLength)
        {
            throw new ArgumentException("A bounded credential is required.", nameof(credential));
        }
    }
}

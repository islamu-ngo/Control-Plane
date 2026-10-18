// ABOUTME: Persists cookie authentication tickets as purpose-isolated Data Protection ciphertext.
// ABOUTME: Keeps only an opaque session key in the browser and fails closed on expired or corrupt state.

using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using System.Security.Claims;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;

namespace Event.ControlPlane.Blazor.Authentication;

internal sealed class ProtectedTicketStore : ITicketStore
{
    private const int MaximumTicketBytes = 1_048_576;
    private const int MaximumProtectedTicketBytes = MaximumTicketBytes + 4_096;
    private const string KeyPrefix = "session:";
    private const string SessionKeyProperty = ".control-plane.session-key";
    private const string SessionVersionProperty = ".control-plane.session-version";
    private const string BootstrapProofProperty = ".control-plane.bootstrap-proof";
    private const string BootstrapSubjectProperty = ".control-plane.bootstrap-subject";
    private const string BootstrapExpiresProperty = ".control-plane.bootstrap-expires";
    private const string ReadinessLockFile = ".readiness.lock";
    private const string ReadinessTicketFile = ".readiness.ticket";
    private const string ReadinessTemporaryFile = ".readiness.tmp";
    private static readonly TimeSpan DefaultLockTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LockRetryDelay = TimeSpan.FromMilliseconds(50);
    private static readonly UnixFileMode DirectoryMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private static readonly UnixFileMode FileMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly IDataProtector _protector;
    private readonly DirectoryInfo _directory;
    private readonly ILogger<ProtectedTicketStore> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly Action<string> _deleteTicket;
    private readonly ConcurrentDictionary<string, byte> _locallyRevoked = new(StringComparer.Ordinal);

    public ProtectedTicketStore(
        IDataProtectionProvider provider,
        DirectoryInfo directory,
        ILogger<ProtectedTicketStore> logger,
        TimeProvider? timeProvider = null,
        Action<string>? deleteTicket = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(logger);

        _protector = provider.CreateProtector("BffSession", "AuthenticationTicket", "v1");
        _directory = Directory.CreateDirectory(directory.FullName);
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _deleteTicket = deleteTicket ?? File.Delete;
        SetDirectoryMode(_directory.FullName);
    }

    public Task<string> StoreAsync(AuthenticationTicket ticket) =>
        StoreAsync(ticket, CancellationToken.None);

    public async Task<string> StoreAsync(
        AuthenticationTicket ticket,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        var key = $"{KeyPrefix}{Guid.CreateVersion7():N}";
        await using var lease = await TryAcquireLeaseAsync(
            key,
            DefaultLockTimeout,
            cancellationToken);
        if (lease is null)
        {
            throw new TimeoutException("The authentication session is busy.");
        }

        AttachSessionMetadata(ticket, key, replaceVersion: true);
        try
        {
            if (!await WriteTicketAsync(key, ticket, cancellationToken, lease))
            {
                throw new InvalidOperationException("The authentication session lock was released.");
            }

            return key;
        }
        catch
        {
            DeleteTicketUnderLock(key, lease);
            throw;
        }
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) =>
        RenewAsync(key, ticket, CancellationToken.None);

    public async Task RenewAsync(
        string key,
        AuthenticationTicket ticket,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        await using var lease = await TryAcquireLeaseAsync(
            key,
            DefaultLockTimeout,
            cancellationToken);
        if (lease is null)
        {
            throw new TimeoutException("The authentication session is busy.");
        }

        var expectedVersion = TryGetSessionVersion(ticket, out var carriedVersion)
            ? carriedVersion
            : string.Empty;
        if (!await TryReplaceAsync(key, expectedVersion, ticket, lease, cancellationToken))
        {
            throw new InvalidOperationException("The authentication session changed concurrently.");
        }
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key) =>
        RetrieveAsync(key, CancellationToken.None);

    public async Task<AuthenticationTicket?> RetrieveAsync(
        string key,
        CancellationToken cancellationToken)
    {
        await using var lease = await TryAcquireLeaseAsync(
            key,
            DefaultLockTimeout,
            cancellationToken);
        if (lease is null)
        {
            _logger.LogWarning("Authentication session retrieval was temporarily unavailable.");
            return null;
        }

        return await RetrieveUnderLockAsync(key, lease, cancellationToken);
    }

    private async Task<AuthenticationTicket?> RetrieveUnderLockAsync(
        string key,
        SessionLease lease,
        CancellationToken cancellationToken)
    {
        EnsureLeaseMatches(key, lease);
        if (_locallyRevoked.ContainsKey(key) || File.Exists(RevocationPathFor(key)))
        {
            return null;
        }

        var path = PathFor(key);
        byte[]? protectedPayload = null;
        byte[]? serializedTicket = null;
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            if (new FileInfo(path).Length > MaximumProtectedTicketBytes)
            {
                DeleteTicketUnderLock(key, lease);
                return null;
            }

            protectedPayload = await File.ReadAllBytesAsync(path, cancellationToken);
            serializedTicket = _protector.Unprotect(protectedPayload);
            var ticket = TicketSerializer.Default.Deserialize(serializedTicket);
            if (ticket is null
                || ticket.Properties.ExpiresUtc is not { } expiresAt
                || expiresAt <= DateTimeOffset.UtcNow)
            {
                DeleteTicketUnderLock(key, lease);
                return null;
            }

            AttachSessionMetadata(ticket, key, replaceVersion: false);
            return ticket;
        }
        catch (Exception exception) when (
                exception is CryptographicException
                or FormatException
                or InvalidOperationException)
        {
            _logger.LogWarning(
                "Authentication session retrieval failed with {FailureType}",
                exception.GetType().Name);
            DeleteTicketUnderLock(key, lease);
            return null;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Authentication session retrieval was temporarily unavailable.");
            return null;
        }
        finally
        {
            if (protectedPayload is not null)
            {
                CryptographicOperations.ZeroMemory(protectedPayload);
            }

            if (serializedTicket is not null)
            {
                CryptographicOperations.ZeroMemory(serializedTicket);
            }
        }
    }

    public Task RemoveAsync(string key) => RemoveAsync(key, CancellationToken.None);

    public async Task RemoveAsync(string key, CancellationToken cancellationToken)
    {
        await RemoveSessionAsync(key, cancellationToken);
    }

    internal static bool TryGetSessionKey(AuthenticationTicket ticket, out string key)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        key = string.Empty;
        return ticket.Properties.Items.TryGetValue(SessionKeyProperty, out var value)
            && !string.IsNullOrWhiteSpace(value)
            && IsValidSessionKey(value, out key);
    }

    internal static bool TryGetSessionVersion(AuthenticationTicket ticket, out string version)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        version = string.Empty;
        if (!ticket.Properties.Items.TryGetValue(SessionVersionProperty, out var value)
            || !Guid.TryParseExact(value, "N", out var id)
            || id.Version != 7)
        {
            return false;
        }

        version = value;
        return true;
    }

    internal async Task<bool> StoreBootstrapProofAsync(
        string key,
        string subject,
        string proof,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        if (!IsValidSubject(subject)
            || !IsValidProof(proof)
            || expiresAt <= now
            || expiresAt > now.AddMinutes(10))
        {
            return false;
        }

        await using var lease = await TryAcquireLeaseAsync(
            key,
            DefaultLockTimeout,
            cancellationToken);
        if (lease is null)
        {
            return false;
        }

        var ticket = await RetrieveForUpdateAsync(key, lease, cancellationToken);
        if (ticket is null
            || !TryGetSessionVersion(ticket, out var expectedVersion)
            || !string.Equals(GetSubject(ticket.Principal), subject, StringComparison.Ordinal))
        {
            return false;
        }

        ticket.Properties.Items[BootstrapProofProperty] = proof;
        ticket.Properties.Items[BootstrapSubjectProperty] = subject;
        ticket.Properties.Items[BootstrapExpiresProperty] = expiresAt.ToString("O", CultureInfo.InvariantCulture);
        return await TryReplaceAsync(
            key,
            expectedVersion,
            ticket,
            lease,
            cancellationToken);
    }

    internal async Task<string?> GetBootstrapProofAsync(
        string key,
        string subject,
        CancellationToken cancellationToken)
    {
        if (!IsValidSubject(subject))
        {
            return null;
        }

        await using var lease = await TryAcquireLeaseAsync(
            key,
            DefaultLockTimeout,
            cancellationToken);
        if (lease is null)
        {
            return null;
        }

        var ticket = await RetrieveForUpdateAsync(key, lease, cancellationToken);
        if (ticket is null
            || !string.Equals(GetSubject(ticket.Principal), subject, StringComparison.Ordinal)
            || !ticket.Properties.Items.TryGetValue(BootstrapSubjectProperty, out var storedSubject)
            || !string.Equals(storedSubject, subject, StringComparison.Ordinal))
        {
            return null;
        }

        if (ticket.Properties.Items.TryGetValue(BootstrapProofProperty, out var proof)
            && IsValidProof(proof)
            && ticket.Properties.Items.TryGetValue(BootstrapExpiresProperty, out var expiresValue)
            && DateTimeOffset.TryParseExact(
                expiresValue,
                "O",
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var expiresAt)
            && expiresAt > _timeProvider.GetUtcNow())
        {
            return proof;
        }

        await ClearBootstrapProofUnderLeaseAsync(key, ticket, lease, cancellationToken);
        return null;
    }

    internal async Task ClearBootstrapProofAsync(
        string key,
        CancellationToken cancellationToken)
    {
        await using var lease = await TryAcquireLeaseAsync(
            key,
            DefaultLockTimeout,
            cancellationToken);
        if (lease is null)
        {
            return;
        }

        var ticket = await RetrieveForUpdateAsync(key, lease, cancellationToken);
        if (ticket is not null)
        {
            await ClearBootstrapProofUnderLeaseAsync(key, ticket, lease, cancellationToken);
        }
    }

    internal async Task<bool> CheckReadinessAsync(CancellationToken cancellationToken)
    {
        string lockPath = Path.Combine(_directory.FullName, ReadinessLockFile);
        await using FileStream? readinessLock = await TryAcquireReadinessLockAsync(
            lockPath,
            cancellationToken);
        if (readinessLock is null)
        {
            return false;
        }

        string ticketPath = Path.Combine(_directory.FullName, ReadinessTicketFile);
        string temporaryPath = Path.Combine(_directory.FullName, ReadinessTemporaryFile);
        var now = _timeProvider.GetUtcNow();
        var ticket = new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity("health")),
            new AuthenticationProperties
            {
                IssuedUtc = now,
                ExpiresUtc = now.AddMinutes(1)
            },
            CookieAuthenticationDefaults.AuthenticationScheme);
        byte[]? protectedPayload = null;
        byte[]? storedPayload = null;
        byte[]? serializedTicket = null;
        try
        {
            protectedPayload = Protect(ticket);
            await File.WriteAllBytesAsync(temporaryPath, protectedPayload, cancellationToken);
            SetFileMode(temporaryPath);
            File.Move(temporaryPath, ticketPath, overwrite: true);
            SetFileMode(ticketPath);

            if (new FileInfo(ticketPath).Length > MaximumProtectedTicketBytes)
            {
                return false;
            }

            storedPayload = await File.ReadAllBytesAsync(ticketPath, cancellationToken);
            serializedTicket = _protector.Unprotect(storedPayload);
            AuthenticationTicket? stored = TicketSerializer.Default.Deserialize(serializedTicket);
            File.Delete(ticketPath);
            return stored is not null
                && string.Equals(
                    stored.AuthenticationScheme,
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    StringComparison.Ordinal)
                && !File.Exists(ticketPath)
                && !File.Exists(temporaryPath);
        }
        finally
        {
            TryDelete(temporaryPath);
            TryDelete(ticketPath);
            if (protectedPayload is not null)
            {
                CryptographicOperations.ZeroMemory(protectedPayload);
            }

            if (storedPayload is not null)
            {
                CryptographicOperations.ZeroMemory(storedPayload);
            }

            if (serializedTicket is not null)
            {
                CryptographicOperations.ZeroMemory(serializedTicket);
            }
        }
    }

    private static async Task<FileStream?> TryAcquireReadinessLockAsync(
        string lockPath,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            FileStream? stream = null;
            try
            {
                stream = new FileStream(
                    lockPath,
                    System.IO.FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 1,
                    FileOptions.Asynchronous | FileOptions.WriteThrough);
                SetFileMode(lockPath);
                return stream;
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException)
            {
                await DisposeStreamAsync(stream);
                await Task.Delay(LockRetryDelay, cancellationToken);
            }
            catch
            {
                await DisposeStreamAsync(stream);
                throw;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return null;
    }

    internal async Task<SessionLease?> TryAcquireLeaseAsync(
        string key,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        _ = PathFor(key);
        if (timeout <= TimeSpan.Zero || timeout > DefaultLockTimeout)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        var lockPath = LockPathFor(key);
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ownerToken = Guid.CreateVersion7().ToString("N");
            FileStream? stream = null;
            var ownerBytes = Encoding.ASCII.GetBytes(ownerToken);
            try
            {
                stream = new FileStream(
                    lockPath,
                    System.IO.FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 64,
                    FileOptions.Asynchronous | FileOptions.WriteThrough);
                stream.SetLength(0);
                await stream.WriteAsync(ownerBytes, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                SetFileMode(lockPath);
                return new SessionLease(key, ownerToken, stream);
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException)
            {
                await DisposeStreamAsync(stream);
            }
            catch
            {
                await DisposeStreamAsync(stream);
                throw;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(ownerBytes);
            }

            await Task.Delay(LockRetryDelay, cancellationToken);
        }

        return null;
    }

    internal async Task<AuthenticationTicket?> RetrieveForUpdateAsync(
        string key,
        SessionLease lease,
        CancellationToken cancellationToken)
    {
        EnsureLeaseMatches(key, lease);
        if (!lease.IsHeld)
        {
            return null;
        }

        return await RetrieveUnderLockAsync(key, lease, cancellationToken);
    }

    internal async Task<bool> TryReplaceAsync(
        string key,
        string expectedVersion,
        AuthenticationTicket replacement,
        SessionLease lease,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        EnsureLeaseMatches(key, lease);
        if (!lease.IsHeld)
        {
            return false;
        }

        var current = await RetrieveUnderLockAsync(key, lease, cancellationToken);
        if (current is null
            || !TryGetSessionVersion(current, out var currentVersion)
            || !TryGetSessionVersion(replacement, out var replacementVersion)
            || !TryGetSessionKey(replacement, out var replacementKey)
            || !string.Equals(replacementKey, key, StringComparison.Ordinal)
            || !string.Equals(replacementVersion, expectedVersion, StringComparison.Ordinal)
            || !string.Equals(currentVersion, expectedVersion, StringComparison.Ordinal)
            || !lease.IsHeld)
        {
            return false;
        }

        AttachSessionMetadata(replacement, key, replaceVersion: true);
        try
        {
            if (await WriteTicketAsync(key, replacement, cancellationToken, lease))
            {
                return true;
            }
        }
        catch
        {
            replacement.Properties.Items[SessionVersionProperty] = expectedVersion;
            throw;
        }

        replacement.Properties.Items[SessionVersionProperty] = expectedVersion;
        return false;
    }

    internal async Task RemoveSessionAsync(string key, CancellationToken cancellationToken)
    {
        await using var lease = await TryAcquireLeaseAsync(
            key,
            DefaultLockTimeout,
            cancellationToken);
        if (lease is null)
        {
            throw new TimeoutException("The authentication session is busy.");
        }

        DeleteTicketUnderLock(key, lease);
    }

    internal Task DeleteSessionAsync(
        string key,
        SessionLease lease,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DeleteTicketUnderLock(key, lease);
        return Task.CompletedTask;
    }

    private byte[] Protect(AuthenticationTicket ticket)
    {
        var serializedTicket = TicketSerializer.Default.Serialize(ticket);
        if (serializedTicket.Length > MaximumTicketBytes)
        {
            CryptographicOperations.ZeroMemory(serializedTicket);
            throw new InvalidOperationException("The authentication session exceeds its size limit.");
        }

        try
        {
            return _protector.Protect(serializedTicket);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(serializedTicket);
        }
    }

    private async Task<bool> WriteTicketAsync(
        string key,
        AuthenticationTicket ticket,
        CancellationToken cancellationToken,
        SessionLease lease)
    {
        var path = PathFor(key);
        var temporaryPath = $"{path}.{Guid.CreateVersion7():N}.tmp";
        var protectedPayload = Protect(ticket);
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, protectedPayload, cancellationToken);
            SetFileMode(temporaryPath);
            if (!lease.IsHeld)
            {
                return false;
            }

            File.Move(temporaryPath, path, overwrite: true);
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedPayload);
            TryDelete(temporaryPath);
        }
    }

    private string PathFor(string key)
    {
        if (!IsValidSessionKey(key, out var validatedKey))
        {
            throw new ArgumentException("The authentication session key is invalid.", nameof(key));
        }

        var id = Guid.ParseExact(validatedKey.AsSpan(KeyPrefix.Length), "N");
        return Path.Combine(_directory.FullName, $"session-{id:N}.ticket");
    }

    private string LockPathFor(string key) => $"{PathFor(key)}.refresh.lock";

    private string RevocationPathFor(string key) => $"{PathFor(key)}.revoked";

    internal static bool IsValidSessionKey(string? value, out string key)
    {
        key = value ?? string.Empty;
        return value is not null
            && value.StartsWith(KeyPrefix, StringComparison.Ordinal)
            && Guid.TryParseExact(value.AsSpan(KeyPrefix.Length), "N", out var id)
            && id.Version == 7;
    }

    private async Task ClearBootstrapProofUnderLeaseAsync(
        string key,
        AuthenticationTicket ticket,
        SessionLease lease,
        CancellationToken cancellationToken)
    {
        if (!TryGetSessionVersion(ticket, out var expectedVersion))
        {
            return;
        }

        ticket.Properties.Items.Remove(BootstrapProofProperty);
        ticket.Properties.Items.Remove(BootstrapSubjectProperty);
        ticket.Properties.Items.Remove(BootstrapExpiresProperty);
        if (!await TryReplaceAsync(key, expectedVersion, ticket, lease, cancellationToken))
        {
            await DeleteSessionAsync(key, lease, cancellationToken);
        }
    }

    private static string? GetSubject(ClaimsPrincipal principal) =>
        principal.FindFirstValue("sub")
        ?? principal.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? principal.FindFirstValue("sid");

    private static bool IsValidSubject(string? subject) =>
        !string.IsNullOrWhiteSpace(subject) && subject.Length <= 200;

    private static bool IsValidProof(string? proof) =>
        proof is { Length: 64 }
        && proof.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static void AttachSessionMetadata(
        AuthenticationTicket ticket,
        string key,
        bool replaceVersion)
    {
        ticket.Properties.Items[SessionKeyProperty] = key;
        if (replaceVersion)
        {
            ticket.Properties.Items[SessionVersionProperty] = Guid.CreateVersion7().ToString("N");
        }
    }

    private static void EnsureLeaseMatches(string key, SessionLease lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        if (!string.Equals(key, lease.Key, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The authentication session lease does not match.");
        }
    }

    private void DeleteTicketUnderLock(string key, SessionLease lease)
    {
        EnsureLeaseMatches(key, lease);
        if (!lease.IsHeld)
        {
            throw new InvalidOperationException("The authentication session lock was released.");
        }

        _locallyRevoked[key] = 0;
        var revocationPath = RevocationPathFor(key);
        try
        {
            File.WriteAllBytes(revocationPath, []);
            SetFileMode(revocationPath);
            _deleteTicket(PathFor(key));
            TryDelete(revocationPath);
            _locallyRevoked.TryRemove(key, out _);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(
                "Authentication session physical deletion failed with {FailureType}; the session remains revoked.",
                exception.GetType().Name);
            throw;
        }
    }

    private static async ValueTask DisposeStreamAsync(FileStream? stream)
    {
        if (stream is not null)
        {
            await stream.DisposeAsync();
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void SetDirectoryMode(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, DirectoryMode);
        }
    }

    private static void SetFileMode(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, FileMode);
        }
    }

    internal sealed class SessionLease : IAsyncDisposable
    {
        private FileStream? _stream;

        internal SessionLease(
            string key,
            string ownerToken,
            FileStream stream)
        {
            Key = key;
            OwnerToken = ownerToken;
            _stream = stream;
        }

        internal string Key { get; }
        internal string OwnerToken { get; }
        internal bool IsHeld => Volatile.Read(ref _stream) is not null;

        public async ValueTask DisposeAsync()
        {
            var stream = Interlocked.Exchange(ref _stream, null);
            if (stream is not null)
            {
                await stream.DisposeAsync();
            }
        }
    }
}

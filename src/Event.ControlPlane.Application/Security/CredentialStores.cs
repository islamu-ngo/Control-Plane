// ABOUTME: Defines opaque connector and machine credential references with callback-only secret access.
// ABOUTME: Prevents recoverable plaintext credentials from crossing ordinary Application read boundaries.

namespace Event.ControlPlane.Application.Security;

public readonly record struct ConnectorCredentialReference
{
    public ConnectorCredentialReference(string value)
    {
        Value = RequireReference(value, nameof(value));
    }

    public string Value { get; }

    private static string RequireReference(string value, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > 500)
        {
            throw new ArgumentException("A bounded opaque credential reference is required.", parameterName);
        }

        return normalized;
    }
}

public readonly record struct MachineCredentialReference
{
    public MachineCredentialReference(string value)
    {
        Value = RequireReference(value, nameof(value));
    }

    public string Value { get; }

    private static string RequireReference(string value, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > 500)
        {
            throw new ArgumentException("A bounded opaque credential reference is required.", parameterName);
        }

        return normalized;
    }
}

public readonly record struct CallbackSigningSecretReference
{
    public CallbackSigningSecretReference(string value)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > 500)
        {
            throw new ArgumentException("A bounded opaque callback signing-secret reference is required.", nameof(value));
        }

        Value = normalized;
    }

    public string Value { get; }
}

public delegate Task<TResult> UseCredentialAsync<TResult>(
    ReadOnlyMemory<char> credential,
    CancellationToken cancellationToken);

public interface IConnectorCredentialStore
{
    Task<ConnectorCredentialReference> StoreAsync(
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken);

    Task<TResult> UseAsync<TResult>(
        ConnectorCredentialReference reference,
        UseCredentialAsync<TResult> useCredential,
        CancellationToken cancellationToken);

    Task<ConnectorCredentialReference> RotateAsync(
        ConnectorCredentialReference reference,
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken);

    Task RevokeAsync(ConnectorCredentialReference reference, CancellationToken cancellationToken);
}

public interface IMachineCredentialStore
{
    Task<MachineCredentialReference> StoreAsync(
        ReadOnlyMemory<char> credential,
        CancellationToken cancellationToken);

    Task<TResult> UseAsync<TResult>(
        MachineCredentialReference reference,
        UseCredentialAsync<TResult> useCredential,
        CancellationToken cancellationToken);

    Task<MachineCredentialReference> RotateAsync(
        MachineCredentialReference reference,
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken);

    Task RevokeAsync(MachineCredentialReference reference, CancellationToken cancellationToken);
}

public interface IRegistrationBootstrapSecretStore
{
    Task<TResult> UseOrCreateAsync<TResult>(
        Guid challengeId,
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken);

    Task<TResult> UseAsync<TResult>(
        Guid challengeId,
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken);

    Task RevokeAsync(Guid challengeId, CancellationToken cancellationToken);
}

public interface ICallbackSigningSecretStore
{
    Task<CallbackSigningSecretReference> StoreAsync(
        ReadOnlyMemory<char> secret,
        CancellationToken cancellationToken);

    Task<TResult> UseAsync<TResult>(
        CallbackSigningSecretReference reference,
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken);

    Task RevokeAsync(
        CallbackSigningSecretReference reference,
        CancellationToken cancellationToken);
}

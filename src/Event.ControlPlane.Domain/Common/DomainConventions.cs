// ABOUTME: Centralizes UUIDv7, UTC, text, and bounded metadata invariants for the Domain layer.
// ABOUTME: Keeps aggregate constructors explicit without introducing framework or validation dependencies.

using System.Collections.ObjectModel;

namespace Event.ControlPlane.Domain.Common;

public static class DomainIdentity
{
    public static Guid New() => Guid.CreateVersion7();

    public static Guid RequireVersion7(Guid value, string parameterName)
    {
        if (value == Guid.Empty || value.Version != 7)
        {
            throw new ArgumentException("Aggregate identifiers must be UUIDv7 values.", parameterName);
        }

        return value;
    }
}

public static class UtcTime
{
    public static DateTimeOffset Require(DateTimeOffset value, string parameterName)
    {
        if (value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Domain timestamps must use the UTC offset.", parameterName);
        }

        return value;
    }

    public static void RequireNotBefore(
        DateTimeOffset value,
        DateTimeOffset minimum,
        string parameterName)
    {
        Require(value, parameterName);
        if (value < minimum)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Timestamp cannot move backwards.");
        }
    }
}

internal static class DomainGuard
{
    public static string Required(string? value, int maximumLength, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized))
        {
            throw new ArgumentException("A value is required.", parameterName);
        }

        if (normalized.Length > maximumLength)
        {
            throw new ArgumentException($"Value cannot exceed {maximumLength} characters.", parameterName);
        }

        return normalized;
    }

    public static string? Optional(string? value, int maximumLength, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized))
        {
            return null;
        }

        if (normalized.Length > maximumLength)
        {
            throw new ArgumentException($"Value cannot exceed {maximumLength} characters.", parameterName);
        }

        return normalized;
    }

    public static string Sha256(string value, string parameterName)
    {
        var normalized = Required(value, 64, parameterName);
        if (normalized.Length != 64
            || normalized.Any(character =>
                !(char.IsAsciiDigit(character) || character is >= 'a' and <= 'f')))
        {
            throw new ArgumentException("A lowercase SHA-256 hash is required.", parameterName);
        }

        return normalized;
    }

    public static Uri AbsoluteHttpUri(Uri value, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(value, parameterName);
        if (!value.IsAbsoluteUri || (value.Scheme != Uri.UriSchemeHttps && value.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("An absolute HTTP or HTTPS URI is required.", parameterName);
        }

        return value;
    }

    public static ReadOnlyDictionary<string, string> Metadata(
        IReadOnlyDictionary<string, string>? values,
        string parameterName,
        int maximumEntries = 32,
        int maximumKeyLength = 100,
        int maximumValueLength = 500)
    {
        if (values is null || values.Count == 0)
        {
            return new ReadOnlyDictionary<string, string>(new Dictionary<string, string>());
        }

        if (values.Count > maximumEntries)
        {
            throw new ArgumentException($"Metadata cannot exceed {maximumEntries} entries.", parameterName);
        }

        var copy = new Dictionary<string, string>(values.Count, StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            var normalizedKey = Required(key, maximumKeyLength, parameterName);
            var normalizedValue = Required(value, maximumValueLength, parameterName);
            if (!copy.TryAdd(normalizedKey, normalizedValue))
            {
                throw new ArgumentException("Metadata keys must be unique.", parameterName);
            }
        }

        return new ReadOnlyDictionary<string, string>(copy);
    }

    public static ReadOnlyCollection<string> Scopes(
        IEnumerable<string> values,
        string parameterName,
        int maximumEntries = 32)
    {
        ArgumentNullException.ThrowIfNull(values, parameterName);
        var normalized = values
            .Select(value => Required(value, 100, parameterName))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        if (normalized.Length == 0 || normalized.Length > maximumEntries)
        {
            throw new ArgumentException($"Between 1 and {maximumEntries} scopes are required.", parameterName);
        }

        return Array.AsReadOnly(normalized);
    }

    public static ReadOnlyCollection<string> BoundedStringSet(
        IEnumerable<string> values,
        string parameterName,
        int maximumEntries = 32)
    {
        ArgumentNullException.ThrowIfNull(values, parameterName);
        var normalized = values
            .Select(value => Required(value, 100, parameterName))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        if (normalized.Length > maximumEntries)
        {
            throw new ArgumentException($"Collection cannot exceed {maximumEntries} entries.", parameterName);
        }

        return Array.AsReadOnly(normalized);
    }
}

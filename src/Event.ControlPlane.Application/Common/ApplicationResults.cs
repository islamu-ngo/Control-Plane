// ABOUTME: Defines stable application-layer errors and immutable command outcomes without HTTP concerns.
// ABOUTME: Keeps caller-facing failure messages redacted while preserving typed error categories and codes.

namespace Event.ControlPlane.Application.Common;

public interface IApplicationResult
{
    bool IsSuccess { get; }
    ApplicationError? Error { get; }
}

public enum ApplicationErrorCategory
{
    Validation,
    Authentication,
    Authorization,
    NotFound,
    Conflict,
    Dependency,
    Unexpected
}

public sealed record ApplicationError
{
    public ApplicationError(string code, ApplicationErrorCategory category, string redactedMessage)
    {
        Code = Require(code, 100, nameof(code));
        if (Code.Any(character =>
                !(char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.')))
        {
            throw new ArgumentException("Error codes may contain only ASCII letters, digits, dots, hyphens, and underscores.", nameof(code));
        }

        Category = category;
        RedactedMessage = Require(redactedMessage, 500, nameof(redactedMessage));
    }

    public string Code { get; }
    public ApplicationErrorCategory Category { get; }
    public string RedactedMessage { get; }

    private static string Require(string value, int maximumLength, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > maximumLength)
        {
            throw new ArgumentException(
                $"A non-empty value no longer than {maximumLength} characters is required.",
                parameterName);
        }

        return normalized;
    }
}

public sealed record CommandResult<T> : IApplicationResult
{
    private CommandResult(T? value, ApplicationError? error)
    {
        Value = value;
        Error = error;
    }

    public bool IsSuccess => Error is null;
    public T? Value { get; }
    public ApplicationError? Error { get; }

    public static CommandResult<T> Succeeded(T value) =>
        new(value ?? throw new ArgumentNullException(nameof(value)), null);

    public static CommandResult<T> Failed(ApplicationError error) =>
        new(default, error ?? throw new ArgumentNullException(nameof(error)));
}

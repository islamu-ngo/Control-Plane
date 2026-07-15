// ABOUTME: Defines a validated, redacted error returned by Application operations.
// ABOUTME: Preserves typed error categories and stable caller-facing codes.

namespace Event.ControlPlane.Application.Common;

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

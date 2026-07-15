// ABOUTME: Defines an immutable command outcome carrying either a value or an Application error.
// ABOUTME: Keeps command result construction explicit and transport-independent.

namespace Event.ControlPlane.Application.Common;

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

// ABOUTME: Centralizes the existing managed-instance failure-result construction used by handlers.
// ABOUTME: Preserves error codes, categories, messages, and CommandResult mapping without transport logic.

using Event.ControlPlane.Application.Common;

namespace Event.ControlPlane.Application.Features.ManagedInstances;

internal static class ManagedEventInstanceFeatureResults
{
    public static CommandResult<T> Failed<T>(ApplicationError error) =>
        CommandResult<T>.Failed(error);

    public static CommandResult<T> Failed<T>(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        Failed<T>(new ApplicationError(code, category, message));
}

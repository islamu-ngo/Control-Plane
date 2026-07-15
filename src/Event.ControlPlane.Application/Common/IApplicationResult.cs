// ABOUTME: Defines the common success and error contract for Application outcomes.
// ABOUTME: Keeps result semantics independent of HTTP transport concerns.

namespace Event.ControlPlane.Application.Common;

public interface IApplicationResult
{
    bool IsSuccess { get; }
    ApplicationError? Error { get; }
}

// ABOUTME: Defines stable categories for errors produced by the Application layer.
// ABOUTME: Keeps failure classification typed without introducing HTTP status semantics.

namespace Event.ControlPlane.Application.Common;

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

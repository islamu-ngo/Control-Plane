// ABOUTME: Centralizes UTC timestamp validation and monotonic-change checks for domain state.
// ABOUTME: Prevents aggregate timestamps from accepting offsets or moving backwards.

namespace Event.ControlPlane.Domain.Common;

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

namespace ToolTrace.Domain.Common;

/// <summary>
/// The current time, as a dependency. Domain code asks an <see cref="IClock"/> instead of calling
/// <c>DateTime.UtcNow</c>, so tests can pin time and time-dependent behaviour stays deterministic.
/// </summary>
public interface IClock
{
    /// <summary>The current instant in UTC (<see cref="DateTimeKind.Utc"/>).</summary>
    DateTime UtcNow { get; }
}

public static class ClockExtensions
{
    /// <summary>The current calendar day in UTC, the day due dates are compared with (FR-5.4).</summary>
    public static DateOnly Today(this IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return DateOnly.FromDateTime(clock.UtcNow);
    }
}

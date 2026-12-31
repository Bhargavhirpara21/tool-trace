namespace ToolTrace.Domain.Common;

/// <summary>
/// The current time, as a dependency. Domain code asks an <see cref="IClock"/> instead of calling
/// <c>DateTime.UtcNow</c>, so tests can pin time and time-dependent behaviour stays deterministic.
/// </summary>
public interface IClock
{
    /// <summary>The current instant in UTC (<see cref="DateTimeKind.Utc"/>).</summary>
    DateTime UtcNow { get; }

    /// <summary>
    /// The company's time zone. Instants are stored and sent in UTC; this says what the clock on the wall shows at an
    /// instant, and which calendar day it belongs to.
    /// </summary>
    TimeZoneInfo TimeZone { get; }
}

public static class ClockExtensions
{
    /// <summary>The current calendar day at the company, the day due dates are compared with (FR-5.4).</summary>
    public static DateOnly Today(this IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow, clock.TimeZone));
    }

    /// <summary>The instant at which a calendar day begins at the company, in UTC.</summary>
    public static DateTime StartOf(this IClock clock, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(clock);
        DateTime midnight = day.ToDateTime(TimeOnly.MinValue);

        // Where the clocks change at midnight, that hour comes twice, and the first one counts; or it is left out, and
        // the offset from before the change gives the instant of the change, which is where the day begins.
        TimeSpan offset = clock.TimeZone.IsAmbiguousTime(midnight)
            ? clock.TimeZone.GetAmbiguousTimeOffsets(midnight).Max()
            : clock.TimeZone.GetUtcOffset(midnight);

        // The first day of the calendar has nothing before it.
        return new DateTime(Math.Max(DateTime.MinValue.Ticks, midnight.Ticks - offset.Ticks), DateTimeKind.Utc);
    }
}

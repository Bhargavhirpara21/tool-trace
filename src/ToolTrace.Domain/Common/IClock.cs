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

using ToolTrace.Domain.Common;

namespace ToolTrace.Infrastructure;

/// <summary>
/// The production <see cref="IClock"/>. It reads the registered <see cref="TimeProvider"/>, so a test that fakes
/// TimeProvider also moves every domain timestamp.
/// </summary>
internal sealed class SystemClock(TimeProvider timeProvider) : IClock
{
    public DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;
}

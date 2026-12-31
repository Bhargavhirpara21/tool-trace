using Microsoft.Extensions.Options;
using ToolTrace.Domain.Common;

namespace ToolTrace.Infrastructure;

/// <summary>
/// The production <see cref="IClock"/>. It reads the registered <see cref="TimeProvider"/>, so a test that fakes
/// TimeProvider also moves every domain timestamp. The time zone comes from the settings and not from the TimeProvider:
/// the framework registers one as well, and then the order of the registrations would decide.
/// </summary>
internal sealed class SystemClock(TimeProvider timeProvider, IOptions<CompanyOptions> company) : IClock
{
    public DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public TimeZoneInfo TimeZone { get; } = company.Value.FindTimeZone();
}

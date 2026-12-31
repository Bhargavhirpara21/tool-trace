using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ToolTrace.Domain.Common;
using ToolTrace.Infrastructure;
using ToolTrace.UnitTests.Orders;

namespace ToolTrace.UnitTests.Time;

/// <summary>
/// Instants are UTC, but people live by the clock on the wall: which day it is at the company, when that day begins, and
/// where the time zone comes from.
/// </summary>
public sealed class CompanyTimeTests
{
    [Theory]
    [InlineData("UTC", "2026-12-31T23:59:59Z", "2026-12-31")]
    [InlineData("Europe/Berlin", "2026-12-31T22:59:59Z", "2026-12-31")]
    [InlineData("Europe/Berlin", "2026-12-31T23:00:00Z", "2027-01-01")]
    [InlineData("Europe/Berlin", "2026-07-31T22:00:00Z", "2026-08-01")] // summer time
    [InlineData("America/New_York", "2027-01-01T04:59:59Z", "2026-12-31")]
    public void Today_is_the_calendar_day_at_the_company(string zone, string now, string expected) =>
        Assert.Equal(Day(expected), ClockIn(zone, now).Today());

    [Theory]
    [InlineData("UTC", "2026-07-01", "2026-07-01T00:00:00Z")]
    [InlineData("Europe/Berlin", "2026-12-31", "2026-12-30T23:00:00Z")]
    [InlineData("Europe/Berlin", "2026-07-01", "2026-06-30T22:00:00Z")]
    [InlineData("Asia/Kolkata", "2026-07-01", "2026-06-30T18:30:00Z")]
    // On the Azores the clocks change at midnight. In spring that midnight is left out: the day begins at 01:00.
    [InlineData("Atlantic/Azores", "2026-03-29", "2026-03-29T01:00:00Z")]
    // In autumn it comes twice: the day begins with the first one.
    [InlineData("Atlantic/Azores", "2026-10-25", "2026-10-25T00:00:00Z")]
    [InlineData("Europe/Berlin", "0001-01-01", "0001-01-01T00:00:00Z")] // the calendar has nothing before it
    public void A_day_begins_at_midnight_at_the_company(string zone, string day, string expected)
    {
        DateTime start = ClockIn(zone).StartOf(Day(day));

        Assert.Equal(DateTimeKind.Utc, start.Kind);
        Assert.Equal(Instant(expected), start);
    }

    [Theory]
    [InlineData("Europe/Berlin")]
    [InlineData("America/New_York")]
    [InlineData("Atlantic/Azores")]
    public void One_day_ends_where_the_next_begins_also_when_the_clocks_change(string zone)
    {
        FixedClock company = ClockIn(zone);
        for (DateOnly day = new(2024, 1, 1); day.Year < 2028; day = day.AddDays(1))
        {
            DateTime start = company.StartOf(day);

            Assert.Equal(day, ClockIn(zone, start).Today());
            Assert.Equal(day.AddDays(-1), ClockIn(zone, start.AddTicks(-1)).Today());
        }
    }

    [Theory]
    [InlineData("Europe/Berlin")]
    [InlineData("  Europe/Berlin ")]
    [InlineData("W. Europe Standard Time")] // what Windows calls it
    public void The_time_zone_comes_from_the_settings(string setting)
    {
        IClock clock = Installed(setting).GetRequiredService<IClock>();

        Assert.Equal(TimeSpan.FromHours(2), clock.TimeZone.GetUtcOffset(Instant("2026-07-01T00:00:00Z")));
        Assert.Equal(TimeSpan.FromHours(1), clock.TimeZone.GetUtcOffset(Instant("2026-01-01T00:00:00Z")));
        Assert.Equal(DateTimeKind.Utc, clock.UtcNow.Kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Without_a_setting_the_time_zone_of_the_server_counts(string? setting) =>
        Assert.Equal(TimeZoneInfo.Local, Installed(setting).GetRequiredService<IClock>().TimeZone);

    [Fact]
    public void A_time_zone_the_server_does_not_know_is_refused_in_words()
    {
        OptionsValidationException refused = Assert.Throws<OptionsValidationException>(
            () => Installed("Europe/Berlim").GetRequiredService<IClock>());

        Assert.Contains("Company:TimeZone is 'Europe/Berlim'", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Europe/Berlin", refused.Message, StringComparison.Ordinal);
    }

    private static ServiceProvider Installed(string? timeZone) => new ServiceCollection()
        .AddInfrastructure(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Company:TimeZone"] = timeZone })
            .Build())
        .BuildServiceProvider();

    private static FixedClock ClockIn(string zone, string now = "2026-07-01T00:00:00Z") => ClockIn(zone, Instant(now));

    private static FixedClock ClockIn(string zone, DateTime now) =>
        new(now) { TimeZone = TimeZoneInfo.FindSystemTimeZoneById(zone) };

    private static DateOnly Day(string day) => DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateTime Instant(string utc) =>
        DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture).UtcDateTime;
}

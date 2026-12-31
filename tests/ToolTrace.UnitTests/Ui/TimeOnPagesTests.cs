using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ToolTrace.Api.Components;
using ToolTrace.Api.Components.Shared;
using ToolTrace.Domain.Common;
using ToolTrace.UnitTests.Orders;

namespace ToolTrace.UnitTests.Ui;

/// <summary>How the pages write an instant: as a clock at the company shows it.</summary>
public sealed class TimeOnPagesTests
{
    [Theory]
    [InlineData("Europe/Berlin", "2027-01-01 00:30")]
    [InlineData("America/New_York", "2026-12-31 18:30")]
    [InlineData("UTC", "2026-12-31 23:30")]
    public async Task A_time_is_local_and_its_tooltip_is_UTC(string zone, string shown)
    {
        string html = await RenderAsync<LocalTime>(zone, new()
        {
            [nameof(LocalTime.Utc)] = new DateTime(2026, 12, 31, 23, 30, 5, DateTimeKind.Utc),
        });

        Assert.Equal($"""<time datetime="2026-12-31 23:30:05Z" title="2026-12-31 23:30 UTC">{shown}</time>""", html);
    }

    [Fact]
    public async Task The_change_log_shows_the_times_it_recorded_as_local_times_too()
    {
        string html = await ChangesAsync("""
            {"AssignedAtUtc":"2026-07-01T10:00:00.1234567Z","ReleasedAtUtc":{"from":null,"to":"2026-12-31T23:30:00Z"}}
            """);

        Assert.Contains("<dt>AssignedAt</dt>", html, StringComparison.Ordinal);
        Assert.Contains("<span>2026-07-01 12:00</span>", html, StringComparison.Ordinal);
        Assert.Contains("<dt>ReleasedAt</dt>", html, StringComparison.Ordinal);
        Assert.Contains("""<span class="from">—</span>""", html, StringComparison.Ordinal);
        Assert.Contains("<span>2027-01-01 00:30</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_somebody_typed_is_never_taken_for_a_time()
    {
        string html = await ChangesAsync("""{"Notes":"2026-07-01T10:00:00Z","DueDate":"2026-07-01"}""");

        Assert.Contains("<span>2026-07-01T10:00:00Z</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span>2026-07-01</span>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Europe/Berlin", "Europe/Berlin")]
    [InlineData("W. Europe Standard Time", "Europe/Berlin")]
    [InlineData("UTC", "UTC")]
    public void A_time_zone_is_named_as_the_setting_takes_it(string id, string expected) =>
        Assert.Equal(expected, Labels.Zone(TimeZoneInfo.FindSystemTimeZoneById(id)));

    private static async Task<string> ChangesAsync(string changes)
    {
        using JsonDocument document = JsonDocument.Parse(changes);
        return await RenderAsync<ChangeList>("Europe/Berlin", new() { [nameof(ChangeList.Changes)] = document.RootElement });
    }

    private static async Task<string> RenderAsync<TComponent>(string zone, Dictionary<string, object?> parameters)
        where TComponent : IComponent
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddSingleton<IClock>(new FixedClock { TimeZone = TimeZoneInfo.FindSystemTimeZoneById(zone) })
            .BuildServiceProvider();
        await using HtmlRenderer renderer = new(services, NullLoggerFactory.Instance);
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html).Trim();
    }
}
